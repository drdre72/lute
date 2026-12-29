/* Only command calls and detached render snapshots. No JS economy or planner fallback. */
const status=document.getElementById('notice');
status.hidden=false;status.textContent='Loading the Lute .NET runtime…';
try {
    const {dotnet}=await import('./_framework/dotnet.js');
    const {getAssemblyExports,getConfig,runMain}=await dotnet.create();
    const exports=await getAssemblyExports(getConfig().mainAssemblyName);
    await runMain();
    const api=exports.Lute.Browser.Program;
    class Simulation {
        constructor(){this.accept(api.Reset());}
        accept(raw){Object.assign(this,JSON.parse(raw));}
        step(){this.advance(1);}
        advance(n){this.accept(api.Advance(n));}
        request(){const previous=this.needs.length+this.jobs.length;this.accept(api.RequestCottage());return this.needs.length+this.jobs.length>previous;}
        deplete(){this.accept(api.DepleteWood());}
    }
    window.LuteSim={Simulation,materials:['wood','clay','straw','stone','brick','plank'],plots:Array(8).fill(null)};
    status.hidden=true;
    await import('./app.js');
} catch(error) {
    console.error(error);
    status.hidden=false;status.textContent='C# runtime failed to start. This build does not fall back to the JavaScript simulation.';
    for(const button of document.querySelectorAll('button'))button.disabled=true;
}
