# Procedural ground materials

The active Organic Ground Experiment uses two persistent assets:

- `Assets/Art/Materials/ProceduralGrass.mat` for the upper surface and bevel caps.
- `Assets/Art/Materials/ProceduralSoil.mat` for side walls, undersides and interior layers.

They are assigned to **Grass Material / Soil Material** on Fragment Ground Generator. The material assets are shared directly by generated renderers. Changing their color, texture, emission or lighting settings updates the running map immediately. Replacing a material reference or changing mesh/UV settings requires Regenerate Field. Generated Meshes have two submeshes and white vertex colors; the material provides the palette without a second vertex tint or an extra procedural grain multiplier. Regeneration and Clear Field do not destroy these shared assets.

## Matching the existing islands

The Forest platforms use a small grass palette. The dominant surface on the clearing platform is **Island Grass Edge**, RGB approximately `(0.24, 0.52, 0.065)`. Fresh `(0.285, 0.57, 0.078)` and Deep `(0.225, 0.485, 0.06)` are intentional variations. Procedural Grass copies the actual baked Edge material properties, keeping its base color, white base map and diffuse lighting behavior. Source/baked prefab materials and cached meshes were not modified.

The earlier generated terrain wrote Inspector sRGB colors straight into Mesh vertex colors, which a Linear shader consumes as linear values. The material color on a baked island follows Unity's color-property conversion. These unequal input paths made matching Inspector RGB values render differently. The material palette avoids the mismatch; the legacy vertex-color fallback also now converts Inspector colors with `Color.linear` when the active color space is Linear.

An eyedropper sampling the final Game view includes light, shadows, fog and post-processing. Copy the source material's Base Color to match its underlying albedo. A uniform procedural material cannot simultaneously duplicate every Fresh/Deep patch and tree shadow; compare unshadowed areas of the same palette color.

## Controls

Both assets use the existing **Surface Fragments/URP Reveal** shader, retaining animated shadows, depth and per-group MaterialPropertyBlock overrides.

- **Base Color / Base Map:** surface tint and optional texture. Texture Scale on the generator controls the generated UV density.
- **Emission Color:** HDR emission, available in either lighting mode. Bloom depends on the scene's post-processing.
- **Ambient Occlusion:** scales ambient illumination.
- **Enable PBR Lighting:** optional URP physically based lighting. Its default is off to match the currently baked Forest palette and preserve the existing island look.
- **Metallic / Smoothness / Specular Highlights / Environment Reflections:** affect PBR mode. Grass normally stays nonmetallic with low smoothness. Reflections depend on the scene environment/probes. Enable the same lighting mode/settings on the baked platform material if it must continue matching after such changes.

The shader's new properties default to the previous diffuse result for existing materials. The PBR branch uses URP's `UniversalFragmentPBR` rather than an independent approximation; fragment animation remains shared by forward, shadow and depth passes.

Both material slots must be assigned together and use the reveal shader. Leaving both empty retains the older generated-material/vertex-color workflow; those fallback color fields are hidden when persistent materials are assigned to avoid ineffective color edits. No rebake of authored islands is needed.

## Verification

Unity 6000.3.10f1: all ten generated region/apron renderers use the two persistent materials and white vertex colors. Procedural Grass and the baked reference have identical Base Color values. The optional PBR variant was rendered without shader errors using a temporary material, then restored. Close-up review was made with hover/navigation temporarily disabled in Play Mode; those temporary changes are discarded on exit. Manual review should compare unshadowed grass patches, then try a material color change, PBR smoothness/reflections and region reveal/shadows under the scene light.
