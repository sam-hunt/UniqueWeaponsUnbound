using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using UniqueWeaponsUnbound.HaulPlanning;
using UnityEngine;
using Verse;

namespace UniqueWeaponsUnbound
{
    // Dialog layout (traits tab) (950x750):
    //
    // +------------------------------------------------------------------+
    // |  Customize [Weapon Name]                                         |
    // +---------------------+--------------------------------------------+
    // |                     |   [[ Traits ]] [ Texture ] [ ■ Color ]     |
    // |  [Graphic preview]  |  ┌───────────────────────────────────────┐ |
    // |                     |  | 🔎︎ [Search traits................][x] │ |
    // |  [Weapon Name]      |  +---------------------------------------+ |
    // |   x autoregen name  |  │ Lightweight                  ×4 steel │ │
    // |                     │  │ Gold Inlay    [conflicts]    ×50 gold │ │
    // |  Traits:            |  │ Charge Capacitor             ×3 comp  │ │
    // |   Lightweight       |  │ Pulse Charger                ×3 comp  │ │
    // |   Gold Inlay  [g]x8 │  | ...                                   │ |
    // |                     |  +---------------------------------------+ |
    // | Cost: [gold]x8      |  │ [x] Show negative traits              │ |
    // | Refund: [steel]×4   |  └───────────────────────────────────────┘ |
    // +---------------------+--------------------------------------------+
    // |  [Cancel]                  [Reset]                  [Confirm]    |
    // +------------------------------------------------------------------+
    //
    // Left pane (35%): Preview.cs — weapon icon, name, status, color swatch, trait list with [x]
    // Right pane (65%): Controls.cs — name field, texture nav, tab bar, tab content
    //   Traits tab: Traits.cs — scrollable checkbox list with per-trait costs and rejection reasons
    //   Texture tab: Texture.cs — clickable texture variant grid
    //   Color tab: Color.cs — clickable color swatch grid
    // Footer: Footer.cs — Cancel/Reset/Confirm buttons (ideology styling station layout)

    public partial class Dialog_WeaponCustomization : Window
    {
        // Reflection: delegate to WeaponModificationUtility which owns the FieldInfo statics
        private static FieldInfo CompNameField => WeaponModificationUtility.CompNameField;
        private static FieldInfo CompColorField => WeaponModificationUtility.CompColorField;

        // Immutable state — set in constructor, never modified
        private readonly Pawn pawn;
        private readonly Thing weapon;
        private readonly Building_WorkTable workbench;
        // Dev-only god mode, fixed at construction (never re-read from
        // DebugSettings). Changes: no pawn or workbench (both null), nothing
        // costs anything, the progression filter is off, def conversion is
        // always allowed, the by-quality trait limit falls back to vanilla's
        // flat three, and Confirm applies the edit instantly.
        private readonly bool godMode;
        private readonly ThingDef uniqueDef;
        private readonly ThingDef baseDef; // null if unique weapon has no detected base
        private readonly List<WeaponTraitDef> originalTraits;
        private readonly List<WeaponTraitDef> compatibleTraits;
        // The weapon's trait count limit (TraitLimitRules), read once at
        // construction like the rest of this block.
        private readonly int maxTraits;
        private readonly string originalName;
        private readonly int originalTextureIndex;
        private readonly ColorDef originalColor;
        private readonly int textureVariantCount;
        // Texture variant display list: full-array subGraphics indexes, first
        // index per texture name (see TextureVariantDeduper). Shorter than
        // textureVariantCount only when the mod owning the textures is loaded
        // more than once; on a healthy install it is exactly [0..count).
        // Selection stays in the FULL index domain throughout — vanilla applies
        // it via Thing.overrideGraphicIndex against the full subGraphics[].
        private readonly List<int> uniqueVariantIndexes;
        // Full-array index -> first full-array index sharing its texture name
        // (itself when unique). Used to highlight the right grid cell when the
        // desired index points at a duplicate copy.
        private readonly int[] canonicalVariantIndexes;
        private readonly List<ColorDef> availableWeaponColors;
        private readonly List<ColorDef> availableIdeoColors; // Ideology DLC: Ideo + Misc colors
        private readonly List<ColorDef> availableStructureColors;
        private readonly ColorDef initialDesiredColor;
        private readonly bool isRelic; // Ideology DLC: weapon is an ideoligion relic
        private readonly Ideo relicIdeo; // Ideology DLC: the ideoligion this relic belongs to

        // Snapshot of player-discoverable trait sources at construction time.
        // Only populated when the progression-mode setting is enabled; null
        // otherwise. See TraitProgressionPool for the scan rules.
        private readonly TraitProgressionPool progressionPool;

