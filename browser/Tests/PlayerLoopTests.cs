using System.Diagnostics;
using System.Text.Json;
using Lute.Browser.Sim;

static class PlayerLoopTests
{
    static void Check(bool b,string desc){if(!b)throw new Exception("PLAYER: "+desc);}
    static JsonElement View(VillageSimulation s)=>JsonSerializer.Deserialize<JsonElement>(s.PlayerSnapshot());
    static JsonElement Player(VillageSimulation s)=>View(s).GetProperty("player");
    static int Count(VillageSimulation s,string m)=>Player(s).GetProperty("inventory").GetProperty(m).GetInt32();
    static int Credits(VillageSimulation s)=>Player(s).GetProperty("credits").GetInt32();
    static VillageSimulation.CommandResult Act(VillageSimulation s,string a,string target,int n=1)
    {
        var cmd=s.PlayerCommand(Player(s).GetProperty("lastCommand").GetInt32()+1,a,target,n);
        s.VerifyInvariants();return cmd;
    }
    static void Advance(VillageSimulation s,int n)
    {
        for(int i=0;i<n;i++){s.Step();s.VerifyInvariants();}
    }
    static void Travel(VillageSimulation s,string id)
    {
        Check(Act(s,"travel",id).Ok,"travel accepted "+id);
        for(int i=0;i<300 && Player(s).GetProperty("traveling").GetBoolean();i++)Advance(s,1);
        Check(!Player(s).GetProperty("traveling").GetBoolean(),"arrived "+id);
    }
    static void Work(VillageSimulation s,string a,string id,int n)
    {
        Check(Act(s,a,id,n).Ok,"work started "+a);
        for(int i=0;i<300 && Player(s).GetProperty("busy").GetBoolean();i++)Advance(s,1);
        Check(!Player(s).GetProperty("busy").GetBoolean(),"work completed "+a);
    }
    static string Offer(VillageSimulation s)
    {
        var offer=View(s).GetProperty("offer");
        Check(offer.ValueKind!=JsonValueKind.Null,"live order exists");
        return offer.GetProperty("target").GetString()!;
    }
    static void Deliver(VillageSimulation s,int n)
    {
        for(int i=0;i<4;i++)
        {
            string target=Offer(s);Travel(s,target);
            var current=View(s).GetProperty("offer");
            if(current.ValueKind==JsonValueKind.Null||current.GetProperty("target").GetString()!=target)continue;
            Check(Act(s,"deliver",target,n).Ok,"delivery accepted");
            return;
        }
        throw new Exception("PLAYER: contract preempted too often for fixture");
    }
    static VillageSimulation Scenario()
    {
        var s=new VillageSimulation();s.EnablePlayer();s.VerifyInvariants();
        Advance(s,100);
        Check(!Act(s,"gather","clay",2).Ok,"remote gather rejected");
        Check(!Act(s,"buy","market",0).Ok,"zero trade rejected");
        Check(!Act(s,"buy","market",12).Ok,"unaffordable purchase rejected");
        Check(Act(s,"buy","market",2).Ok,"limited vendor purchase");
        Check(Credits(s)==12&&Count(s,"brick")==2,"trade conservation");
        Deliver(s,2);
        Check(Count(s,"brick")==0&&Credits(s)==16,"one funded reward");
        int duplicate=Player(s).GetProperty("lastCommand").GetInt32();
        Check(!s.PlayerCommand(duplicate,"deliver",Offer(s),2).Ok,"duplicate rejected");
        Check(Credits(s)==16,"duplicate changed credits");
        Travel(s,"clay");Work(s,"gather","clay",4);
        Travel(s,"straw");Work(s,"gather","straw",2);
        Travel(s,"bench");
        Check(!Act(s,"craft","bench",3).Ok,"incomplete recipe rejected");
        Check(Count(s,"clay")==4&&Count(s,"straw")==2,"rejected craft preserved inputs");
        Check(Act(s,"craft","bench",2).Ok,"craft started");
        Check(!Act(s,"travel","market").Ok,"cannot interrupt craft with travel");
        Advance(s,30);
        Check(Count(s,"brick")==2&&Count(s,"clay")==0&&Count(s,"straw")==0,"shared recipe applied");
        Check(Player(s).GetProperty("practice").GetInt32()==2,"verified practice");
        Deliver(s,2);
        Check(Count(s,"brick")==0&&Credits(s)==20,"second path delivered");
        Check(Player(s).GetProperty("contribution").GetInt32()==4,"contribution exactly four");
        Check(s.Audit().All(x=>x.Ok),"materials conserved after both paths");
        return s;
    }
    public static void Run()
    {
        var a=Scenario();var b=Scenario();
        Check(a.PlayerSnapshot()==b.PlayerSnapshot(),"same command trace replay");
        string old=Offer(a);
        Travel(a,"market");Check(Act(a,"buy","market",1).Ok,"purchase for stale-order test");
        var watch=Stopwatch.StartNew();Advance(a,50000);watch.Stop();
        Check(a.Completed==4&&a.Housing==15,"NPCs independently meet growth demand");
        Check(View(a).GetProperty("offer").ValueKind==JsonValueKind.Null,"no synthetic request after supply");
        int credits=Credits(a);
        Check(!Act(a,"deliver",old,1).Ok,"stale request rejected");
        Check(Credits(a)==credits&&Count(a,"brick")==1,"stale delivery preserved goods and credits");
        var idle=new VillageSimulation();idle.EnablePlayer();Advance(idle,50000);
        Check(idle.Completed==4&&idle.Housing==15,"world progresses without player participation");
        Check(Player(idle).GetProperty("contribution").GetInt32()==0,"no automatic player rewards");
        Console.WriteLine($"PLAYER BATCH: 50000 exact ticks / {watch.Elapsed.TotalMilliseconds:F1} ms = {50000/Math.Max(.001,watch.Elapsed.TotalSeconds):F0} ticks/s; completed {a.Completed}; housing {a.Housing}");
        Console.WriteLine("LUTE_PLAYER_NATIVE_PASS: two paths, genuine ledger contribution, deterministic replay, rejection, independent settlement, growth, stale offer");
    }
}
