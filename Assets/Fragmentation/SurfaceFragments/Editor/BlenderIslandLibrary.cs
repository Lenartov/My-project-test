using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurfaceFragments.Editor
{
    [CreateAssetMenu(menuName = "Surface Fragments/Blender Island Library", fileName = "BlenderIslandLibrary")]
    public sealed class BlenderIslandLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class AssetBinding
        {
            public string assetId;
            public GameObject prefab;
            public GameObject model;
            public string exportSignature;
        }

        [Serializable]
        public sealed class MaterialBinding
        {
            public string name;
            public Material material;
        }

        [Serializable]
        public sealed class IslandBinding
        {
            public string islandId;
            public string jsonPath;
            public GameObject sourcePrefab;
        }

        public string libraryFolder = "Assets/IslandLibrary/Imported";
        public string islandsFolder = "Assets/Islands/Imported";
        public List<AssetBinding> assets = new List<AssetBinding>();
        public List<MaterialBinding> materials = new List<MaterialBinding>();
        public List<IslandBinding> islands = new List<IslandBinding>();
    }
}