        // Desired state — mutated by user interaction
        private readonly List<WeaponTraitDef> desiredTraits;
        private string desiredName;
        private int desiredTextureIndex;
        private ColorDef desiredColor;

        // The last color the selection held that a regular palette offers
        // (the weapon's own color at open, or a palette swatch the player
        // clicked). It is what the selection returns to when a trait-only
        // color loses its trait. Null until one is known: a weapon whose own
        // color was trait-only then gets a random weapon color rolled and
        // kept here, and a unique weapon that had no color returns to none.
        private ColorDef lastPaletteColor;

        // Scratch list for the color tab's trait section, refilled each draw.
        private readonly List<ColorDef> stagedTraitColors = new List<ColorDef>();

        // UI state
        private Vector2 traitListScroll;
        private Vector2 desiredTraitsScroll;
        private Vector2 colorTabScroll;
        private Vector2 textureTabScroll;
        private readonly QuickSearchWidget traitSearchWidget = new QuickSearchWidget();
        private int activeTab; // 0 = Traits, 1 = Texture, 2 = Color
        private bool nameLocked;
        private bool hideNegativeTraits;
        private string lastAutoName;

        // Latch flipped by the DoWindowContents catch handler. Close() schedules
        // teardown but the window can still receive one more draw call before
        // it's removed from the stack — this guard short-circuits that frame so
        // a recurring render-loop exception can't spam the log or fire the
        // player-visible Messages.Message twice.
        private bool renderErrored;

        // Affordability state — recomputed each frame in DoWindowContents
        private HashSet<ThingDef> insufficientResources;
        private Dictionary<ThingDef, int> committedResources;
        private List<ThingDefCountClass> currentNetCost;
        private List<ThingDefCountClass> currentSurplus;
        private List<ThingDefCountClass> currentTotalRefund;
        private Dictionary<ThingDef, int> surplusBalance;

        // Available resource counts are stable for the dialog's lifetime:
        // forcePause halts pawn AI and absorbInputAroundWindow blocks
        // forbid/allowed-area edits, so stacks, reachability, and reservations
        // can't change. Populated lazily on first access per def.
        private readonly Dictionary<ThingDef, int> availableResources =
            new Dictionary<ThingDef, int>();

        // Pipeline cost cache — scoped to this dialog instance.
        // Key: (trait, isRemoval). Populated lazily, freed on dialog close.
        private readonly Dictionary<(WeaponTraitDef, bool), List<ThingDefCountClass>> pipelineCache =
            new Dictionary<(WeaponTraitDef, bool), List<ThingDefCountClass>>();

        // Layout constants
        private static readonly Vector2 ButtonSize = new Vector2(120f, 40f);
        private const float LeftPanePct = 0.35f;
        private const float TitleHeight = 40f;
        private const float GapBelowTitle = 10f;
        private const float FooterHeight = 50f;
        private const float PaneGap = 4f;
        private const float TraitRowHeight = 34f;
        private const float TraitRowGap = 2f;
        private const float SectionHeaderHeight = 30f;
        private const float RemoveButtonSize = 20f;
        private const float CostIconSize = 24f;
        private const float ControlRowHeight = 30f;
        private const float ControlRowGap = 4f;
        private const float NameFieldHeight = 35f;
        private const float ArrowButtonWidth = 28f;
        private const float RandomButtonWidth = 85f;
        private const float TabBarHeight = 32f;

        // Vanilla Widgets.InfoCardButton edge length (hardcoded 24f in Widgets;
        // no public constant to reference).
        private const float InfoCardButtonSize = 24f;
        private const float ColorSwatchSize = 36f;
        private const float ColorSwatchGap = 8f;
        private const float TextureCellSize = 152f;
        private const float TextureCellGap = 12f;
        private const float ColorIndicatorSize = 16f;
        private const float ControlLabelWidth = 60f;

        public override Vector2 InitialSize => new Vector2(950f, 750f);

        public Dialog_WeaponCustomization(
            Pawn pawn, Thing weapon, Building_WorkTable workbench)
            : this(pawn, weapon, workbench, false)
        {
        }

        // God-mode flavour: no pawn, no workbench, everything free.
        public Dialog_WeaponCustomization(Thing weapon)
            : this(null, weapon, null, true)
        {
        }

