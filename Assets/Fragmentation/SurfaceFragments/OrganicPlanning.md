# Organic map planning

The organic generator now uses the same plan in the **2D preview and runtime 3D terrain**. `Organic Ground Experiment` is enabled in `Assets/Scenes/Combat/RealtimeCardPrototype.unity`. Both older scene generator setups remain disabled and available for comparison.

For grass/soil appearance, editable material assets and matching the baked Forest palette, see [GroundMaterials.md](GroundMaterials.md).

## Open and use

- Select **Organic Ground Experiment** and click **Open Organic Map Plan (2D)**. This copies its Organic Settings and Island Catalog into the planning window. Opening from an older generator copies only its Seed, Region Count and Island Catalog.
- Alternatively use **Tools > Surface Fragments > Organic Map Plan** and assign an Island Catalog.
- Click **Generate Plan** after changing settings. **Next Seed** changes the seed and regenerates. Play Mode is unnecessary.
- **Minimum Islands / Maximum Islands** select an inclusive seeded count range, default 2–3. **Use Catalog Count** instead reads the catalog's existing Minimum Count / Maximum Count. The catalog itself is not changed by these controls. Its Entries list is the pool: add any number of valid baked prefabs, with their weights and maximum instance counts. Catalog Pool displays the entry count, not the number to spawn. Zero-weight entries are not selected. A too-small/full pool or insufficient inland space may place fewer platforms; the preview reports requested versus placed counts.
- **Apply Settings To 3D Generator** copies the window's settings/catalog to its linked scene component. In Edit Mode then enter Play Mode; during Play Mode use **Regenerate Field** in the component Inspector. Editing the preview alone does not silently change scene configuration.
- Colors identify reveal regions; the dark thin lines are shared boundaries, not gaps. Gold polygons show exact catalog prefab footprints. Each gold platform and its surrounding colored land form one planned logical region.
- Turn off **Region Colors** to judge the mainland and lake silhouettes without region boundaries. Click an area to inspect its ID/area and select its source prefab. **Save Preview PNG** exports the displayed plan without labels.

## Algorithm

1. Construct one free mainland outline from smoothly joined, overlapping ellipses along a bent spine. Its orientation and lobe sizes depend on Seed. There is no rectangular fill requirement.
2. Choose catalog platforms with the existing weights, maximum instances, count range and allowed rotations. Reserve conservative circular areas around whole scaled/rotated footprints, plus a terrain apron. The reservation must fit inland and stay clear of other reservations. Source and baked prefab assets remain untouched.
3. Place intentional elliptical lakes, with clearance to the coast, other lakes and platform reservations. Unplaceable features are reported as placed/requested counts; nothing is silently squeezed into a thin gap.
4. Sample this plan on a fine hex lattice. Retain the main connected land component. The lattice is an internal sampling representation, not the final visible tile shape or a macro tile size restriction.
5. Seed the remaining regions with connected bent strokes. Grow all regions together with a deterministic multi-source Dijkstra queue. Per-region speed and a smooth directional cost field vary size, elongation and curvature. Every land sample has exactly one owner and a settled predecessor of that owner.
6. Remove local label spikes only when removing that cell preserves its original region's local connectivity. Do not cut or resize the mainland during label cleanup.
7. Extract one canonical boundary graph. Relax shared degree-two boundary vertices; triple junctions remain shared. Both sides reference the same vertex indices. Bound displacement to preserve the sampling faces and reject an inverted face explicitly. Exact prefab footprint overlays stay unchanged.

This is a controlled region-growing experiment, not WFC or a claim to recreate Civilization's generator. S/G-like curves are possible outcomes controlled by Elongation/Bend, not a guarantee that every region has a particular letter shape. Triple junctions can retain corners: independently rounding each region would open gaps.

## Parameters

| Parameter | Meaning |
| --- | --- |
| Map Scale | Overall scale of the free landmass, not a rectangular boundary |
| Silhouette Variation | Bending and lobe variation of the mainland |
| Region Count | Total logical regions, including platform reservations |
| Size Variation | Spread in procedural region growth speeds; does not impose an exact area quota |
| Elongation | Length of initial strokes and preference for growth along a direction |
| Bend | Curvature of strokes and the spatial direction field |
| Lake Count / Lake Radius | Requested intentional lakes and their typical short radius |
| Minimum Land Width | Conservative placement clearance between lakes, coast and platform reservations; not a formal lower bound on every reveal-region neck |
| Platform Apron | Extra land reserved outside the platform's bounding radius; concave prefab notches belong to the same planned region |
| Sample Size | Fine planning resolution, independent of Fragment Size; smaller is smoother and more expensive |
| Border Smoothing | Shared contour relaxation passes, 0 disables it; movement is bounded to preserve sampling faces |

