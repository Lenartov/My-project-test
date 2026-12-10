# Project instructions

Keep communicating with the user in Ukrainian. Write code, identifiers, code comments, and technical names in English. Preserve the user's other working and safety instructions.

## Main game and cleanup

The card game is the primary project. Its former `Assets/RealtimeCardPrototype` content is organized under `Assets/Scenes`, `Assets/Scripts`, `Assets/Art` and `Assets/Resources`; see `Docs/CardGameLayout.md` and its asset mapping. Preserve combat, campaign, boss and overworld content. The island/reveal/Blender pipeline is retained as related world-authoring work. `Docs/ProjectCleanup.md` and its manifest describe stage 1 cleanup and deliberately retained external dependencies. Do not remove resources merely because their folder or class name includes Prototype. Future asset moves must preserve Unity GUIDs and Resources keys. The `RealtimeCardPrototype` namespace and scene filenames are intentionally unchanged.

`Assets/Prototypes/TextMorpher` is explicitly retained by the user for future use. Keep its scene, scripts, shaders, material and dependencies during further cleanup.

For file-only reorganization, prefer filesystem moves with Unity closed and always move each asset with its `.meta` file. Do not launch Unity just to move files; leave final compilation/runtime validation for a separately requested Editor run.

The user's follow-up cleanup explicitly removed FSM, Skyden_Games, SaveObjectPosition, and Unity Visual Scripting, including the disabled legacy Enemy, SaveSystem, and remaining learning arena objects in the boss scene. Earlier retained-dependency lists are historical; do not restore these systems from them. Reveal tools now live under `Assets/Fragmentation`: `SurfaceFragments` is the persistent island workflow; `Voxelization` is the separate cube effect. The unused standalone SurfaceFragmentPrototype preview was removed; its shared CellFragmentBuilder is retained in `SurfaceFragments/Editor` with the same geometry algorithm and cache version. Preserve existing MonoScript/shader GUIDs, namespaces and Resources keys when reorganizing these tools.

## Island modeling and fragment pipeline

For island modeling, Blender/MCP export, reusable art assets, fragment baking, or island import tasks:

1. Read [Docs/IslandPipeline/README.md](Docs/IslandPipeline/README.md) first, then the relevant linked guide.
2. Distinguish implemented behavior from the documented target pipeline. Cross-island Mesh/data caching, linked JSON source updates, and an editor asset registry are implemented. The Blender exporter targets the Forest authoring scenes; generic Blender scene discovery and a shared generated-material cache remain future work. Read Docs/IslandPipeline/BlenderUpdates.md and current code before claiming a capability is ready.
3. Reuse canonical assets by stable `asset_id`; preserve `island_id`, `instance_id`, and port IDs when updating content. Do not duplicate geometry for placement-only changes.
4. Preserve editable source islands and the existing single-island bake/reveal workflow. Treat generated prefabs as derived output.
5. Do not launch Unity, run batch mode/builds, add dependencies or tests, or mutate Git state without the required user authorization. Creating or materially modifying serialized Unity assets requires explicit user authorization; a documentation request alone does not authorize those changes.

Changes outside this pipeline should follow their own relevant project context; these guides do not require refactoring unrelated systems.

## Hover visualization direction

The reminder from 2026-12-09 was acknowledged on 2026-12-10; do not repeat it. The user chose to keep the current terrain generation and implement a separate smoothed hover outline showing only the upper perimeter. Do not revert or reshape the actual tiles as part of hover styling. Picking, reveal, terrain geometry and graph contacts retain their exact original boundaries.

## Procedural ground baseline

On 2026-12-10 the user explicitly requested returning generation to the authored-island insertion checkpoint, before Warped Voronoi and the coast/seam rounding experiments. Keep the accepted smoothed upper hover outline and the separate water/reveal systems. Actual terrain rounding is limited to the four outer map corners through Map Corner Radius; do not reintroduce lake/coast fillets, warped/weighted cells, narrow-strip transfers or shared-seam repartition without a new request. Preserve custom island placement and baked prefab geometry.