        private Dialog_WeaponCustomization(
            Pawn pawn, Thing weapon, Building_WorkTable workbench, bool godMode)
        {
            this.godMode = godMode;
            this.pawn = pawn;
            this.weapon = weapon;
            this.workbench = workbench;

            forcePause = true;
            closeOnAccept = false;
            closeOnCancel = false;
            doCloseX = true;
            absorbInputAroundWindow = true;
            onlyOneOfTypeAllowed = true;

            // Determine unique/base defs
            if (WeaponRegistry.IsUniqueWeapon(weapon.def))
            {
                uniqueDef = weapon.def;
                baseDef = WeaponRegistry.GetBaseVariant(weapon.def);
            }
            else
            {
                baseDef = weapon.def;
                uniqueDef = WeaponRegistry.GetUniqueVariant(weapon.def);
            }

            // Snapshot original traits
            CompUniqueWeapon uniqueComp = weapon.TryGetComp<CompUniqueWeapon>();
            if (uniqueComp?.TraitsListForReading != null)
                originalTraits = new List<WeaponTraitDef>(uniqueComp.TraitsListForReading);
            else
                originalTraits = new List<WeaponTraitDef>();
            // Note: non-unique weapons start with empty originalTraits — user can only add.

            desiredTraits = new List<WeaponTraitDef>(originalTraits);

            // Cache the full compatible trait list for this weapon type
            compatibleTraits = TraitValidationUtility.GetCompatibleTraits(uniqueDef);
            maxTraits = TraitLimitRules.MaxTraitsFor(weapon, godMode);

            // Progression mode: snapshot the player's currently-known trait pool so the
            // RHS list can hide traits the player can't yet see and disable traits only
            // available on hostile-held weapons. Snapshot is dialog-lifetime — see
            // availableResources comment for why it can't change while we're open.
            if (!godMode && UWU_Mod.Settings.restrictTraitsToDiscovered)
                progressionPool = TraitProgressionPool.Build();

            // Default to hiding negative traits unless the weapon already has one
            hideNegativeTraits = !originalTraits.Any(t => TraitCostUtility.IsNegativeTrait(t));

            // Snapshot original name via reflection
            if (uniqueComp != null && CompNameField != null)
                originalName = (string)CompNameField.GetValue(uniqueComp) ?? "";
            else
                originalName = "";
            desiredName = originalName;
            nameLocked = !string.IsNullOrEmpty(originalName);

            // Ideology DLC: if the weapon is a relic, use the precept's display name
            // as the desired name. This writes the relic name into CompUniqueWeapon.name
            // so it persists even if relic status is later revoked via ideology reform.
            // The name field is disabled for relics — editing happens via form/reform.
            if (ModsConfig.IdeologyActive && weapon.StyleSourcePrecept is Precept_Relic relicPrecept)
            {
                isRelic = true;
                relicIdeo = relicPrecept.ideo;
                desiredName = relicPrecept.LabelCap;
                nameLocked = true;
            }

            // Snapshot original color via reflection and build available colors list
            if (uniqueComp != null && CompColorField != null)
                originalColor = (ColorDef)CompColorField.GetValue(uniqueComp);
            else
                originalColor = null;

            availableWeaponColors = new List<ColorDef>();
            foreach (ColorDef colorDef in DefDatabase<ColorDef>.AllDefs)
            {
                try
                {
                    if (colorDef.colorType == ColorType.Weapon && colorDef.randomlyPickable)
                        availableWeaponColors.Add(colorDef);
                }
                catch (Exception ex)
                {
                    Log.Error("[Unique Weapons Unbound] Skipped weapon color "
                        + colorDef.SourceForLog() + " due to error: " + ex);
                }
            }
            availableWeaponColors.SortByColor(c => c.color);

            if (ModsConfig.IdeologyActive)
            {
                availableIdeoColors = new List<ColorDef>();
                foreach (ColorDef colorDef in DefDatabase<ColorDef>.AllDefs)
                {
                    try
                    {
                        if (colorDef.colorType == ColorType.Ideo || colorDef.colorType == ColorType.Misc)
                            availableIdeoColors.Add(colorDef);
                    }
                    catch (Exception ex)
                    {
                        Log.Error("[Unique Weapons Unbound] Skipped ideo color "
                            + colorDef.SourceForLog() + " due to error: " + ex);
                    }
                }
                availableIdeoColors.SortByColor(c => c.color);
            }

            // Structure colors: exclude colors already in weapon/ideo sections
            // and colors that match any compatible trait's forced color.
            HashSet<Color> excludedColors = new HashSet<Color>();
            foreach (ColorDef cd in availableWeaponColors)
                excludedColors.Add(cd.color);
            if (availableIdeoColors != null)
            {
                foreach (ColorDef cd in availableIdeoColors)
                    excludedColors.Add(cd.color);
            }
            foreach (WeaponTraitDef trait in compatibleTraits)
            {
                if (trait.forcedColor != null)
                    excludedColors.Add(trait.forcedColor.color);
            }

            availableStructureColors = new List<ColorDef>();
            foreach (ColorDef colorDef in DefDatabase<ColorDef>.AllDefs)
            {
                try
                {
                    if (colorDef.colorType == ColorType.Structure
                        && !excludedColors.Contains(colorDef.color))
                        availableStructureColors.Add(colorDef);
                }
                catch (Exception ex)
                {
                    Log.Error("[Unique Weapons Unbound] Skipped structure color "
                        + colorDef.SourceForLog() + " due to error: " + ex);
                }
            }
            availableStructureColors.SortByColor(c => c.color);

            // A weapon that is not unique yet has no color to keep, so the
            // one it would get as a unique is rolled here, once, and the
            // preview holds still while traits are staged. A unique weapon
            // keeps exactly what it has, including no color at all: vanilla
            // never generates that, but a job interrupted between a removal
            // that cleared a trait's color and its finalize leaves it. Rolling
            // for that weapon too would have the untouched dialog preview,
            // and offer to confirm, a recolor nobody asked for.
            desiredColor = originalColor;
            if (uniqueComp == null && availableWeaponColors.Count > 0)
                desiredColor = availableWeaponColors.RandomElement();
            initialDesiredColor = desiredColor;
            lastPaletteColor = IsOfferedByPalette(desiredColor) ? desiredColor : null;

            // Snapshot original texture index. The modulo fallback must use the
            // FULL variant count — it mirrors how vanilla picked the variant
            // rendered on the map, which knows nothing of the dedupe below.
            textureVariantCount = GetTextureVariantCount();
            originalTextureIndex = weapon.overrideGraphicIndex
                ?? (weapon.thingIDNumber % Mathf.Max(1, textureVariantCount));
            desiredTextureIndex = originalTextureIndex;

            // Dedupe the variant DISPLAY list (double-loaded texture mods show
            // every variant N times; see TextureVariantDeduper). Duplicates are
            // pixel-identical, so map rendering is left alone.
            TextureVariantDeduper.Compute(CollectVariantTextureKeys(),
                out uniqueVariantIndexes, out canonicalVariantIndexes);
            if (uniqueVariantIndexes.Count < textureVariantCount
                && warnedVariantDupeDefs.Add(uniqueDef.defName))
            {
                Log.Warning("[Unique Weapons Unbound] " + uniqueDef.defName + ": "
                    + textureVariantCount + " texture variants but only "
                    + uniqueVariantIndexes.Count + " unique - the mod that owns these"
                    + " textures appears to be loaded more than once (local copy +"
                    + " Workshop subscription?).");
            }
        }

