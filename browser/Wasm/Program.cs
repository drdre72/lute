using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Diagnostics;
using Lute.Browser.Sim;

namespace Lute.Browser;
public static partial class Program
{
    static VillageSimulation _world = new();
    public static void Main() { }
    [JSExport] public static string Reset(){_world=new();return _world.Snapshot();}
    [JSExport] public static string Snapshot()=>_world.Snapshot();
    [JSExport] public static string Advance(int count)
    {
        for(int i=0;i<Math.Clamp(count,0,100);i++)_world.Step();
        _world.VerifyInvariants();return _world.Snapshot();
    }
    [JSExport] public static string RequestCottage(){_world.RequestCottage();return _world.Snapshot();}
    [JSExport] public static string DepleteWood(){_world.DepleteWood();return _world.Snapshot();}
    [JSExport] public static string ResetPlayer()
    {
        _world=new();_world.EnablePlayer();_world.VerifyInvariants();return _world.PlayerSnapshot();
    }
    [JSExport] public static string PlayerView()=>_world.PlayerSnapshot();
    [JSExport] public static string PlayerAct(int sequence,string action,string target,int amount)
    {
        var result=_world.PlayerCommand(sequence,action,target,amount);
        _world.VerifyInvariants();
        return JsonSerializer.Serialize(new{ok=result.Ok,message=result.Message,state=JsonSerializer.Deserialize<JsonElement>(_world.PlayerSnapshot())});
    }
    [JSExport] public static string AdvancePlayer(int count)
    {
        int executed=Math.Clamp(count,0,100);
        for(int i=0;i<executed;i++)_world.Step();
        _world.VerifyInvariants();return _world.PlayerSnapshot();
    }
    // Explicit batch: no frame rendering or per-tick snapshot; bounded per invocation.
    [JSExport] public static string BatchPlayer(int count)
    {
        int executed=Math.Clamp(count,0,10000);int start=_world.Tick;
        var watch=Stopwatch.StartNew();
        for(int i=0;i<executed;i++){_world.Step();_world.VerifyInvariants();}
        watch.Stop();
        return JsonSerializer.Serialize(new{requested=count,executed=_world.Tick-start,elapsedMs=watch.Elapsed.TotalMilliseconds,
            state=JsonSerializer.Deserialize<JsonElement>(_world.PlayerSnapshot())});
    }
}
