using RimWorld;
using UniqueWeaponsUnbound.HaulPlanning;
using Verse;

namespace UniqueWeaponsUnbound
{
    public class UWU_Settings : ModSettings
    {
        // Progression
        public bool restrictTraitsToDiscovered;

        // Trait Costs
        public bool useRecipeBaseCost = true;
        public float traitCostMultiplier = 1f;
        public float traitRefundRate = 0.5f;
        public float rarityCostCap = 2f;
        public float complexityFloorScale = 1f;

        // Prerequisites
        public QualityCategory minimumQuality = QualityCategory.Awful;
        public bool allowDefConversion = true;
        public bool requireCustomizationResearch = true;
        public bool requireRecipeResearch = true;
        public bool requireAppropriateWorkbench = true;
        public bool allowUncraftableCustomization = true;
        public bool allowUltratechCustomization = true;
        public bool allowArchotechCustomization;
        public SkillCheckSubject skillCheckSubject = SkillCheckSubject.None;
        public SkillCheckKind skillCheckKind = SkillCheckKind.RecipeOrTechTier;
        public int skillCheckMinimumLevel = 10;

        // Haul Planner
        public HaulPlannerKind haulPlannerKind = HaulPlannerKind.Sweep;

        // Miscellaneous
        public bool enableGroundCustomization = true;
        public bool enableIdeologyColors = true;
        public bool enableStructureColors = true;
        public bool enforceTraitColors = true;
        public bool enforceCanGenerateAlone;
        public TraitLimitMode traitLimitMode = TraitLimitMode.Vanilla;

        public void ResetToDefaults()
        {
            restrictTraitsToDiscovered = false;

            useRecipeBaseCost = true;
            traitCostMultiplier = 1f;
            traitRefundRate = 0.5f;
            rarityCostCap = 2f;
            complexityFloorScale = 1f;

            minimumQuality = QualityCategory.Awful;
            allowDefConversion = true;
            requireCustomizationResearch = true;
            requireRecipeResearch = true;
            requireAppropriateWorkbench = true;
            allowUncraftableCustomization = true;
            allowUltratechCustomization = true;
            allowArchotechCustomization = false;
            skillCheckSubject = SkillCheckSubject.None;
            skillCheckKind = SkillCheckKind.RecipeOrTechTier;
            skillCheckMinimumLevel = 10;

            haulPlannerKind = HaulPlannerKind.Sweep;

            enableGroundCustomization = true;
            enableIdeologyColors = true;
            enableStructureColors = true;
            enforceTraitColors = true;
            enforceCanGenerateAlone = false;
            traitLimitMode = TraitLimitMode.Vanilla;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref restrictTraitsToDiscovered, "restrictTraitsToDiscovered");

            Scribe_Values.Look(ref useRecipeBaseCost, "useRecipeBaseCost", true);
            Scribe_Values.Look(ref traitCostMultiplier, "traitCostMultiplier", 1f);
            Scribe_Values.Look(ref traitRefundRate, "traitRefundRate", 0.5f);
            Scribe_Values.Look(ref rarityCostCap, "rarityCostCap", 2f);
            Scribe_Values.Look(ref complexityFloorScale, "complexityFloorScale", 1f);

            Scribe_Values.Look(ref minimumQuality, "minimumQuality", QualityCategory.Awful);
            Scribe_Values.Look(ref allowDefConversion, "allowDefConversion", true);
            Scribe_Values.Look(ref requireCustomizationResearch, "requireCustomizationResearch", true);
            Scribe_Values.Look(ref requireRecipeResearch, "requireRecipeResearch", true);
            Scribe_Values.Look(ref requireAppropriateWorkbench, "requireAppropriateWorkbench", true);
            Scribe_Values.Look(ref allowUncraftableCustomization, "allowUncraftableCustomization", true);
            Scribe_Values.Look(ref allowUltratechCustomization, "allowUltratechCustomization", true);
            Scribe_Values.Look(ref allowArchotechCustomization, "allowArchotechCustomization");
            Scribe_Values.Look(ref skillCheckSubject, "skillCheckSubject", SkillCheckSubject.None);
            Scribe_Values.Look(ref skillCheckKind, "skillCheckKind", SkillCheckKind.RecipeOrTechTier);
            Scribe_Values.Look(ref skillCheckMinimumLevel, "skillCheckMinimumLevel", 10);

            Scribe_Values.Look(ref haulPlannerKind, "haulPlannerKind", HaulPlannerKind.Sweep);

            Scribe_Values.Look(ref enableGroundCustomization, "enableGroundCustomization", true);
            Scribe_Values.Look(ref enableIdeologyColors, "enableIdeologyColors", true);
            Scribe_Values.Look(ref enableStructureColors, "enableStructureColors", true);
            Scribe_Values.Look(ref enforceTraitColors, "enforceTraitColors", true);
            Scribe_Values.Look(ref enforceCanGenerateAlone, "enforceCanGenerateAlone");
            Scribe_Values.Look(ref traitLimitMode, "traitLimitMode", TraitLimitMode.Vanilla);

            // Migration: through v1.8.0 the limit was a checkbox,
            // enforceMaxTraitLimit, on by default, which traitLimitMode
            // replaced. Read-only and deliberately outside the settings
            // triple: the old node is never written again, so it is gone the
            // first time the settings window closes, and until then every
            // load maps it the same way. Only "false" was ever stored (Look
            // omits a value equal to its default), and a file holding it
            // predates traitLimitMode, so the two nodes never meet.
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                bool enforceMaxTraitLimit = true;
                Scribe_Values.Look(ref enforceMaxTraitLimit, "enforceMaxTraitLimit", true);
                if (!enforceMaxTraitLimit)
                    traitLimitMode = TraitLimitMode.Unlimited;
            }
        }
    }
}
