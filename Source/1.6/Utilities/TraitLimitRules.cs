using RimWorld;
using Verse;

namespace UniqueWeaponsUnbound
{
    // How many traits customization lets a weapon hold. Vanilla is the zero
    // value on purpose: an unparsable stored value falls back to default(T)
    // (see ScribeExtractor.ValueFromNode), which must be the safe rule.
    public enum TraitLimitMode
    {
        // Vanilla's three, the most a generated unique weapon ever rolls.
        Vanilla,
        // Scaled by the weapon's quality, see TraitLimitRules.QualityLimits.
        ByQuality,
        // No limit; only trait conflicts stop an addition.
        Unlimited,
    }

    // The trait count limit, in one place: the dialog's add-a-trait check,
    // the entry gate in CustomizationRules and the settings text all read it
    // from here.
    public static class TraitLimitRules
    {
        // CompUniqueWeapon.NumTraitsRange is IntRange(1, 3) (decompile-verified
        // on 1.6 and 1.7). Vanilla enforces it only while generating, never in
        // CanAddTrait, so the check is ours to make.
        public const int VanillaMaxTraits = 3;

        // The "no limit" count, so callers compare against one number in
        // every mode.
        public const int NoLimit = int.MaxValue;

        // The by-quality limits, indexed by QualityCategory (awful first).
        // Masterwork and legendary both sit at vanilla's three, and those are
        // the only two qualities a generated unique weapon can have
        // (QualityUtility.GenerateQualitySuper is a gaussian clamped to
        // masterwork..legendary; decompile-verified on 1.6 and 1.7), so no
        // vanilla-generated unique ever starts above its limit.
        private static readonly int[] QualityLimits = { 0, 0, 0, 1, 2, 3, 3 };

        // The by-quality limit for one quality. Indexes past the table (a
        // quality tier added by another mod) take the top tier's limit.
        public static int QualityLimit(QualityCategory quality)
        {
            int index = (int)quality;
            if (index >= QualityLimits.Length)
                index = QualityLimits.Length - 1;
            return QualityLimits[index];
        }

        // The lowest quality the by-quality mode lets hold a trait at all.
        public static QualityCategory LowestQualityWithTraits
        {
            get
            {
                for (int i = 0; i < QualityLimits.Length; i++)
                {
                    if (QualityLimits[i] > 0)
                        return (QualityCategory)i;
                }
                return QualityCategory.Legendary;
            }
        }

        // The limit under a given mode. A null quality means the weapon has
        // none to scale by (no CompQuality), which takes vanilla's limit, the
        // same way the minimum-quality prerequisite lets such a weapon
        // through.
        public static int MaxTraits(TraitLimitMode mode, QualityCategory? quality)
        {
            switch (mode)
            {
                case TraitLimitMode.Unlimited:
                    return NoLimit;
                case TraitLimitMode.ByQuality:
                    return quality.HasValue ? QualityLimit(quality.Value) : VanillaMaxTraits;
                default:
                    return VanillaMaxTraits;
            }
        }

        // The limit for a weapon under the current settings. The dev god-mode
        // edit ignores the quality scaling: quality is a prerequisite there
        // like any other, and it skips those, while the flat limits are trait
        // rules it has always kept.
        public static int MaxTraitsFor(Thing weapon, bool godMode = false)
        {
            TraitLimitMode mode = UWU_Mod.Settings.traitLimitMode;
            if (mode != TraitLimitMode.ByQuality || godMode)
                return MaxTraits(mode, null);
            if (!weapon.TryGetQuality(out QualityCategory quality))
                return MaxTraits(mode, null);
            return MaxTraits(mode, quality);
        }
    }
}
