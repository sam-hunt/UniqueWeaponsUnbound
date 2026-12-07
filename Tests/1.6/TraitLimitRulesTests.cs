using System;
using System.IO;
using RimWorld;
using Verse;
using Xunit;

namespace UniqueWeaponsUnbound.Tests
{
    // Covers the trait count limit: the by-quality table, the per-weapon
    // limit under each mode, and the settings migration from the checkbox the
    // mode replaced. The dialog's add-a-trait check and the entry gate both
    // translate their rejection text, which needs a loaded language, so they
    // stay in-game; what they compare against is all here.
    //
    // In the TraitCost collection because the per-weapon tests install a
    // settings instance on the process-global UWU_Mod.Settings.
    [Collection("TraitCost")]
    public class TraitLimitRulesTests : IDisposable
    {
        private readonly UWU_Settings previousSettings;

        public TraitLimitRulesTests()
        {
            TraitCostTestHarness.Bootstrap();
            previousSettings = UWU_Mod.Settings;
        }

        public void Dispose()
        {
            UWU_Mod.Settings = previousSettings;
        }

        private static Thing WeaponOfQuality(QualityCategory quality)
        {
            return TraitCostTestHarness.MakeWeaponWithQuality(
                TraitCostTestHarness.MakeWeaponDef(
                    "TraitLimitWeapon_" + Guid.NewGuid().ToString("N"), TechLevel.Industrial),
                quality);
        }

        private static void UseMode(TraitLimitMode mode)
        {
            var settings = new UWU_Settings();
            settings.ResetToDefaults();
            settings.traitLimitMode = mode;
            UWU_Mod.Settings = settings;
        }

        [Fact]
        public void Default_IsVanillaLimit()
        {
            var settings = new UWU_Settings();
            Assert.Equal(TraitLimitMode.Vanilla, settings.traitLimitMode);

            settings.traitLimitMode = TraitLimitMode.Unlimited;
            settings.ResetToDefaults();
            Assert.Equal(TraitLimitMode.Vanilla, settings.traitLimitMode);

            // The zero value is what an unparsable stored value falls back to.
            Assert.Equal(TraitLimitMode.Vanilla, default(TraitLimitMode));
        }

        [Theory]
        [InlineData(QualityCategory.Awful, 0)]
        [InlineData(QualityCategory.Poor, 0)]
        [InlineData(QualityCategory.Normal, 0)]
        [InlineData(QualityCategory.Good, 1)]
        [InlineData(QualityCategory.Excellent, 2)]
        [InlineData(QualityCategory.Masterwork, 3)]
        [InlineData(QualityCategory.Legendary, 3)]
        public void QualityLimit_FollowsTheTable(QualityCategory quality, int expected)
        {
            Assert.Equal(expected, TraitLimitRules.QualityLimit(quality));
        }

        // The table never exceeds vanilla's limit, and the two qualities a
        // generated unique weapon can have both reach it, so no
        // vanilla-generated unique starts above its limit.
        [Fact]
        public void QualityLimit_NeverExceedsVanilla_AndGeneratedQualitiesReachIt()
        {
            foreach (QualityCategory quality in Enum.GetValues(typeof(QualityCategory)))
                Assert.InRange(TraitLimitRules.QualityLimit(quality), 0, TraitLimitRules.VanillaMaxTraits);

            Assert.Equal(TraitLimitRules.VanillaMaxTraits,
                TraitLimitRules.QualityLimit(QualityCategory.Masterwork));
            Assert.Equal(TraitLimitRules.VanillaMaxTraits,
                TraitLimitRules.QualityLimit(QualityCategory.Legendary));
        }

        [Fact]
        public void QualityLimit_NeverDropsAsQualityRises()
        {
            int previous = 0;
            foreach (QualityCategory quality in Enum.GetValues(typeof(QualityCategory)))
            {
                int limit = TraitLimitRules.QualityLimit(quality);
                Assert.True(limit >= previous, quality + " allows fewer traits than the quality below it");
                previous = limit;
            }
        }

        [Fact]
        public void QualityLimit_PastTheTable_TakesTheTopTier()
        {
            Assert.Equal(TraitLimitRules.QualityLimit(QualityCategory.Legendary),
                TraitLimitRules.QualityLimit((QualityCategory)9));
        }

        [Fact]
        public void LowestQualityWithTraits_IsGood()
        {
            Assert.Equal(QualityCategory.Good, TraitLimitRules.LowestQualityWithTraits);
        }

        [Theory]
        [InlineData(QualityCategory.Awful)]
        [InlineData(QualityCategory.Good)]
        [InlineData(QualityCategory.Legendary)]
        public void MaxTraits_FlatModes_IgnoreQuality(QualityCategory quality)
        {
            Assert.Equal(TraitLimitRules.VanillaMaxTraits,
                TraitLimitRules.MaxTraits(TraitLimitMode.Vanilla, quality));
            Assert.Equal(TraitLimitRules.NoLimit,
                TraitLimitRules.MaxTraits(TraitLimitMode.Unlimited, quality));
        }

