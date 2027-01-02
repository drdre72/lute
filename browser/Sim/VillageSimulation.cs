using System.Numerics;
using System.Text.Json;
using Lute.Core.Building;
using Lute.Core.Spatial;
using Lute.Items;
using Lute.Crafting;
using Lute.NPC;
using Need = Lute.Building.SettlementNeed;
using NeedType = Lute.Building.SettlementNeedType;
using DirectedTask = Lute.Core.Building.DirectedTask;
using TaskStatus = Lute.Core.Building.TaskStatus;

namespace Lute.Browser.Sim;

// Migration host, not a replacement for the production S&Box controllers.
// Native and browser hosts use the same linked recipe, item, inventory and need definitions.
// World units at the shared-core boundary are inches, X/Y horizontal and Z up.
// The presentation snapshot is meters, X/Z horizontal and Y up.
public sealed partial class VillageSimulation
{
    public const double Dt = .2;
    public static readonly ItemType[] Materials = [ItemType.Wood, ItemType.Clay, ItemType.Straw, ItemType.Stone, ItemType.Brick, ItemType.Plank];
    static readonly Vector2[] Plots = [new(1,-8),new(8,-8),new(8,3),new(1,8),new(-6,-9),new(14,3),new(14,-10),new(-5,11)];
    static readonly Vector2 Depot = new(-3,1);
    static readonly (string, string, string, GodPatron)[] Roster = [
        ("Rowan","Surveyor","#dec084",GodPatron.Athena),
        ("Aldric","Woodcutter","#809450",GodPatron.Demeter),
        ("Mara","Clay gatherer","#c58463",GodPatron.Demeter),
        ("Oswin","Quarryman","#9b9c97",GodPatron.Demeter),
        ("Ada","Straw gatherer","#d3b767",GodPatron.Demeter),
        ("Elin","Mason","#a7523a",GodPatron.Athena),
        ("Tobin","Carpenter","#ad8951",GodPatron.Athena),
        ("Ivo","Hauler","#547c8c",GodPatron.None),
        ("Nessa","Hauler","#668da0",GodPatron.None),
        ("Gareth","Builder","#9e6750",GodPatron.Athena),
        ("Bryn","Builder","#81735b",GodPatron.Athena)
    ];
    sealed record Piece(ItemType Material, float X, float Y, float Z, float W, float H, float D);
    sealed class Site
    {
        public int Id;
        public string Kind;
        public Vector2 Position;
        public Aabb3 Bounds;
        public List<Piece> Pieces;
        public DirectedTask[] Tasks;
        public LuteInventory Materials = new();
        public Dictionary<ItemType,int> Incoming = Zero();
        public int Done => Tasks.Sum(t=>t.PiecesPlaced);
        public bool Complete => Tasks.All(t=>t.Status==TaskStatus.Complete);
        public DirectedTask Current => Tasks.FirstOrDefault(t=>t.Status!=TaskStatus.Complete);
    }
    sealed class Source(Vector2 position, int quantity)
    {
        public Vector2 Position = position;
        public int Quantity = quantity;
    }
    sealed class Worker
    {
        public int Id;
        public string Name, Role, Color, State = "Idle", Mode = "idle";
        public GodPatron Patron;
        public Vector2 Position, Goal;
        public float Angle;
        public bool Walking;
        public int Work, Batches, SiteId, OrderAmount;
        public ItemType OrderItem;
        public double Wait;
        public LuteInventory Inventory = new();
        public BuilderState Builder;
    }
    readonly Dictionary<ItemType,Source> _sources = new()
    {
        [ItemType.Wood] = new(new(-15,-12),210),
        [ItemType.Clay] = new(new(17,-11),2600),
        [ItemType.Stone] = new(new(17,14),250),
        [ItemType.Straw] = new(new(-16,14),1400)
    };
    readonly LuteInventory _stock = new();
    readonly List<Site> _sites = [];
    readonly Dictionary<string,DirectedTask> _tasks = new(StringComparer.Ordinal);
    readonly List<Worker> _workers = [];
    readonly Need _shelter = new("need_shelter") { Type=NeedType.Shelter, StructureType="cottage", DesiredCount=2, Urgency=1, Reason="Starting housing demand" };
    readonly Need _production = new("need_sawmill") { Type=NeedType.Production, StructureType="sawmill", DesiredCount=1, Urgency=.8f, Reason="Starting production demand" };
    readonly Dictionary<ItemType,int> _initial = Zero(), _lost = Zero(), _transformedIn = Zero(), _transformedOut = Zero(), _embedded = Zero();
    readonly List<SimEvent> _events = [];
    record SimEvent(double Time, string Text);
    public int Tick {get; private set;}
    public double Time => Tick * Dt;
    public int Housing => 5*_shelter.ExistingCount;
    public int Projects => _sites.Count;
    public int Completed => _sites.Count(s=>s.Complete);
    public int Placed => _sites.Sum(s=>s.Done);
    public int Desired => _shelter.DesiredCount+_production.DesiredCount;
    public VillageSimulation()
    {
        Add(_stock, ItemType.Wood, 8); Add(_stock, ItemType.Clay, 24); Add(_stock, ItemType.Straw, 12);
        Add(_stock, ItemType.Stone, 14); Add(_stock, ItemType.Brick, 15); Add(_stock, ItemType.Plank, 6);
        foreach(var m in Materials) _initial[m] = _stock.CountItem(m) + (_sources.TryGetValue(m,out var s)?s.Quantity:0);
        for(int i=0;i<Roster.Length;i++)
        {
            var (name, role, color, patron)=Roster[i];
            _workers.Add(new Worker {Id=i, Name=name, Role=role, Color=color, Patron=patron,
                Position=new Vector2(-3+(i%4)*.65f,2+(i/4)*.7f),
                Builder=role=="Builder"?new BuilderState{BuilderId=i,NpcName=name,Active=true}:null});
        }
        Log("C# migration host started. Existing Lute inventory and recipes loaded.");
    }
    static Dictionary<ItemType,int> Zero()=>Materials.ToDictionary(m=>m,_=>0);
    static string Key(ItemType m)=>m.ToString().ToLowerInvariant();
    static Vector3 CorePosition(Vector2 p,float up=0)=>new(LuteUnits.Meters(p.X),LuteUnits.Meters(p.Y),LuteUnits.Meters(up));
    static Aabb3 Bounds(Vector2 p)=>new(CorePosition(p-new Vector2(2.45f,2.05f)),CorePosition(p+new Vector2(2.45f,2.05f),3.4f));
    static int Count(LuteInventory inv)=>Materials.Sum(inv.CountItem);
    static void Add(LuteInventory inv,ItemType m,int n) {if(n<0||inv.AddItem(m,n)!=0)throw new InvalidOperationException("Inventory capacity invariant");}
    static int Room(LuteInventory inv,ItemType m)
    {
        // CountItem initializes the slot storage; the production inventory owns stack semantics.
        _=inv.CountItem(m); int max=ItemDefs.GetMaxStack(m);
        return inv.Slots.Sum(s=>s.IsEmpty?max:s.Type==m?Math.Max(0,max-s.Count):0);
    }
    static bool Transfer(LuteInventory from,LuteInventory to,ItemType m,int n)
    {
        if(n<=0||from.CountItem(m)<n||Room(to,m)<n)return false;
        if(!from.RemoveItem(m,n))throw new InvalidOperationException("Withdrawal failed after preflight");
        Add(to,m,n);return true;
    }
    void Log(string text){_events.Insert(0,new(Time,text));if(_events.Count>80)_events.RemoveAt(80);}
    void Mode(Worker a,string mode,string state){a.Mode=mode;a.State=state;a.Wait=0;}
    bool Walk(Worker a,Vector2 goal)
    {
        var delta=goal-a.Position;float distance=delta.Length();
        if(distance<.22f){a.Walking=false;return true;}
        a.Angle=MathF.Atan2(delta.X,delta.Y);
        a.Position+=delta/distance*Math.Min(distance,3.9f*(float)Dt);a.Walking=true;return false;
    }
    // Initial geometry intentionally matches the proven coarse browser scene.
    // Actual Lute BrickSlot/corner realization and exact module dimensions are a separate gate.
    static List<Piece> Plan()
    {
        List<Piece> p=[];
        void AddPiece(ItemType m,float x,float y,float z,float w,float h,float d)=>p.Add(new(m,x,y,z,w,h,d));
        for(int i=0;i<8;i++)foreach(int side in new[]{-1,1})AddPiece(ItemType.Stone,-1.925f+i*.55f,.17f,side*1.8f,.55f,.34f,.46f);
        for(int i=0;i<6;i++)foreach(int side in new[]{-1,1})AddPiece(ItemType.Stone,side*2.2f,.17f,-1.38f+i*.55f,.48f,.34f,.55f);
        for(int row=0;row<5;row++)
        {
            float y=.5f+row*.32f,off=row%2==0?0:.275f;
            foreach(int side in new[]{-1,1})
            {
                for(int i=-1;i<8;i++)
                {
                    float a=Math.Max(-2.2f,-2.2f+i*.55f+off),b=Math.Min(2.2f,-2.2f+(i+1)*.55f+off),x=(a+b)/2;
                    if(b-a<.01f||(side==1&&Math.Abs(x)<.58f&&row<4))continue;
                    AddPiece(ItemType.Brick,x,y,side*1.8f,b-a-.012f,.308f,.43f);
                }
                for(int i=-1;i<6;i++)
                {
                    float a=Math.Max(-1.585f,-1.585f+i*.53f+off),b=Math.Min(1.585f,-1.585f+(i+1)*.53f+off),z=(a+b)/2;
                    if(b-a<.01f||(row==3&&Math.Abs(z)<.4f))continue;
                    AddPiece(ItemType.Brick,side*1.98f,y,z,.43f,.308f,b-a-.012f);
                }
            }
        }
        for(int i=0;i<8;i++)AddPiece(ItemType.Plank,-1.925f+i*.55f,2.05f,0,.55f,.23f,3.86f);
        return p;
    }
    Need NeedFor(string kind)=>kind=="Cottage"?_shelter:_production;
    void Reconcile()
    {
        foreach(var need in new[]{_shelter,_production})
        {
            var sites=_sites.Where(s=>NeedFor(s.Kind)==need).ToArray();
            need.ExistingCount=sites.Count(s=>s.Complete);
            need.InProgressCount=sites.Count(s=>!s.Complete&&(s.Done>0||s.Current.AssignedBuilder>=0));
            need.PlannedCount=sites.Length-need.ExistingCount-need.InProgressCount;
        }
    }
    public bool RequestCottage()
    {
        if(Desired>=Plots.Length)return false;
        _shelter.DesiredCount++;Log("Additional housing need registered");return true;
    }
    public bool DepleteWood()
    {
        var s=_sources[ItemType.Wood];if(s.Quantity==0)return false;
        _lost[ItemType.Wood]+=s.Quantity;s.Quantity=0;Log("Scenario fault: wood source depleted");return true;
    }
    void Survey(Worker a)
    {
        if(a.Mode=="idle")
        {
            var n=new[]{_shelter,_production}.FirstOrDefault(n=>n.PipelineCount<n.DesiredCount);
            if(n==null){a.State="All needs planned";return;}
            var candidate=Plots.Where(p=>!_sites.Any(s=>s.Bounds.IntersectsVolume(Bounds(p)))).Select(p=>(Vector2?)p).FirstOrDefault();
            if(!candidate.HasValue){a.State="No clear plots";return;}
            a.Goal=candidate.Value; a.OrderItem=n==_shelter?ItemType.Brick:ItemType.Plank;
            Mode(a,"survey","Surveying candidate plot");
        }
        if(a.Mode=="survey"&&Walk(a,a.Goal))
        {
            string kind=a.OrderItem==ItemType.Brick?"Cottage":"Sawmill";int id=_sites.Count+1;
            var pieces=Plan();var bounds=Bounds(a.Goal);
            var tasks=new[]{ItemType.Stone,ItemType.Brick,ItemType.Plank}.Select((m,i)=>new DirectedTask{
                Id=$"plot_{id}_{i}",BlueprintId=$"plot_{id}",BlueprintVersion=1,EstimatedPieces=pieces.Count(p=>p.Material==m),
                ReservationBounds=bounds,DependsOn=i==0?[]:[$"plot_{id}_{i-1}"],
                Grid8=DirectedTask.ComputeGrid8(CorePosition(a.Goal))
            }).ToArray();
            foreach(var t in tasks)_tasks.Add(t.Id,t);
            if(DependencyGraph.TopologicalOrder(tasks.Select(t=>t.Id),id=>_tasks[id].DependsOn)==null)throw new InvalidOperationException("Cycle");
            _sites.Add(new Site{Id=id,Kind=kind,Position=a.Goal,Bounds=bounds,Pieces=pieces,Tasks=tasks});
            Log($"Surveyor registered {kind} {id} — clear plot, valid dependency graph");Mode(a,"idle","Checking needs");Reconcile();
        }
    }
    int Outstanding(ItemType m)=>_sites.Where(s=>!s.Complete).Sum(s=>s.Pieces.Skip(s.Done).Count(p=>p.Material==m)-s.Materials.CountItem(m)-s.Incoming[m]);
    int InTransitProduct(ItemType m)=>_workers.Where(a=>a.Mode=="craftReturn").Sum(a=>a.Inventory.CountItem(m));
    int RawDemand(ItemType raw)
    {
        int held=_workers.Where(a=>a.Mode=="gatherReturn").Sum(a=>a.Inventory.CountItem(raw));
        if(raw==ItemType.Stone)return Math.Max(0,Outstanding(raw)-_stock.CountItem(raw)-held);
        int n=0;
        foreach(var product in new[]{ItemType.Brick,ItemType.Plank})
        {
            var r=Recipes.Get(Key(product)).Value;
            if(!r.Inputs.TryGetValue(raw,out int perBatch))continue;
            int need=Math.Max(0,Outstanding(product)-_stock.CountItem(product)-InTransitProduct(product));
            foreach(var a in _workers.Where(a=>a.Mode is "craftGo" or "craft"))
                if((a.Role=="Mason"&&product==ItemType.Brick)||(a.Role=="Carpenter"&&product==ItemType.Plank))need=Math.Max(0,need-a.Batches*r.OutputCount);
            n+=(need+r.OutputCount-1)/r.OutputCount*perBatch;
        }
        return Math.Max(0,n-_stock.CountItem(raw)-held);
    }
    void Gather(Worker a,ItemType raw)
    {
        var s=_sources[raw];
        if(a.Mode=="idle")
        {
            if(RawDemand(raw)<=0){a.State="No current demand";return;}
            if(s.Quantity<=0){a.State="Source depleted";return;}
            Mode(a,"gatherGo","Walking to "+Key(raw)+" source");
        }
        if(a.Mode=="gatherGo"&&Walk(a,s.Position))Mode(a,"gather","Gathering "+Key(raw));
        if(a.Mode=="gather")
        {
            a.Wait+=Dt;if(a.Wait>=.8)
            {
                int n=Math.Min(Math.Min(s.Quantity,24),RawDemand(raw));
                if(n>0){Add(a.Inventory,raw,n);s.Quantity-=n;Mode(a,"gatherReturn",$"Carrying {n} {Key(raw)}");}
                else Mode(a,"idle","Checking demand");
            }
        }
        if(a.Mode=="gatherReturn"&&Walk(a,Depot))
        {
            int n=a.Inventory.CountItem(raw);
            if(Transfer(a.Inventory,_stock,raw,n)){Log($"{a.Name} deposited {n} {Key(raw)}");Mode(a,"idle","Checking demand");}
            else a.State="Stockyard full";
        }
    }
    void Craft(Worker a,ItemType product)
    {
        var r=Recipes.Get(Key(product)).Value;Vector2 bench=product==ItemType.Brick?new(-11,3):new(-11,10);
        int UpstreamBatches()=>Math.Min(8,Math.Min((Math.Max(0,Outstanding(product)-_stock.CountItem(product)-InTransitProduct(product))+r.OutputCount-1)/r.OutputCount,r.Inputs.Min(i=>_stock.CountItem(i.Key)/i.Value)));
        if(a.Mode=="idle")
        {
            int batches=UpstreamBatches();
            if(batches<=0){a.State=Outstanding(product)<=_stock.CountItem(product)?"No production demand":"Awaiting recipe inputs";return;}
            Mode(a,"craftFetch","Collecting recipe inputs");
        }
        if(a.Mode=="craftFetch"&&Walk(a,Depot))
        {
            a.Batches=UpstreamBatches();
            if(a.Batches<=0){Mode(a,"idle","Awaiting recipe inputs");return;}
            foreach(var i in r.Inputs)
                if(!Transfer(_stock,a.Inventory,i.Key,i.Value*a.Batches))throw new InvalidOperationException("Incomplete craft reservation");
            Mode(a,"craftGo","Taking inputs to bench");
        }
        if(a.Mode=="craftGo"&&Walk(a,bench))Mode(a,"craft","Crafting "+Key(product));
        if(a.Mode=="craft")
        {
            a.Wait+=Dt; // Actual recipe CraftTime, not the prototype's invented conversion.
            if(a.Wait+1e-7>=r.CraftTime*a.Batches)
            {
                for(int b=0;b<a.Batches;b++)
                {
                    if(!r.ConsumeInputs(a.Inventory))throw new InvalidOperationException("Recipe input missing");
                    foreach(var i in r.Inputs)_transformedIn[i.Key]+=i.Value;
                    Add(a.Inventory,r.OutputType,r.OutputCount);_transformedOut[r.OutputType]+=r.OutputCount;
                }
                Mode(a,"craftReturn",$"Delivering {a.Inventory.CountItem(product)} {Key(product)}");
            }
        }
        if(a.Mode=="craftReturn"&&Walk(a,Depot))
        {
            int n=a.Inventory.CountItem(product);
            if(Transfer(a.Inventory,_stock,product,n)){Log($"{a.Name} crafted {n} {Key(product)}");a.Batches=0;Mode(a,"idle","Checking demand");}
            else a.State="Stockyard full";
        }
    }
    Site FindSite(int id)=>_sites.Single(s=>s.Id==id);
    int Remaining(Site s,ItemType m)=>s.Pieces.Skip(s.Done).Count(p=>p.Material==m)-s.Materials.CountItem(m)-s.Incoming[m];
    void Haul(Worker a)
    {
        if(a.Mode=="idle")
        {
            var order=(from s in _sites where !s.Complete from m in new[]{ItemType.Stone,ItemType.Brick,ItemType.Plank}
                let n=Math.Min(24,Math.Min(_stock.CountItem(m),Remaining(s,m))) where n>0 select (s,m,n)).FirstOrDefault();
            if(order.s==null){a.State="Awaiting haul order";return;}
            a.SiteId=order.s.Id;a.OrderItem=order.m;a.OrderAmount=order.n;Mode(a,"haulFetch","Walking to stockyard");
        }
        var site=FindSite(a.SiteId);
        if(a.Mode=="haulFetch"&&Walk(a,Depot))
        {
            int n=Math.Min(a.OrderAmount,Math.Min(_stock.CountItem(a.OrderItem),Remaining(site,a.OrderItem)));
            if(n>0&&Transfer(_stock,a.Inventory,a.OrderItem,n))
            {
                site.Incoming[a.OrderItem]+=n;Mode(a,"haulGo",$"Hauling {n} {Key(a.OrderItem)} to {site.Kind} {site.Id}");
            }
            else{Mode(a,"idle","Rechecking orders");return;}
        }
        if(a.Mode=="haulGo"&&Walk(a,site.Position+new Vector2(0,2.5f)))
        {
            int n=a.Inventory.CountItem(a.OrderItem);
            if(Transfer(a.Inventory,site.Materials,a.OrderItem,n))
            {
                site.Incoming[a.OrderItem]-=n;Log($"{a.Name} delivered {n} {Key(a.OrderItem)} to plot {site.Id}");Mode(a,"idle","Checking haul board");
            }
            else a.State="Site stockpile full";
        }
    }
    bool Ready(Site s,DirectedTask t)
    {
        if(t==null||t.Status!=TaskStatus.Pending||t.AssignedBuilder>=0)return false;
        if(!t.DependenciesSatisfied(id=>_tasks.TryGetValue(id,out var task)?task.Status:null))return false;
        return s.Materials.CountItem(s.Pieces[s.Done].Material)>0;
    }
    void Build(Worker a)
    {
        if(a.Mode=="idle")
        {
            var candidate=_sites.FirstOrDefault(s=>!s.Complete&&Ready(s,s.Current));
            if(candidate==null){a.State="Waiting for materials";return;}
            var t=candidate.Current;t.AssignedBuilder=a.Id;t.Status=TaskStatus.PendingExecution;
            a.Builder.CurrentTaskId=t.Id;a.SiteId=candidate.Id;Mode(a,"buildGo",$"Claimed {candidate.Kind} {candidate.Id}");
        }
        var site=FindSite(a.SiteId);var task=_tasks[a.Builder.CurrentTaskId];
        if(task.AssignedBuilder!=a.Id)throw new InvalidOperationException("Foreign task owner");
        if(a.Mode=="buildGo"&&Walk(a,site.Position+new Vector2(0,2.5f)))
        {
            task.Status=TaskStatus.InProgress;Mode(a,"build","Placing masonry");
        }
        if(a.Mode!="build")return;
        if(task.Status!=TaskStatus.InProgress)throw new InvalidOperationException("Unauthorized placement");
        var p=site.Pieces[site.Done];
        if(!site.Materials.RemoveItem(p.Material,1))
        {
            task.Status=TaskStatus.Pending;task.AssignedBuilder=-1;a.Builder.CurrentTaskId=null;Mode(a,"idle","Waiting for "+Key(p.Material));return;
        }
        task.PiecesPlaced++;_embedded[p.Material]++;a.Builder.PiecesBuilt++;a.Work++;
        a.State=$"Placing {Key(p.Material)} · {site.Done}/{site.Pieces.Count}";
        if(task.PiecesPlaced==task.EstimatedPieces)
        {
            task.Status=TaskStatus.Complete;task.AssignedBuilder=-1;a.Builder.LastCompletedTaskId=task.Id;a.Builder.CurrentTaskId=null;
            if(site.Complete)Log($"{site.Kind} {site.Id} completed · {site.Done} physical pieces");
            Mode(a,"idle","Looking for next task");
        }
    }
    public void Step()
    {
        Tick++;
        Reconcile();
        foreach(var a in _workers)
        {
            a.Walking=false;
            switch(a.Role)
            {
                case "Surveyor":Survey(a);break;
                case "Woodcutter":Gather(a,ItemType.Wood);break;
                case "Clay gatherer":Gather(a,ItemType.Clay);break;
                case "Quarryman":Gather(a,ItemType.Stone);break;
                case "Straw gatherer":Gather(a,ItemType.Straw);break;
                case "Mason":Craft(a,ItemType.Brick);break;
                case "Carpenter":Craft(a,ItemType.Plank);break;
                case "Hauler":Haul(a);break;
                case "Builder":Build(a);break;
            }
        }
        Reconcile();
        StepPlayer();
    }
    public sealed record LedgerRow(string Material,int Total,int Expected,bool Ok);
    public LedgerRow[] Audit()=>Materials.Select(m=>{
        int actual=_stock.CountItem(m)+(_sources.TryGetValue(m,out var s)?s.Quantity:0)+_embedded[m]+_sites.Sum(s=>s.Materials.CountItem(m))+_workers.Sum(a=>a.Inventory.CountItem(m))+PlayerMaterial(m);
        int expected=_initial[m]-_lost[m]-_transformedIn[m]+_transformedOut[m];
        return new LedgerRow(Key(m),actual,expected,actual==expected);
    }).ToArray();
    public void VerifyInvariants()
    {
        VerifyPlayer();
        if(Audit().Any(r=>!r.Ok))throw new InvalidOperationException("Material conservation failed");
        foreach(var site in _sites)
        {
            if(site.Incoming.Values.Any(n=>n<0))throw new InvalidOperationException("Negative in-flight material");
            foreach(var t in site.Tasks)
            {
                if(t.PiecesPlaced<0||t.PiecesPlaced>t.EstimatedPieces)throw new InvalidOperationException("Invalid piece count");
                if(t.Status==TaskStatus.Complete&&t.PiecesPlaced!=t.EstimatedPieces)throw new InvalidOperationException("Premature completion");
                if(t.Status is TaskStatus.InProgress or TaskStatus.PendingExecution && t.AssignedBuilder<0)throw new InvalidOperationException("Unowned active task");
                if(t.PiecesPlaced>0&&!t.DependenciesSatisfied(id=>_tasks[id].Status))throw new InvalidOperationException("Dependency bypass");
            }
        }
        if(_workers.Where(a=>a.Builder!=null).Select(a=>a.Builder.CurrentTaskId).Where(id=>id!=null).Distinct().Count()!=_workers.Count(a=>a.Builder?.CurrentTaskId!=null))throw new InvalidOperationException("Duplicate builder claim");
    }
    public string Snapshot()
    {
        var audit=Audit();
        var state=new {
            tick=Tick,time=Time,population=_workers.Count,housing=Housing,placed=Placed,
            stock=Materials.ToDictionary(Key,m=>_stock.CountItem(m)),
            sources=_sources.ToDictionary(kv=>Key(kv.Key),kv=>new{x=kv.Value.Position.X,z=kv.Value.Position.Y,n=kv.Value.Quantity}),
            jobs=_sites.Select(s=>new{id=s.Id,kind=s.Kind,x=s.Position.X,z=s.Position.Y,done=s.Done,owner=s.Current?.AssignedBuilder>=0?(int?)s.Current.AssignedBuilder:null,
                status=s.Complete?"Complete":s.Current.Status==TaskStatus.InProgress?"Building":s.Current.Status==TaskStatus.PendingExecution?"Reserved":"Waiting "+Key(s.Pieces[s.Done].Material),
                pieces=s.Pieces.Select(p=>new{m=Key(p.Material),x=p.X,y=p.Y,z=p.Z,w=p.W,h=p.H,d=p.D}),site=Materials.ToDictionary(Key,m=>s.Materials.CountItem(m)),
                tasks=s.Tasks.Select(t=>new{id=t.Id,status=t.Status.ToString(),placed=t.PiecesPlaced,total=t.EstimatedPieces,dependsOn=t.DependsOn})}),
            needs=Enumerable.Repeat("Cottage",Math.Max(0,_shelter.DesiredCount-_shelter.PipelineCount)).Concat(Enumerable.Repeat("Sawmill",Math.Max(0,_production.DesiredCount-_production.PipelineCount))),
            agents=_workers.Select(a=>new{id=a.Id,name=a.Name,role=a.Role,color=a.Color,patron=GodTraits.GetGodName(a.Patron),x=a.Position.X,z=a.Position.Y,angle=a.Angle,walking=a.Walking,state=a.State,mode=a.Mode,work=a.Work,
                job=a.Builder?.CurrentTaskId!=null?(int?)a.SiteId:null,
                carry=Count(a.Inventory)==0?null:new{m=Key(Materials.First(m=>a.Inventory.CountItem(m)>0)),n=Count(a.Inventory)}}),
            events=_events.Select(e=>new{time=e.Time,text=e.Text}),
            audit=new{ok=audit.All(r=>r.Ok),detail=audit.Select(r=>new{material=r.Material,total=r.Total,expected=r.Expected,ok=r.Ok})}
        };
        return JsonSerializer.Serialize(state);
    }
}