        // Defs already warned about duplicated texture variants — the log line
        // is a load-order diagnostic, once per def per game session is plenty.
        // Keyed by defName (not the def) so entries can't pin stale def
        // instances across an in-process play-data reload.
        private static readonly HashSet<string> warnedVariantDupeDefs = new HashSet<string>();

        // --- Computed properties ---

        // God mode always allows def conversion, whatever the setting says.
        private bool AllowDefConversion => godMode || UWU_Mod.Settings.allowDefConversion;

        private ThingDef ResultingDef
        {
            get
            {
                if (desiredTraits.Count > 0)
                    return uniqueDef;
                // No desired traits — revert to base if one exists
                if (baseDef != null && AllowDefConversion)
                    return baseDef;
                // Unique weapon with no detected base — keep unique def with zero traits.
                // This handles edge cases where a unique weapon has no base weapon mapping.
                return uniqueDef;
            }
        }

        // True when weapon will revert to its non-unique base def (no traits,
        // base exists). Name/texture/color controls are disabled in this state.
        private bool IsRevertedToBase => desiredTraits.Count == 0 && baseDef != null && AllowDefConversion;

        // The effective display color: forced color from traits takes priority,
        // otherwise the player's manual choice.
        private ColorDef EffectiveColor => GetForcedColor() ?? desiredColor;

        // Returns the color the desired traits force on the weapon, or null
        // if none does or the enforceTraitColors setting is off. With the
        // setting off nothing is ever forced, so every reader of this and of
        // EffectiveColor (preview, tab swatch, name grammar, HasChanges, the
        // spec's finalColor) falls through to desiredColor. See
        // TraitColorRules for the two modes.
        private ColorDef GetForcedColor()
        {
            return TraitColorRules.ForcedColor(
                desiredTraits, UWU_Mod.Settings.enforceTraitColors);
        }

        // Whether one of the color tab's regular palettes currently offers
        // the color, as opposed to it being reachable only through a trait.
        private bool IsOfferedByPalette(ColorDef color)
        {
            if (color == null)
                return false;
            if (availableWeaponColors.Contains(color))
                return true;
            if (UWU_Mod.Settings.enableIdeologyColors
                && availableIdeoColors != null && availableIdeoColors.Contains(color))
                return true;
            return UWU_Mod.Settings.enableStructureColors
                && availableStructureColors.Contains(color);
        }

