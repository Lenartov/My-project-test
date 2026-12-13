# Project instructions

Keep communicating with the user in Ukrainian. Write code, identifiers, code comments, and technical names in English. Preserve the user's other working and safety instructions.

## Standing Unity permissions

For this project, the user grants standing permission for the following actions. These instructions override the global Unity Assets and Validation confirmation requirements and satisfy earlier permission requirements in project guides and briefs.

- For validation, use only background commands that keep the user's current window focused. Unity batch mode is allowed for imports and compilation checks without separate confirmation. Do not use Computer Use, simulate input, activate windows, or interrupt the user's running Editor session for testing. Skip checks that cannot run in the background.
- Create and modify scenes, prefabs, ScriptableObjects, materials, catalogs, serialized component references and other Unity assets as needed for the task. Proceed without asking for confirmation or first offering manual Editor setup.
- Keep the existing rules for project builds, automated tests, dependencies and Git operations.

## Main game and cleanup

The card game is the primary project. Its former `Assets/RealtimeCardPrototype` content is organized under `Assets/Scenes`, `Assets/Scripts`, `Assets/Art` and `Assets/Resources`; see `Docs/CardGameLayout.md` and its asset mapping. Preserve combat, campaign, boss and overworld content. The island/reveal/Blender pipeline is retained as related world-authoring work. `Docs/ProjectCleanup.md` and its manifest describe stage 1 cleanup and deliberately retained external dependencies. Do not remove resources merely because their folder or class name includes Prototype. Future asset moves must preserve Unity GUIDs and Resources keys. The `RealtimeCardPrototype` namespace and scene filenames are intentionally unchanged.

`Assets/Prototypes/TextMorpher` is explicitly retained by the user for future use. Keep its scene, scripts, shaders, material and dependencies during further cleanup.

For file-only reorganization, prefer filesystem moves with Unity closed and always move each asset with its `.meta` file. Reopen Unity when useful for validation.

The user's follow-up cleanup explicitly removed FSM, Skyden_Games, SaveObjectPosition, and Unity Visual Scripting, including the disabled legacy Enemy, SaveSystem, and remaining learning arena objects in the boss scene. Earlier retained-dependency lists are historical; do not restore these systems from them. Reveal tools now live under `Assets/Fragmentation`: `SurfaceFragments` is the persistent island workflow; `Voxelization` is the separate cube effect. The unused standalone SurfaceFragmentPrototype preview was removed; its shared CellFragmentBuilder is retained in `SurfaceFragments/Editor` with the same geometry algorithm and cache version. Preserve existing MonoScript/shader GUIDs, namespaces and Resources keys when reorganizing these tools.

## Island modeling and fragment pipeline

For island modeling, Blender/MCP export, reusable art assets, fragment baking, or island import tasks:

1. Read [Docs/IslandPipeline/README.md](Docs/IslandPipeline/README.md) first, then the relevant linked guide.
2. Distinguish implemented behavior from the documented target pipeline. Cross-island Mesh/data caching, linked JSON source updates, and an editor asset registry are implemented. The Blender exporter targets the Forest authoring scenes; generic Blender scene discovery and a shared generated-material cache remain future work. Read Docs/IslandPipeline/BlenderUpdates.md and current code before claiming a capability is ready.
3. Reuse canonical assets by stable `asset_id`; preserve `island_id`, `instance_id`, and port IDs when updating content. Do not duplicate geometry for placement-only changes.
4. Preserve editable source islands and the existing single-island bake/reveal workflow. Treat generated prefabs as derived output.
5. The standing Unity permissions above apply to this pipeline as well. Keep documentation-only tasks scoped to documentation.

Changes outside this pipeline should follow their own relevant project context; these guides do not require refactoring unrelated systems.

## Hover visualization direction

The reminder from 2026-12-09 was acknowledged on 2026-12-10; do not repeat it. The user chose to keep the current terrain generation and implement a separate smoothed hover outline showing only the upper perimeter. Do not revert or reshape the actual tiles as part of hover styling. Picking, reveal, terrain geometry and graph contacts retain their exact original boundaries.

## Procedural ground baseline

On 2026-12-10 the user explicitly requested returning generation to the authored-island insertion checkpoint, before Warped Voronoi and the coast/seam rounding experiments. Keep the accepted smoothed upper hover outline and the separate water/reveal systems. Actual terrain rounding is limited to the four outer map corners through Map Corner Radius; do not reintroduce lake/coast fillets, warped/weighted cells, narrow-strip transfers or shared-seam repartition without a new request. Preserve custom island placement and baked prefab geometry.

On 2026-12-10 the user subsequently authorized local cleanup of small/thin remnants beside custom-island cutouts. Prefer deleting eligible shoreline attachments into empty/water space; landlocked attachments may transfer to a larger procedural neighbor with a stronger shared contact. This does not authorize restoring the discarded global coast-rounding or seam-repartition algorithms. Keep authored prefab geometry and the accepted hover styling unchanged.

## Frontier growth experiment

On 2026-12-10 the user authorized a separate frontier-growth generator and a new scene setup. `Frontier Growth Experiment` is enabled in the Combat RealtimeCardPrototype scene. The previous `Procedural Ground Experiment` and original `Island Water` root are retained disabled. Preserve both modes. The control snapshot is `ProjectBackups/ControlGenerator-2026-12-10`; see `Assets/Fragmentation/SurfaceFragments/FrontierGrowth.md` for settings, limitations and switching modes. The first growth version is flat, uses existing baked catalog platforms and never recuts accepted region pieces. The common rendering/reveal/hover/water pipeline is reused through an overridable layout factory. Do not treat free-edge growth as implemented height/water-tile selection or a live incremental expansion API.

## Organic planning replacement

The user subsequently authorized the land/water-first recommendation with elongated, bent, predominantly rounded regions and a free mainland silhouette. After approving the 2D shapes, they authorized continuing to runtime. `FragmentOrganicPlan`, `FragmentOrganicGenerator` and **Tools > Surface Fragments > Organic Map Plan** now share one layout; see `Assets/Fragmentation/SurfaceFragments/OrganicPlanning.md`. `Organic Ground Experiment` is active in the test scene; Frontier Growth Experiment and the older Voronoi/water roots are retained disabled. The new mode reserves whole catalog platforms with a land apron, places intentional lakes, grows connected regions on a hidden fine hex lattice, and smooths a canonical shared boundary graph. Each prefab and its generated apron share the existing prefab-root reveal group. Exact geometry/picking borders are retained; graph reveal paths alone are simplified within half Fragment Size. Minimum/Maximum Islands override the catalog count unless Use Catalog Island Count is enabled. The user's later preview settings were copied to the scene. This version is flat; heights, rivers and procedural-map persistence are not implemented. Preserve the accepted hover effect, baked sources/cache and older modes.

## Ground material palette

On 2026-12-10 the organic checkpoint was pushed as `378b9db3`, then the user authorized fixing terrain color matching and adding editable materials. The active organic setup uses `Assets/Art/Materials/ProceduralGrass.mat` and `ProceduralSoil.mat`. Generated terrain has separate grass/soil submeshes and white vertex colors; its palette comes from persistent material assets. The legacy vertex-color mode now converts Inspector sRGB colors to Linear when needed. Procedural Grass matches the baked Forest **Grass Edge** material, which covers most of the clearing platform; Fresh/Deep remain intentional authored variations. The common reveal shader retains diffuse lighting by default and exposes optional PBR plus emission; do not silently enable PBR on old baked materials or replace their palette. See `Assets/Fragmentation/SurfaceFragments/GroundMaterials.md`. Preserve both older generator variants and source/baked prefab resources.
