using System;
using UnityEngine;

namespace SurfaceFragments
{
    [DisallowMultipleComponent]
    public sealed class FragmentOrganicGenerator : FragmentGroundGenerator
    {
        [SerializeField] private FragmentOrganicPlan.Settings organicSettings = new FragmentOrganicPlan.Settings();

        public FragmentOrganicPlan.Settings PlanSettings => organicSettings;

        public override void ValidateSettings()
        {
            base.ValidateSettings();
            FragmentOrganicPlan.Validate(organicSettings);
        }

        public override double EstimateVertices()
        {
            ValidateSettings();
            double cells = organicSettings.radius * organicSettings.radius * 3d / (LayoutFragmentSize * LayoutFragmentSize);
            return cells * Math.Ceiling(LayoutThickness / LayoutFragmentSize) * 70d;
        }

        internal override FragmentGroundLayout CreateLayout()
        {
            FragmentOrganicPlan plan = FragmentOrganicPlan.Build(organicSettings, LayoutCatalog);
            FragmentGroundLayout layout = FragmentOrganicLayout.Build(plan, LayoutFragmentSize, LayoutThickness,
                LayoutCatalog == null ? 0f : LayoutCatalog.SurfaceElevation);
            return layout;
        }
    }
}