The interactive preview has a budget of 220 samples per map radius and 64 smoothing passes. Minimum Land Width must span at least three sampling cells. Invalid settings are shown in the window. These are preview resolution constraints, not restrictions on imported mesh geometry.

## Scope and next stage

`FragmentOrganicGenerator` adapts the plan to the common terrain/reveal host. Canonical boundaries are used directly for rendering, picking and shoreline foam; topology is not rebuilt by comparing all triangulation edges. Concave outer loops are decomposed and adjacent convex ears merged. Lake loops are subtracted as holes, including when a lake lies completely inside one reveal region.

For an authored region only its own terrain mesh is cut around the exact prefab footprint. The prefab remains whole and keeps its existing root `FragmentRevealGroup`; **Generated Terrain Apron** is another renderer owned by that same group. A small transform hierarchy cancels prefab root scale/rotation for the generated apron, while group-local ports use the actual prefab root matrix. Baked prefab resources and the shared mesh cache are reused unchanged.

Each contiguous shared contact produces one graph link/polyline. Only the reveal-control polyline is simplified with an error tolerance of half Fragment Size; both sides use the same simplified path. This avoids passing every sub-fragment contour edge through CPU coverage calculations and the GPU. Terrain, hover/picking and shoreline borders retain the exact plan vertices.

Runtime terrain uses the existing square fragment grid and reveal shader. Fully filled grid fragments are consolidated across decomposition cuts; boundary fragments retain their clipped geometry. Bevel searches are spatially restricted to nearby exposed edges. Hover/click, arbitrary Open/Close, neighbor previews, camera and water reuse the existing implementations. Reveal Duration remains in Reveal Settings.

This version remains flat at the catalog's Surface Elevation (zero without a catalog). Height levels, rivers, runtime persistence and saving this procedural map as baked Mesh assets are not implemented in this mode. Existing single-island baking and the older height-enabled control remain available.

## Validation

Review both color and land-only previews, several seeds, zero lakes/catalog, high elongation/bend, and platform placement counts. Confirm every region remains connected, all land is assigned, shared edges have identical endpoints, and smoothing preserves positive face areas. Repeat with the same seed/settings to check repeatability. Visual acceptance of the shapes is separate from these technical checks.

Unity 6000.3.10f1 compiled the original 2D stage without errors. Before adding the count override, seeds 12345, 12346 and 54321 each produced 24 connected regions, two catalog platforms and two lakes using the Forest catalog's 2–2 range. Repeating 12345 reproduced cell ownership and shared vertex positions exactly. A separate no-catalog/no-lake plan with maximum elongation, bend and 64 smoothing passes also completed. Review images and temporary inspection code are under `ProjectBackups/OrganicPlanning-2026-12-10` and `Temp`, respectively; neither is a persistent test suite. No scene changes or Play Mode run were needed for that first stage.

The runtime stage preserves the user's later preview settings: Seed 12348, 10 regions, eight small lakes, Bend 0.16, Smoothing 4. It adds the 2–3 count override; this seed selects and places three different catalog platforms. Layout conversion checks compared land/apron areas against the plan. The final Play Mode generation produced 10 nodes, three prefab+apron groups, 22 graph contacts, 45,112 procedural fragments and 1,101,097 procedural vertices. Animated Close/Open completed; the measured Close call fell from 656 ms before contact simplification to 22 ms afterward on this Editor (before the final triangulation precision adjustment). These call timings are not a frame-rate or general performance guarantee. Picking checks matched all 10 regions, and apron transform error was below 0.000001. Play Mode was stopped and auto tick disabled. Restore snapshots and review images are in `ProjectBackups/OrganicRuntime-2026-12-10`; inspection scripts are temporary under `Temp`.

Manual review: inspect coastline/lake holes at close range; hover and click both procedural and prefab-containing regions; close/open neighboring regions to inspect the moving preview front; vary island count and seed; apply a modified preview then regenerate. Larger catalogs, nonuniform prefab roots and very dense maps still warrant visual/performance review in Unity.

Dense procedural contours use a tighter decomposition tolerance than imported footprints, whose original default is unchanged. Plan areas/centroids accumulate in double precision. This also verified the case of a single region surrounding two whole lake holes: converted land area matches the smoothed plan, rather than losing nearly-collinear shoreline samples during triangulation.
