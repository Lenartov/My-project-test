# Frontier growth experiment

The organic replacement now has a runtime adapter and is active in the test scene. Use **Open Organic Map Plan (2D)** in its Inspector; see [OrganicPlanning.md](OrganicPlanning.md). This frontier setup is retained disabled for comparison.

The scene `Assets/Scenes/Combat/RealtimeCardPrototype.unity` retains **Frontier Growth Experiment**, **Procedural Ground Experiment** and the original **Island Water** root disabled. To compare this frontier version, disable **Organic Ground Experiment** and enable **Frontier Growth Experiment**. A snapshot of the control scripts and saved scene is in `ProjectBackups/ControlGenerator-2026-12-10`; this is a local archive, not a Git commit.

## Use

Enter Play Mode to generate the configured 24-tile map. Show All On Start is enabled. The inherited generator Inspector provides Regenerate Field, Open All, Close All and individual region controls. The existing perspective camera, mouse hover/click handling, smoothed upper outline, fragment reveal and water shaders are reused.

- **Seed** controls repeatability within this algorithm and settings.
- **Region Count** includes both procedural and authored tiles.
- **Tile Span** controls the typical procedural tile size, default 20 local units.
- **Shape Variation** changes procedural cap depth/shoulders.
- **Custom Tile Chance** controls additional catalog-platform attempts while the requested catalog count is not reached. Early/remaining-slot attempts also prioritize the catalog quota.
- **Island Catalog** supplies the existing baked prefabs, selection weights, instance limits, count range and common surface elevation.
- Fragment Size, Base Thickness, Bevel Width, colors and Reveal Settings retain their existing meaning. The current outline radius is configured on Fragment Ground Interaction.

To return to the control, leave Play Mode, disable Frontier Growth Experiment, and enable both the original Procedural Ground Experiment and original Island Water. Only one generator/water setup should run at a time. Switching back does not require restoring source files.

## Geometry

The builder starts with a small six-sided procedural tile. It ranks exposed perimeter edges using distance from the origin plus seeded variation, favoring compact growth. Procedural tiles copy an attachment edge or a short contiguous perimeter chain, then add an irregular polygonal cap. Concave sections can be filled by attaching across both sides of the notch.

Catalog platforms are placed whole. Their footprint is scaled/rotated/translated to dock a supporting edge against the frontier. This mode uses free Y alignment to the chosen edge, rather than the catalog's absolute rotation list. Platform meshes, editable sources and the shared baked cache are unchanged. Concave footprints such as the L platform are supported through the existing convex decomposition.

Every candidate is checked for overlap, a single closed exposed perimeter and acute outer corners. Candidates that create a disconnected component or a closed unfilled pocket are rejected. Accepted procedural/authored pieces are appended; earlier pieces are not cropped or redistributed. Region boundaries and graph ports are derived after layout construction. This gives one connected filled land footprint, with possible open bays and a free outer silhouette.

Generation builds the layout sequentially in memory and then uses the common runtime mesh/reveal pipeline. It is not a live add-one-tile API. Regeneration recreates the map. This first experiment is flat: elevation comes from the catalog's common surface level, with no independently generated lakes or raised/lowered tiles. The separate water component surrounds the land and follows the resulting coast. Water/elevation tile selection remains a later step.

`FragmentFrontierGenerator` supplies a different layout through the small virtual factory in Fragment Ground Generator. The original Voronoi factory and all of its local remnant cleanup remain available. Both layout types use the same mesh builder, ports, map component, interaction and water integration.

## Verification

Unity 6000.3.10f1 compiled the change. Seeds 12345 and 54321 each generated 24 connected nodes, two authored platforms and 27 convex parts; metadata construction for both layouts took about 303 ms combined. The single-perimeter check runs for every accepted addition.

One Play session generated the configured scene with 24 nodes, two authored platforms, 38 contacts, 18,238 procedural fragments and 445,488 procedural vertices. Animated close/reopen completed, all 27 convex-part picking samples matched their node, and the camera remained perspective. Play Mode was stopped and auto tick disabled afterward. A diagnostic initially used Camera.main, but this scene uses an explicitly assigned camera; the inspection was corrected without changing camera tags or production behavior.

Manual checks: inspect growth silhouettes with other seeds/counts, whole-platform docking and coast appearance; hover while panning/orbiting, close/open neighboring regions, and switch back to the control setup. Visual quality and performance across arbitrary catalogs or very large counts are not exhaustively verified.
