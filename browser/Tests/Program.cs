using System.Text.Json;
using Lute.Browser.Sim;
using Lute.Core.Building;
using Lute.Core.Spatial;
using Lute.Items;
using Lute.Crafting;
using Lute.Building;
using System.Numerics;

static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
static void Advance(VillageSimulation s,int count)
{
    for(int i=0;i<count;i++){s.Step();s.VerifyInvariants();}
}
// Verify actual source-linked production economics (not copied JS recipes).
var brick=Recipes.Get("brick").Value;
Require(brick.Inputs[ItemType.Clay]==2&&brick.Inputs[ItemType.Straw]==1&&brick.OutputCount==1,"Production brick recipe drift");
var inv=new LuteInventory();
Require(inv.AddItem(ItemType.Clay,2)==0,"Input storage");
Require(!brick.ConsumeInputs(inv)&&inv.CountItem(ItemType.Clay)==2,"Partial recipe consumed clay");
Require(inv.AddItem(ItemType.Straw,1)==0&&brick.ConsumeInputs(inv),"Complete craft failed");
Require(inv.CountItem(ItemType.Clay)==0&&inv.CountItem(ItemType.Straw)==0,"Recipe debit");
var small=new LuteInventory {SlotCount=1};
Require(small.AddItem(ItemType.Wood,501)==1&&small.CountItem(ItemType.Wood)==500,"Original stack limit");
Require(BrickSlot.Stretcher(2,0,1)!=BrickSlot.HalfStretcher(2,0,1),"BrickSlot form identity");
Require(Math.Abs(LuteUnits.ToMeters(LuteUnits.Meters(1.65f))-1.65f)<.0001f,"Unit round trip");
Require(DependencyGraph.TopologicalOrder(new[]{"a"},id=>id=="a"?new[]{"b"}:Array.Empty<string>()).SequenceEqual(new[]{"b","a"}),"Shared DAG dependency order");
var a=new VillageSimulation();var b=new VillageSimulation();
Advance(a,30000);Advance(b,30000);
Require(a.Completed==3&&a.Housing==10&&a.Placed>0,"Founding village did not finish");
Require(a.Snapshot()==b.Snapshot(),"Same-input replay differs");
Console.WriteLine($"Founding village: {a.Completed} structures, {a.Placed} pieces, housing {a.Housing}");
Require(a.RequestCottage(),"Expansion request rejected");
Require(a.Housing==10,"Planned house prematurely counted");
Advance(a,20000);
Require(a.Completed==4&&a.Housing==15,"Fourth cottage did not complete");
Console.WriteLine($"Expansion: {a.Completed} structures, {a.Placed} pieces, housing {a.Housing}");
var fault=new VillageSimulation();Require(fault.DepleteWood(),"Fault injection failed");Advance(fault,30000);
Require(fault.Completed<3,"Depleted wood produced phantom completion");
Require(fault.Audit().All(r=>r.Ok),"Fault conservation");
var fresh=new VillageSimulation();Require(fresh.Tick==0&&fresh.Housing==0&&fresh.Projects==0,"Reset leaked state");
Console.WriteLine("PASS: production recipe source linkage, inventory limits, shared core geometry/DAG, deterministic replay, expansion, material conservation, depletion, reset");


PlayerLoopTests.Run();