        private bool HasChanges
        {
            get
            {
                if (desiredTraits.Count != originalTraits.Count)
                    return true;
                for (int i = 0; i < desiredTraits.Count; i++)
                {
                    if (desiredTraits[i] != originalTraits[i])
                        return true;
                }
                // Name, texture and color live on the unique comp, so they
                // count only when the result is unique, the same gate
                // BuildCustomizationSpec puts on its cosmetics. A weapon left
                // in base state still carries the color rolled at open, and
                // the name and texture of any trait staged and un-staged
                // again; none of it reaches the weapon, so none of it is a
                // change. Counting it enabled Confirm on an untouched base
                // weapon, which started a job with nothing to do.
                if (ResultingDef != uniqueDef)
                    return false;
                if (desiredName != originalName)
                    return true;
                if (desiredTextureIndex != originalTextureIndex)
                    return true;
                if (EffectiveColor != originalColor)
                    return true;
                return false;
            }
        }

        private IEnumerable<WeaponTraitDef> TraitsToAdd =>
            desiredTraits.Where(t => !originalTraits.Contains(t));

        private IEnumerable<WeaponTraitDef> TraitsToRemove =>
            originalTraits.Where(t => !desiredTraits.Contains(t));

        // --- Actions ---

        private void ResetToOriginal()
        {
            desiredTraits.Clear();
            desiredTraits.AddRange(originalTraits);
            desiredName = originalName;
            nameLocked = !string.IsNullOrEmpty(originalName);
            lastAutoName = null;
            desiredTextureIndex = originalTextureIndex;
            desiredColor = initialDesiredColor;
            lastPaletteColor = IsOfferedByPalette(desiredColor) ? desiredColor : null;
            traitListScroll = Vector2.zero;
            desiredTraitsScroll = Vector2.zero;
        }

        // Called after desiredTraits changes, naming the trait that was
        // staged or un-staged.
        private void OnTraitsChanged(WeaponTraitDef added = null, WeaponTraitDef removed = null)
        {
            // With trait colors not enforced, staging a color trait still
            // selects its color — the color is part of the trait's identity,
            // most of all for the cosmetic ones (gold and jade inlay) — but
            // as an ordinary selection the player can then change. Enforced,
            // GetForcedColor overrides desiredColor instead and it is left
            // alone, so it is still the player's pick if the trait goes.
            if (added?.forcedColor != null && !UWU_Mod.Settings.enforceTraitColors)
                desiredColor = added.forcedColor;

            // A trait-only color leaves with its trait, in both modes: when
            // the selection was the un-staged trait's color (inherited from
            // the weapon, or selected above) and nothing else entitles the
            // weapon to it, return to the last palette color. With none
            // known, a weapon that came in with a color (a trait-only one)
            // has one rolled, and a weapon that came in with none goes back
            // to none, so staging a color trait and un-staging it again is
            // not a change. Checked at the removal itself, so a color the
            // weapon already had on some other ground is never touched.
            if (removed != null && TraitColorRules.RemovalStrandsSelection(
                    removed, desiredTraits, desiredColor, IsOfferedByPalette(desiredColor)))
            {
                if (lastPaletteColor == null && originalColor != null
                    && availableWeaponColors.Count > 0)
                    lastPaletteColor = availableWeaponColors.RandomElement();
                if (lastPaletteColor != null || originalColor == null)
                    desiredColor = lastPaletteColor;
            }

            if (!nameLocked && !isRelic && desiredTraits.Count > 0 && !IsRevertedToBase)
            {
                string regenerated = GenerateWeaponName();
                if (regenerated != null)
                {
                    desiredName = regenerated;
                    lastAutoName = desiredName;
                }
            }
        }

        // --- Helpers ---

        // Returns the available count for a material on the map, cached for the
        // dialog's lifetime. See availableResources for why the count is stable
        // while the dialog is open.
        private int GetAvailableCount(ThingDef thingDef)
        {
            if (availableResources.TryGetValue(thingDef, out int count))
                return count;
            count = IngredientReservation.CountAvailable(pawn.Map, thingDef, pawn);
            availableResources[thingDef] = count;
            return count;
        }

