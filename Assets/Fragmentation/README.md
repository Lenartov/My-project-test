# Fragmentation and reveal effects

Two separate effects share this folder:

- [SurfaceFragments](SurfaceFragments/README.md): persistent island authoring, Blender updates, shared mesh cache, fragment reveal and map generation. `Runtime` contains saved data and playback, `Editor` contains import/baking and `CellFragmentBuilder`, and `Shaders` contains the fragment reveal shader.
- [Voxelization](Voxelization/README.md): the independent cube voxelization tool and GPU reveal effect, including its existing single-object and hierarchy workflows.

The separate [procedural ground experiment](SurfaceFragments/ProceduralGround.md) generates transient runtime terrain regions using the existing fragment shader and map reveal, without changing saved island generation.

The former standalone `SurfaceFragmentPrototype` preview was removed after checking for scene/prefab references. Its cutting algorithm is now `SurfaceFragments/Editor/CellFragmentBuilder.cs`. The algorithm and cache version are unchanged, so this reorganization does not require rebaking islands or clearing the shared cache.

Source islands remain in `Assets/Islands`, canonical art in `Assets/IslandLibrary`, shared geometry in `Assets/Generated/FragmentLibrary`, and voxel resources in `Assets/Resources/VoxelModels`. Asset GUIDs, runtime component names, shader names and Resources keys are preserved. See the [island pipeline](../../Docs/IslandPipeline/README.md).
