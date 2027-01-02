using System.Numerics;
using System.Text.Json;
using Lute.Items;
using Lute.Crafting;

namespace Lute.Browser.Sim;

// Browser research slice. It uses B1's actual inventories, recipe registry, sources,
// site reservations and material ledger. This is not a new production authority.
public sealed partial class VillageSimulation
{
    const int StartingCredits=18, TreasurySeed=2000, MerchantPrice=3, DeliveryPay=2;
    const float Reach=1.15f;
    readonly LuteInventory _playerBag=new(){SlotCount=3};
    readonly LuteInventory _merchantBag=new();
    bool _playerEnabled, _growthRequested;
    Vector2 _playerPosition=Depot, _destination=Depot;
    string _destinationId="", _playerState="At the market";
    string _pending="", _pendingTarget="";
    int _pendingAmount, _pendingTicks, _lastCommand;
    int _credits, _merchantCredits, _treasury, _contributed, _practice;
    record Place(string Id,string Name,Vector2 Position,string Kind);
    record Offer(int SiteId,int Quantity);
    public sealed record CommandResult(bool Ok,string Message);

    public void EnablePlayer()
    {
        if(_playerEnabled||Tick!=0)throw new InvalidOperationException("Start player scenario from a fresh world");
        _playerEnabled=true;
        _credits=StartingCredits; _treasury=TreasurySeed;
        Add(_merchantBag,ItemType.Brick,12);
        _initial[ItemType.Brick]+=12; // explicit scenario-opening merchant stock
        Log("You arrived at the market. Settlement orders reflect actual shortages.");
    }
    int PlayerMaterial(ItemType m)=>_playerBag.CountItem(m)+_merchantBag.CountItem(m);
    void VerifyPlayer()
    {
        if(!_playerEnabled)return;
        if(_credits<0||_merchantCredits<0||_treasury<0||
            _credits+_merchantCredits+_treasury!=StartingCredits+TreasurySeed)
            throw new InvalidOperationException("Credit conservation failed");
        _=_playerBag.CountItem(ItemType.Brick);
        _=_merchantBag.CountItem(ItemType.Brick);
        if(_contributed<0||_practice<0||_pendingTicks<0||
            _playerBag.Slots.Any(s=>s.Count<0)||_merchantBag.Slots.Any(s=>s.Count<0))
            throw new InvalidOperationException("Player invariant failed");
    }
    IEnumerable<Place> Places()
    {
        yield return new("market","Neutral market",Depot,"market");
        yield return new("clay","Clay bank",_sources[ItemType.Clay].Position,"resource");
        yield return new("straw","Straw field",_sources[ItemType.Straw].Position,"resource");
        yield return new("bench","Brick bench",new(-11,3),"craft");
        foreach(var site in _sites)
            yield return new($"site:{site.Id}",$"{site.Kind} {site.Id}",site.Position+new Vector2(0,2.5f),"site");
    }
    bool At(string id)=>Places().Any(p=>p.Id==id&&Vector2.Distance(p.Position,_playerPosition)<=Reach);
    // Deduct depot stock and promised upstream output before advertising new demand.
    int NetBrickDemand()
    {
        int inCraft=_workers.Where(a=>a.Role=="Mason"&&(a.Mode=="craftGo"||a.Mode=="craft")).Sum(a=>a.Batches);
        return Math.Max(0,Outstanding(ItemType.Brick)-_stock.CountItem(ItemType.Brick)-InTransitProduct(ItemType.Brick)-inCraft);
    }
    Offer CurrentOffer()
    {
        int deficit=Math.Min(NetBrickDemand(),_treasury/DeliveryPay);
        if(deficit<=0)return null;
        var site=_sites.FirstOrDefault(s=>!s.Complete&&Remaining(s,ItemType.Brick)>0);
        return site==null?null:new(site.Id,Math.Min(deficit,Remaining(site,ItemType.Brick)));
    }
    CommandResult Result(bool ok,string msg)=>new(ok,msg);
    public CommandResult PlayerCommand(int id,string action,string target,int amount)
    {
        if(!_playerEnabled)return Result(false,"Player scenario is not active.");
        if(id<=0||id!=_lastCommand+1)return Result(false,"Duplicate or out-of-order command.");
        _lastCommand=id; // valid sequence consumed even if business validation rejects it
        if(_pendingTicks>0)return Result(false,"Finish your current work first.");
        if(action=="travel")
        {
            var place=Places().FirstOrDefault(p=>p.Id==target);
            if(place==null)return Result(false,"Unknown destination.");
            _destination=place.Position; _destinationId=place.Id;
            _playerState="Walking to "+place.Name;
            return Result(true,_playerState);
        }
        if(_destinationId!="")return Result(false,"Arrive before interacting.");
        if(amount<1||amount>12)return Result(false,"Choose between 1 and 12 units.");
        switch(action)
        {
            case "gather":
            {
                if(target!="clay"&&target!="straw")return Result(false,"Unknown gathering resource.");
                if(!At(target))return Result(false,"Travel to the resource first.");
                var material=target=="clay"?ItemType.Clay:ItemType.Straw;
                if(_sources[material].Quantity<amount||Room(_playerBag,material)<amount)
                    return Result(false,"Insufficient source quantity or bag capacity.");
                StartWork("gather",target,amount,(int)Math.Ceiling(.8/Dt));
                return Result(true,"Gathering "+amount+" "+target);
            }
            case "craft":
            {
                if(target!="bench"||!At(target))return Result(false,"Travel to the brick bench first.");
                var r=Recipes.Get("brick").Value;
                if(r.Inputs.Any(kv=>_playerBag.CountItem(kv.Key)<kv.Value*amount)||
                    Room(_playerBag,r.OutputType)<r.OutputCount*amount)
                    return Result(false,"Need the complete recipe and room for output.");
                StartWork("craft","bench",amount,(int)Math.Ceiling((double)r.CraftTime*amount/Dt));
                return Result(true,"Crafting "+amount+" brick");
            }
            case "buy":
            {
                if(target!="market"||!At(target))return Result(false,"Travel to the market first.");
                int cost=amount*MerchantPrice;
                if(_credits<cost||!Transfer(_merchantBag,_playerBag,ItemType.Brick,amount))
                    return Result(false,"Not enough credits, merchant stock, or bag capacity.");
                _credits-=cost;_merchantCredits+=cost;
                Log($"You bought {amount} brick for {cost} credits.");
                return Result(true,"Trade completed.");
            }
            case "deliver":
            {
                var offer=CurrentOffer();
                if(offer==null||target!=$"site:{offer.SiteId}")return Result(false,"That shortage has changed. Check the current request.");
                if(!At(target))return Result(false,"Travel to the requested site first.");
                if(amount>offer.Quantity)return Result(false,"The live request needs fewer bricks.");
                var site=FindSite(offer.SiteId);
                if(!Transfer(_playerBag,site.Materials,ItemType.Brick,amount))
                    return Result(false,"Not enough carried bricks or no free site storage.");
                int reward=amount*DeliveryPay;
                _treasury-=reward;_credits+=reward;_contributed+=amount;
                Log($"You supplied {amount} brick to {site.Kind} {site.Id}; +{reward} credits, +{amount} contribution.");
                return Result(true,"Delivery accepted. Builders can use these bricks.");
            }
            default:return Result(false,"Unknown action.");
        }
    }
    void StartWork(string action,string target,int amount,int ticks)
    {
        _pending=action;_pendingTarget=target;_pendingAmount=amount;_pendingTicks=Math.Max(1,ticks);
        _playerState=action=="craft"?"Working at brick bench":"Gathering "+target;
    }
    void StepPlayer()
    {
        if(!_playerEnabled)return;
        if(!_growthRequested&&Completed>=3&&Housing<_workers.Count)
        {
            // Existing starting need is met, but actual worker population exceeds housing.
            _growthRequested=RequestCottage();
            if(_growthRequested)Log("Housing is below resident count. A new cottage is needed.");
        }
        if(_destinationId!="")
        {
            var d=_destination-_playerPosition;float dist=d.Length();
            if(dist<=5f*(float)Dt)
            {
                _playerPosition=_destination;
                _playerState="Arrived at "+(Places().FirstOrDefault(p=>p.Id==_destinationId)?.Name??_destinationId);
                _destinationId="";
            }
            else _playerPosition+=d/dist*(5f*(float)Dt);
            return;
        }
        if(_pendingTicks<=0)return;
        if(--_pendingTicks>0)return;
        if(_pending=="gather")
        {
            var material=_pendingTarget=="clay"?ItemType.Clay:ItemType.Straw;
            var source=_sources[material];
            // NPCs can deplete the same source during work. Recheck atomically.
            if(source.Quantity>=_pendingAmount&&Room(_playerBag,material)>=_pendingAmount)
            {
                Add(_playerBag,material,_pendingAmount);source.Quantity-=_pendingAmount;
                _playerState=$"Gathered {_pendingAmount} {_pendingTarget}";
            }
            else _playerState="Gathering failed: source or capacity changed.";
        }
        else if(_pending=="craft")
        {
            var r=Recipes.Get("brick").Value;
            if(r.Inputs.All(kv=>_playerBag.CountItem(kv.Key)>=kv.Value*_pendingAmount)&&
                Room(_playerBag,r.OutputType)>=_pendingAmount*r.OutputCount)
            {
                for(int i=0;i<_pendingAmount;i++)
                {
                    if(!r.ConsumeInputs(_playerBag))throw new InvalidOperationException("Player recipe debit drift");
                    foreach(var kv in r.Inputs)_transformedIn[kv.Key]+=kv.Value;
                    Add(_playerBag,r.OutputType,r.OutputCount);
                    _transformedOut[r.OutputType]+=r.OutputCount;
                }
                _practice+=_pendingAmount*r.OutputCount;
                _playerState=$"Crafted {_pendingAmount*r.OutputCount} brick";
            }
            else _playerState="Crafting failed; inputs retained.";
        }
        Log(_playerState);
        _pending="";_pendingTarget="";_pendingAmount=0;
    }
    public string PlayerSnapshot()
    {
        var offer=CurrentOffer();var audit=Audit();
        return JsonSerializer.Serialize(new{
            tick=Tick,time=Time,housing=Housing,population=_workers.Count,
            completed=Completed,projects=Projects,desired=Desired,placed=Placed,
            player=new{x=_playerPosition.X,z=_playerPosition.Y,state=_playerState,
                traveling=_destinationId!="",busy=_pendingTicks>0,workTicks=_pendingTicks,
                lastCommand=_lastCommand,credits=_credits,contribution=_contributed,practice=_practice,
                inventory=Materials.ToDictionary(Key,m=>_playerBag.CountItem(m))},
            merchant=new{brick=_merchantBag.CountItem(ItemType.Brick),price=MerchantPrice,credits=_merchantCredits},
            treasury=_treasury,creditTotal=_credits+_merchantCredits+_treasury,
            recipe= new{inputs=Recipes.Get("brick").Value.Inputs.ToDictionary(kv=>Key(kv.Key),kv=>kv.Value),seconds=Recipes.Get("brick").Value.CraftTime},
            offer=offer==null?null:new{siteId=offer.SiteId,quantity=offer.Quantity,pay=DeliveryPay,target=$"site:{offer.SiteId}"},
            places=Places().Select(p=>new{id=p.Id,name=p.Name,x=p.Position.X,z=p.Position.Y,kind=p.Kind,near=At(p.Id)}),
            sources=_sources.ToDictionary(kv=>Key(kv.Key),kv=>kv.Value.Quantity),
            stock=Materials.ToDictionary(Key,m=>_stock.CountItem(m)),
            jobs=_sites.Select(s=>new{id=s.Id,kind=s.Kind,x=s.Position.X,z=s.Position.Y,done=s.Done,total=s.Pieces.Count,complete=s.Complete,
                brick=s.Materials.CountItem(ItemType.Brick),incoming=s.Incoming[ItemType.Brick]}),
            agents=_workers.Select(a=>new{id=a.Id,name=a.Name,role=a.Role,x=a.Position.X,z=a.Position.Y,state=a.State,color=a.Color}),
            events=_events.Take(22).Select(e=>new{time=e.Time,text=e.Text}),
            audit=new{ok=audit.All(a=>a.Ok),detail=audit.Select(a=>new{material=a.Material,total=a.Total,expected=a.Expected,ok=a.Ok})}
        });
    }
}