        // Returns the set of insufficient materials if this trait's cost were
        // added on top of the currently committed resources. Accounts for
        // unused refund surplus that can offset the hypothetical trait's cost.
        // Returns null if fully affordable.
        private HashSet<ThingDef> GetHypotheticalInsufficient(List<ThingDefCountClass> traitCosts)
        {
            if (traitCosts == null || traitCosts.Count == 0)
                return null;

            HashSet<ThingDef> result = null;
            foreach (ThingDefCountClass cost in traitCosts)
            {
                committedResources.TryGetValue(cost.thingDef, out int committed);
                int needed = committed + cost.count;

                // Subtract unused refund surplus — these resources will be
                // available via the virtual ledger even though they aren't on the map
                if (surplusBalance.TryGetValue(cost.thingDef, out int surplus))
                    needed = Mathf.Max(0, needed - surplus);

                if (GetAvailableCount(cost.thingDef) < needed)
                {
                    if (result == null)
                        result = new HashSet<ThingDef>();
                    result.Add(cost.thingDef);
                }
            }
            return result;
        }

        // Returns a cached copy of the raw pipeline cost for the given trait
        // and direction. The weapon, stuff, and quality are implicit (one
        // dialog = one weapon). Callers may mutate the returned list without
        // affecting the cache.
        private List<ThingDefCountClass> CachedPipelineCost(WeaponTraitDef trait, bool isRemoval)
        {
            // God mode choke point: every cost and refund in the dialog
            // derives from this method, so an empty list here zeroes them all
            // and keeps GetAvailableCount (which needs a pawn) unreachable.
            if (godMode)
                return new List<ThingDefCountClass>();

            var key = (trait, isRemoval);
            if (pipelineCache.TryGetValue(key, out List<ThingDefCountClass> cached))
                return CloneCosts(cached);

            List<ThingDefCountClass> costs = TraitCostUtility.RunPipeline(weapon, trait, isRemoval);
            pipelineCache[key] = CloneCosts(costs);
            return costs;
        }

        private static List<ThingDefCountClass> CloneCosts(List<ThingDefCountClass> costs)
        {
            var clone = new List<ThingDefCountClass>(costs.Count);
            foreach (ThingDefCountClass entry in costs)
                clone.Add(new ThingDefCountClass(entry.thingDef, entry.count));
            return clone;
        }

        // Dialog-local equivalent of TraitCostUtility.GetAdditionCost, using
        // the dialog's pipeline cache.
        private List<ThingDefCountClass> GetAdditionCost(WeaponTraitDef trait)
        {
            List<ThingDefCountClass> costs = CachedPipelineCost(trait, isRemoval: false);
            TraitCostUtility.ApplyCostMultiplier(costs);
            if (TraitCostUtility.IsNegativeTrait(trait))
            {
                foreach (ThingDefCountClass c in costs)
                    c.count = Mathf.CeilToInt(c.count * TraitCostUtility.RefundRate);
                costs.RemoveAll(c => c.count <= 0);
            }
            return costs;
        }

        // Dialog-local equivalent of TraitCostUtility.GetRemovalCost, using the
        // dialog's pipeline cache.
        private List<ThingDefCountClass> GetRemovalCost(WeaponTraitDef trait)
        {
            List<ThingDefCountClass> costs = CachedPipelineCost(trait, isRemoval: true);
            TraitCostUtility.ApplyCostMultiplier(costs);
            foreach (ThingDefCountClass c in costs)
                c.count = TraitCostUtility.IsNegativeTrait(trait)
                    ? Mathf.CeilToInt(c.count * TraitCostUtility.RefundRate)
                    : Mathf.FloorToInt(c.count * TraitCostUtility.RefundRate);
            costs.RemoveAll(c => c.count <= 0);
            return costs;
        }

        // Dialog-local equivalent of TraitCostUtility.GetTotalCost, using the
        // dialog's pipeline cache.
        private List<ThingDefCountClass> GetTotalCost()
        {
            var totals = new Dictionary<ThingDef, int>();

            foreach (WeaponTraitDef trait in TraitsToAdd)
            {
                foreach (ThingDefCountClass cost in GetAdditionCost(trait))
                {
                    if (totals.ContainsKey(cost.thingDef))
                        totals[cost.thingDef] += cost.count;
                    else
                        totals[cost.thingDef] = cost.count;
                }
            }

            foreach (WeaponTraitDef trait in TraitsToRemove)
            {
                if (!TraitCostUtility.IsNegativeTrait(trait))
                    continue;
                foreach (ThingDefCountClass cost in GetRemovalCost(trait))
                {
                    if (totals.ContainsKey(cost.thingDef))
                        totals[cost.thingDef] += cost.count;
                    else
                        totals[cost.thingDef] = cost.count;
                }
            }

            return totals.Select(kv => new ThingDefCountClass(kv.Key, kv.Value)).ToList();
        }