        [Fact]
        public void MaxTraits_ByQuality_WithoutAQuality_IsVanilla()
        {
            Assert.Equal(TraitLimitRules.VanillaMaxTraits,
                TraitLimitRules.MaxTraits(TraitLimitMode.ByQuality, null));
        }

        [Theory]
        [InlineData(QualityCategory.Normal, 0)]
        [InlineData(QualityCategory.Good, 1)]
        [InlineData(QualityCategory.Excellent, 2)]
        [InlineData(QualityCategory.Legendary, 3)]
        public void MaxTraitsFor_ByQuality_ReadsTheWeapon(QualityCategory quality, int expected)
        {
            UseMode(TraitLimitMode.ByQuality);
            Assert.Equal(expected, TraitLimitRules.MaxTraitsFor(WeaponOfQuality(quality)));
        }

        [Fact]
        public void MaxTraitsFor_ByQuality_WeaponWithoutQuality_IsVanilla()
        {
            UseMode(TraitLimitMode.ByQuality);
            Thing weapon = TraitCostTestHarness.MakeWeapon(
                "TraitLimitNoQuality_" + Guid.NewGuid().ToString("N"), TechLevel.Industrial);
            Assert.Equal(TraitLimitRules.VanillaMaxTraits, TraitLimitRules.MaxTraitsFor(weapon));
        }

        // God mode skips prerequisites, and the quality scaling is one: a dev
        // edit of a normal weapon still gets vanilla's three.
        [Fact]
        public void MaxTraitsFor_GodMode_IgnoresQualityScaling_ButKeepsFlatModes()
        {
            Thing normal = WeaponOfQuality(QualityCategory.Normal);

            UseMode(TraitLimitMode.ByQuality);
            Assert.Equal(TraitLimitRules.VanillaMaxTraits,
                TraitLimitRules.MaxTraitsFor(normal, godMode: true));

            UseMode(TraitLimitMode.Vanilla);
            Assert.Equal(TraitLimitRules.VanillaMaxTraits,
                TraitLimitRules.MaxTraitsFor(normal, godMode: true));

            UseMode(TraitLimitMode.Unlimited);
            Assert.Equal(TraitLimitRules.NoLimit,
                TraitLimitRules.MaxTraitsFor(normal, godMode: true));
        }

        [Fact]
        public void MaxTraitsFor_FlatModes_IgnoreTheWeapon()
        {
            Thing normal = WeaponOfQuality(QualityCategory.Normal);

            UseMode(TraitLimitMode.Vanilla);
            Assert.Equal(TraitLimitRules.VanillaMaxTraits, TraitLimitRules.MaxTraitsFor(normal));

            UseMode(TraitLimitMode.Unlimited);
            Assert.Equal(TraitLimitRules.NoLimit, TraitLimitRules.MaxTraitsFor(normal));
        }

        // --- Settings migration (the enforceMaxTraitLimit checkbox) ---

        // Loads a settings file the way LoadedModManager.ReadModSettings does.
        private static UWU_Settings LoadSettings(string settingsBody)
        {
            string path = Path.Combine(Path.GetTempPath(),
                "UWU_TraitLimitSettings_" + Guid.NewGuid().ToString("N") + ".xml");
            File.WriteAllText(path,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<SettingsBlock>\n"
                + "<ModSettings Class=\"UniqueWeaponsUnbound.UWU_Settings\">\n"
                + settingsBody + "\n</ModSettings>\n</SettingsBlock>\n");
            try
            {
                UWU_Settings target = null;
                Scribe.loader.InitLoading(path);
                try
                {
                    Scribe_Deep.Look(ref target, "ModSettings");
                }
                finally
                {
                    Scribe.loader.FinalizeLoading();
                }
                return target;
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void Migration_UntouchedFile_StaysVanilla()
        {
            UWU_Settings settings = LoadSettings("<traitCostMultiplier>2</traitCostMultiplier>");
            Assert.Equal(TraitLimitMode.Vanilla, settings.traitLimitMode);
            Assert.Equal(2f, settings.traitCostMultiplier);
        }

        [Fact]
        public void Migration_DisabledCheckbox_BecomesUnlimited()
        {
            UWU_Settings settings = LoadSettings("<enforceMaxTraitLimit>False</enforceMaxTraitLimit>");
            Assert.Equal(TraitLimitMode.Unlimited, settings.traitLimitMode);
        }

        // Never written by a shipped build (Look omits the default), but a
        // hand-edited file may hold it.
        [Fact]
        public void Migration_EnabledCheckbox_StaysVanilla()
        {
            UWU_Settings settings = LoadSettings("<enforceMaxTraitLimit>True</enforceMaxTraitLimit>");
            Assert.Equal(TraitLimitMode.Vanilla, settings.traitLimitMode);
        }

        [Theory]
        [InlineData(TraitLimitMode.ByQuality)]
        [InlineData(TraitLimitMode.Unlimited)]
        public void StoredMode_LoadsByName(TraitLimitMode mode)
        {
            UWU_Settings settings = LoadSettings("<traitLimitMode>" + mode + "</traitLimitMode>");
            Assert.Equal(mode, settings.traitLimitMode);
        }
    }
}
