using System.Runtime.InteropServices.JavaScript;
using Lute.Browser.Sim;

namespace Lute.Browser;

public static partial class Program
{
    static VillageSimulation _world = new();
    public static void Main() { }
    [JSExport]
    public static string Reset()
    {
        _world = new();
        return _world.Snapshot();
    }
    [JSExport]
    public static string Snapshot() => _world.Snapshot();
    [JSExport]
    public static string Advance(int count)
    {
        for(int i=0;i<Math.Clamp(count,0,100);i++) _world.Step();
        _world.VerifyInvariants();
        return _world.Snapshot();
    }
    [JSExport]
    public static string RequestCottage()
    {
        _world.RequestCottage();
        return _world.Snapshot();
    }
    [JSExport]
    public static string DepleteWood()
    {
        _world.DepleteWood();
        return _world.Snapshot();
    }
}