        // Dialog-local equivalent of TraitCostUtility.GetTotalRefund, using the
        // dialog's pipeline cache. Aggregates raw pipeline costs across
        // positive traits first, then applies CostMultiplier and RefundRate
        // once per material to avoid cumulative rounding loss.
        private List<ThingDefCountClass> GetTotalRefund()
        {
            var totals = new Dictionary<ThingDef, int>();
            foreach (WeaponTraitDef trait in TraitsToRemove)
            {
                if (TraitCostUtility.IsNegativeTrait(trait))
                    continue;
                foreach (ThingDefCountClass cost in CachedPipelineCost(trait, isRemoval: true))
                {
                    if (totals.ContainsKey(cost.thingDef))
                        totals[cost.thingDef] += cost.count;
                    else
                        totals[cost.thingDef] = cost.count;
                }
            }

            var raw = totals.Select(kv => new ThingDefCountClass(kv.Key, kv.Value)).ToList();
            TraitCostUtility.ApplyCostMultiplier(raw);
            foreach (ThingDefCountClass entry in raw)
                entry.count = Mathf.FloorToInt(entry.count * TraitCostUtility.RefundRate);
            raw.RemoveAll(c => c.count <= 0);
            return raw;
        }

        // Resolves the unique weapon def's graphic to its Graphic_Random,
        // unwrapping Graphic_RandomRotated if needed. Returns null if the
        // graphic is not a random-variant type.
        private Graphic_Random ResolveRandomGraphic()
        {
            Graphic graphic = uniqueDef?.graphicData?.Graphic;
            if (graphic is Graphic_RandomRotated rotated)
                graphic = rotated.SubGraphic;
            return graphic as Graphic_Random;
        }

        // Number of texture variants; 1 if the graphic has no variants.
        private int GetTextureVariantCount()
        {
            Graphic_Random random = ResolveRandomGraphic();
            return random != null ? random.SubGraphicsCount : 1;
        }

        // Dedupe key per full-array variant index: the variant's main texture
        // name, or null when unresolvable (BadGraphic fallbacks, non-random
        // graphics) — a null key is treated as always-unique downstream.
        private string[] CollectVariantTextureKeys()
        {
            string[] keys = new string[textureVariantCount];
            Graphic_Random random = ResolveRandomGraphic();
            if (random == null)
                return keys;

            for (int i = 0; i < keys.Length; i++)
            {
                Graphic sub = random.SubGraphicAtIndex(i);
                if (sub == null)
                    continue;
                // Unity-overloaded == (not ?.) so a destroyed Material bails out
                // instead of throwing on .mainTexture (UNT0008, see CLAUDE.md).
                Material mat = sub.MatSingle;
                if (mat == null)
                    continue;
                Texture tex = mat.mainTexture;
                if (tex != null)
                    keys[i] = tex.name;
            }
            return keys;
        }

        // True when the grid cell holding this (canonical) full-array index
        // represents the current desired variant. Compares through the
        // canonical map rather than raw index equality, so a desired index
        // pointing at a duplicate copy (thingIDNumber-derived, or saved via
        // overrideGraphicIndex before a second mod copy shifted the array)
        // still highlights the cell showing that texture.
        private bool IsSelectedVariantCell(int variantIndex)
        {
            int canonical = desiredTextureIndex >= 0
                    && desiredTextureIndex < canonicalVariantIndexes.Length
                ? canonicalVariantIndexes[desiredTextureIndex]
                : desiredTextureIndex;
            return canonical == variantIndex;
        }

        // Computes net cost and net surplus by subtracting refunds from costs
        // per-material. Net cost contains materials where addition costs exceed
        // refunds. Net surplus contains materials where refunds exceed addition
        // costs (or appear only in refunds). These are what the player actually
        // receives back.
        private static void ComputeNetCostAndSurplus(
            List<ThingDefCountClass> costs, List<ThingDefCountClass> refunds,
            out List<ThingDefCountClass> netCost, out List<ThingDefCountClass> netSurplus)
        {
            if (refunds == null || refunds.Count == 0)
            {
                netCost = costs;
                netSurplus = new List<ThingDefCountClass>();
                return;
            }

            var net = new Dictionary<ThingDef, int>();
            foreach (ThingDefCountClass cost in costs)
                net[cost.thingDef] = cost.count;
            foreach (ThingDefCountClass refund in refunds)
            {
                if (net.ContainsKey(refund.thingDef))
                    net[refund.thingDef] -= refund.count;
                else
                    net[refund.thingDef] = -refund.count;
            }

            netCost = new List<ThingDefCountClass>();
            netSurplus = new List<ThingDefCountClass>();
            foreach (KeyValuePair<ThingDef, int> kv in net)
            {
                if (kv.Value > 0)
                    netCost.Add(new ThingDefCountClass(kv.Key, kv.Value));
                else if (kv.Value < 0)
                    netSurplus.Add(new ThingDefCountClass(kv.Key, -kv.Value));
            }
        }

