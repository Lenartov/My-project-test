# Project instructions

Keep communicating with the user in Ukrainian. Write code, identifiers, code comments, and technical names in English. Preserve the user's other working and safety instructions.

## Main game and cleanup

The card game in `Assets/RealtimeCardPrototype` is the primary project. Its combat, campaign, boss and overworld content must be preserved. The island/reveal/Blender pipeline is retained as related world-authoring work. `Docs/ProjectCleanup.md` and its manifest describe stage 1 cleanup and deliberately retained external dependencies. Do not remove resources merely because their folder or class name includes Prototype. Future asset moves must preserve Unity GUIDs and Resources keys.

`Assets/Prototypes/TextMorpher` is explicitly retained by the user for future use. Keep its scene, scripts, shaders, material and dependencies during further cleanup.

## Island modeling and fragment pipeline

For island modeling, Blender/MCP export, reusable art assets, fragment baking, or island import tasks:

1. Read [Docs/IslandPipeline/README.md](Docs/IslandPipeline/README.md) first, then the relevant linked guide.
2. Distinguish implemented behavior from the documented target pipeline. Cross-island Mesh/data caching, linked JSON source updates, and an editor asset registry are implemented. The Blender exporter targets the Forest authoring scenes; generic Blender scene discovery and a shared generated-material cache remain future work. Read Docs/IslandPipeline/BlenderUpdates.md and current code before claiming a capability is ready.
3. Reuse canonical assets by stable `asset_id`; preserve `island_id`, `instance_id`, and port IDs when updating content. Do not duplicate geometry for placement-only changes.
4. Preserve editable source islands and the existing single-island bake/reveal workflow. Treat generated prefabs as derived output.
5. Do not launch Unity, run batch mode/builds, add dependencies or tests, or mutate Git state without the required user authorization. Creating or materially modifying serialized Unity assets requires explicit user authorization; a documentation request alone does not authorize those changes.

Changes outside this pipeline should follow their own relevant project context; these guides do not require refactoring unrelated systems.
