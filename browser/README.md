# Lute browser migration — Gate B1
**Intent:** preserve the working S&Box game and first browser proof of concept; replace the prototype's invented JavaScript economy with a native C# migration host that directly references the existing Lute.Core project and original gameplay definitions. Zero runtime LLM calls. No PlayerDialogue or external agent API. No public deployment.

## Source boundary (pinned base: e5e21c052c67a6a72c4c6c9dd7f1259915532f64)

| Existing implementation | B1 disposition |
| --- | --- |
| Lute.Core spatial math, DirectedTask, BuilderState, DependencyGraph | ProjectReference; the real types perform bounds conversion, task state and dependency enforcement. |
| ItemDefs, InventorySlot, LuteInventory, CraftRecipe, Recipes | Direct source links. Two narrow compile guards remove S&Box Component/property/lifecycle only in the browser build; existing S&Box path unchanged. All inventory operations and recipes remain shared. |
| SettlementNeed, BrickSlot, GodTraits | Source links. Need counts and god metadata used in host; BrickSlot identity tested, production corner geometry is not yet rendered. |
| ResourceRegistry, ProductionPlanner, LogisticsPlanner, ConstructionDirector, ReservationManager, SurveyorController, NPC movement | Engine-bound. B1 host is a bounded adapter/scenario with simplified claims and travel. Do NOT claim production parity. Next: extract authoritative services one at a time and make both adapters consume them. |
| ConstructionEventBus and CompletionEffectsManager | Browser event history and housing effect are explicit B1 adapter behavior. Production event bus and workstation activation not yet ported. |
| Blueprint / CornerBondResolver / RepresentationCollapser | Preserve current coarse test geometry and batch rendering for B1. Export authoritative production blueprint/BrickSlots in B2; do not recreate the tuned corner geometry by eye. |
| PlayerDialogue / AgentCommunication | Deliberately excluded. Typed commands only. |

## Build and play
.NET 10 SDK and wasm-tools are required. The source stays in this repository. Neither the existing S&Box project nor the existing private browser site is replaced by an unverified build.
```sh
dotnet workload install wasm-tools
bash browser/tools/build.sh
python3 -m http.server 8080 --directory browser/out/site
```
Open localhost:8080. The JS module is a command/snapshot bridge, not an alternate simulation. Failure to initialize the compiled .NET runtime is explicit. The visual assets remain the original proof-of-concept placeholders until verified assets are recovered.

## Acceptance criteria
- Native .NET invariant suite passes: original clay+straw -> brick recipe, shared item stack and inventory behavior, DAG and spatial units, identical replay, 3 initial builds, 4th cottage requested after completion, capacity updated only after completion, depleted wood blocks completion, material conservation and reset.
- Compiled WebAssembly actually runs in Chromium: step, request, deplete, audit. No fallback to JavaScript simulation.
- Inspect 3D UI and walking view before updating private preview.
- Do not merge into main until both browser gates and a native S&Box regression build pass.
- The present scenario uses 11 illustrative names and a newly exposed straw source; these are not the production NPC roster, movement or exact building scale. The browser adapter has not replaced the production director and registry.

## Asset recovery gate (B1a)
Historical commit `bfbaa294df6b52a407f7c9ff78e352c02e020bfd` explicitly updates the colored Alice model at `models/agent_body.glb`. Later `84659cb905845c75db09fb4a914c74121d050aa8` mentions a replacement GLB from a scrap ZIP and gitignored binary files. Current `NPCSpawner.cs` loads `models/citizen/citizen.vmdl` from S&Box. The earlier Godot model is a better browser recovery candidate. Current castle-kit VMDLs refer to FBX sources that are not available in the current GitHub contents lookup.

```sh
git fetch --no-tags --depth=1 origin bfbaa294df6b52a407f7c9ff78e352c02e020bfd
python3 browser/tools/recover_alice.py
```
The script recovers the exact historical blob, validates its GLB 2 header, inventories meshes/skins/animations/materials/images and records SHA-256. Local asset bytes stay ignored; the CI report contains metadata only. Verify the original asset's provenance, texture dependencies, rig, scale, walking clip and permissions before private browser integration. The repo is not proof that every binary is licensed for redistribution. No new third-party models are substituted.

## Next gates
B2 – replace coarse pieces with actual blueprint IR exports and canonical BrickSlot placements; preserve alternation, sizes, origin, occupancy and finalized representation.
B3 – extract the production task director, resource ledger/reservations, planners and needs into instance-owned engine-neutral services; run same seeds in both hosts, compare per-tick digest and event order.
B4 – export and integrate approved original character rigs + walk clips, nav updates, visual/collision parity; independent player camera.
B5 – stress performance, save/resume, deterministic replay and depletion/recovery scenarios; only then promote browser to primary development target.

The initial browser test remains a fallback playable proof of concept, not a production port. S&Box remains authoritative until parity is demonstrated.