        // --- Main drawing ---

        public override void DoWindowContents(Rect inRect)
        {
            if (renderErrored)
                return;
            try
            {
                DoWindowContentsInner(inRect);
            }
            catch (Exception ex)
            {
                renderErrored = true;
                // The throw may have left per-draw GUI state mid-change (the
                // scroll views restore themselves via try/finally); reset the
                // rest so the next window drawn this frame starts clean.
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
                GUI.color = Color.white;
                // Per-frame surfaces (cost pipelines, modded trait workers,
                // the JobDriver cast in the Confirm path) can throw inside
                // vanilla's window pump. Without this guard the dialog would
                // be torn down by vanilla with only a stack trace in the log:
                // the JobDriver's tickAction then sees window-closed +
                // null-spec and bails silently. Surface a player-visible
                // message and close cleanly so the bail is attributable.
                string label;
                try { label = weapon?.LabelShort ?? "(unknown weapon)"; }
                catch { label = weapon?.def?.defName ?? "(unknown weapon)"; }
                Log.Error("[Unique Weapons Unbound] Customization dialog errored for "
                    + label + ": " + ex);
                Messages.Message(
                    "UWU_DialogErrored".Translate(label).CapitalizeFirst(),
                    weapon, MessageTypeDefOf.NegativeEvent, historical: false);
                Close();
            }
        }

        private void DoWindowContentsInner(Rect inRect)
        {
            // Compute affordability state for cost coloring across all draw calls
            List<ThingDefCountClass> frameCost = GetTotalCost();

            currentTotalRefund = UWU_Mod.Settings.traitRefundRate > 0f
                    && UWU_Mod.Settings.traitCostMultiplier > 0f
                ? GetTotalRefund()
                : null;
            ComputeNetCostAndSurplus(frameCost, currentTotalRefund,
                out currentNetCost, out currentSurplus);

            surplusBalance = new Dictionary<ThingDef, int>();
            if (currentSurplus != null)
            {
                foreach (ThingDefCountClass surplus in currentSurplus)
                    surplusBalance[surplus.thingDef] = surplus.count;
            }

            committedResources = new Dictionary<ThingDef, int>();
            insufficientResources = null;
            foreach (ThingDefCountClass cost in currentNetCost)
            {
                committedResources[cost.thingDef] = cost.count;
                int available = GetAvailableCount(cost.thingDef);
                if (available < cost.count)
                {
                    if (insufficientResources == null)
                        insufficientResources = new HashSet<ThingDef>();
                    insufficientResources.Add(cost.thingDef);
                }
            }

            // Title
            Text.Font = GameFont.Medium;
            Rect titleRect = new Rect(inRect.x, inRect.y, inRect.width, TitleHeight);
            string titleLabel = "UWU_CustomizeWeapon".Translate(weapon.LabelShort);
            Widgets.Label(titleRect, titleLabel);

            // "i" button for the ORIGINAL weapon, right after the title text —
            // the preview pane's button (DrawWeaponPreview) covers the
            // prospective weapon, so together the player can compare before and
            // after stats without closing the dialog to reach the vanilla card.
            // Measured while Medium is still active so the width matches the
            // label just drawn; centered on the text's cap height. Clamped to
            // the window edge — names run to 60 chars plus biocode/quality
            // decorations, which can outgrow the title row.
            Vector2 titleSize = Text.CalcSize(titleLabel);
            Widgets.InfoCardButton(
                Mathf.Min(titleRect.x + titleSize.x + 8f,
                    titleRect.xMax - InfoCardButtonSize),
                titleRect.y + (titleSize.y - InfoCardButtonSize) / 2f,
                weapon);
            Text.Font = GameFont.Small;

            // Content area between title and footer
            float contentTop = inRect.y + TitleHeight + GapBelowTitle;
            float contentHeight = inRect.height - TitleHeight - GapBelowTitle - FooterHeight;
            Rect contentRect = new Rect(inRect.x, contentTop, inRect.width, contentHeight);

            // Left pane: weapon preview
            Rect leftPane = new Rect(
                contentRect.x,
                contentRect.y,
                contentRect.width * LeftPanePct,
                contentRect.height);
            DrawWeaponPreview(leftPane);

            // Right pane: controls
            Rect rightPane = new Rect(
                leftPane.xMax + PaneGap,
                contentRect.y,
                contentRect.width - leftPane.width - PaneGap,
                contentRect.height);
            DrawControlsPanel(rightPane);

            // Footer
            DrawFooter(inRect);
        }
    }
}
