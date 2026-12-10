using System;
using UnityEngine;

namespace SurfaceFragments
{
    [DisallowMultipleComponent]
    public sealed class FragmentFrontierGenerator : FragmentGroundGenerator
    {
        [SerializeField, Min(1f)] private float tileSpan = 20f;
        [SerializeField, Range(0f, 1f)] private float shapeVariation = 0.35f;
        [SerializeField, Range(0f, 1f), Tooltip("Chance to try another catalog platform while the requested catalog count is not reached.")]
        private float customTileChance = 0.2f;

        public override void ValidateSettings()
        {
            base.ValidateSettings();
            if (!float.IsFinite(tileSpan) || tileSpan < 1f || !float.IsFinite(shapeVariation) ||
                shapeVariation < 0f || shapeVariation > 1f || !float.IsFinite(customTileChance) ||
                customTileChance < 0f || customTileChance > 1f)
                throw new ArgumentException("Use Tile Span at least 1 and variation/custom chance in [0, 1].");
        }

        public override double EstimateVertices()
        {
            ValidateSettings();
            return LayoutRegionCount * Math.Pow(tileSpan / LayoutFragmentSize + 4d, 2d) *
                Math.Ceiling(LayoutThickness / LayoutFragmentSize) * 60d;
        }

        internal override FragmentGroundLayout CreateLayout()
        {
            return FragmentFrontierLayout.Build(LayoutSeed, LayoutRegionCount, tileSpan, shapeVariation,
                customTileChance, LayoutFragmentSize, LayoutThickness, LayoutCatalog);
        }
    }
}
