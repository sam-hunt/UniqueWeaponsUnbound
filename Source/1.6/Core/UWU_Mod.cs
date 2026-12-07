using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using UniqueWeaponsUnbound.HaulPlanning;
using Verse;

namespace UniqueWeaponsUnbound
{
    public class UWU_Mod : Mod
    {
        // Setter is internal so the headless test suite can install a settings
        // instance; production assigns it exactly once, in the ctor below.
        public static UWU_Settings Settings { get; internal set; }

        private Vector2 settingsScroll;
        private float settingsHeight;

        // Whether the skill-check subsection is expanded. Purely a dialog-level
        // view state (never scribed): derived from the stored subject the first
        // time the dialog draws after opening, then driven only by the
        // player's own clicks on the "Require minimum crafting skill" checkbox.
        // Null means "derive on next draw"; WriteSettings (fired when the
        // dialog closes) and Reset to defaults clear it so the next open
        // re-derives.
        private static bool? skillCheckExpanded;

        // The declared defaults, read off a fresh instance so the tooltips'
        // "Default: {0}." and the sliders' "(default)" suffix cannot drift
        // from the field initializers in UWU_Settings.
        private static readonly UWU_Settings Defaults = new UWU_Settings();

        // The colours the optional DLC's and mod's names take wherever this
        // window prints them, the maintainer's pick per name (the family
        // settings rules: RimworldModTemplate,
        // Source/<version>/Settings/CLAUDE.md, "Mod and DLC colours").
        // Ideology's is a readable red-orange, since its ExpansionDef badge
        // fill (179, 125, 125) is too muted for text; Vanilla Skills Expanded
        // takes the yellow of its preview art.
        private static readonly Color IdeologyColor = ColorLibrary.Salmon;
        private static readonly Color VseColor = ColorLibrary.Yellow;

        public UWU_Mod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<UWU_Settings>();
        }

        public override string SettingsCategory() => "UWU_SettingsCategory".Translate();

        public override void WriteSettings()
        {
            base.WriteSettings();
            skillCheckExpanded = null;
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            float buttonHeight = 30f;
            float buttonGap = 10f;
            Rect viewRect = new Rect(inRect.x, inRect.y, inRect.width, inRect.height - buttonHeight - buttonGap);
            Rect buttonRect = new Rect(inRect.x, inRect.yMax - buttonHeight, 200f, buttonHeight);

            float innerWidth = viewRect.width - 16f;
            Rect innerRect = new Rect(0f, 0f, innerWidth, Mathf.Max(settingsHeight, viewRect.height));
            Widgets.BeginScrollView(viewRect, ref settingsScroll, innerRect);

            Listing_Standard listing = new Listing_Standard();
            listing.Begin(new Rect(0f, 0f, innerWidth - 8f, 99999f));
            GameFont prev = Text.Font;

            listing.Gap();

            BeginSection(listing, "UWU_SettingsProgression".Translate());

            listing.CheckboxLabeled(
                "UWU_RestrictTraitsToDiscovered".Translate(),
                ref Settings.restrictTraitsToDiscovered,
                "UWU_RestrictTraitsToDiscoveredDesc".Translate(StateWord(Defaults.restrictTraitsToDiscovered)).Resolve());

            EndSection(listing);

            BeginSection(listing, "UWU_SettingsTraitCosts".Translate());

            listing.CheckboxLabeled(
                "UWU_UseRecipeBaseCost".Translate(),
                ref Settings.useRecipeBaseCost,
                "UWU_UseRecipeBaseCostDesc".Translate(StateWord(Defaults.useRecipeBaseCost)).Resolve());

            listing.Gap(RowGap);

            string costPct = PercentText(Settings.traitCostMultiplier);
            string costLabel = "UWU_TraitCostMultiplier".Translate(costPct);
            if (Settings.traitCostMultiplier == Defaults.traitCostMultiplier)
                costLabel += "UWU_DefaultSuffix".Translate();
            listing.Label(costLabel, tooltip: "UWU_TraitCostMultiplierDesc".Translate(
                PercentText(Defaults.traitCostMultiplier)));
            Settings.traitCostMultiplier = SliderRow(listing, Settings.traitCostMultiplier, 0f, 5f);
            Settings.traitCostMultiplier = Mathf.Round(Settings.traitCostMultiplier * 20f) / 20f;

            listing.Gap(RowGap);

            bool costsFree = Settings.traitCostMultiplier == 0f;
            string refundPct = PercentText(Settings.traitRefundRate);
            string refundLabel = "UWU_TraitRefundRate".Translate(refundPct);
            if (Settings.traitRefundRate == Defaults.traitRefundRate)
                refundLabel += "UWU_DefaultSuffix".Translate();
            if (costsFree)
            {
                DrawInertSlider(listing, refundLabel, Settings.traitRefundRate, 0f, 1f,
                    "UWU_RefundRateNoEffect".Translate());
            }
            else
            {
                listing.Label(refundLabel, tooltip: "UWU_TraitRefundRateDesc".Translate(
                    PercentText(Defaults.traitRefundRate)));
                Settings.traitRefundRate = SliderRow(listing, Settings.traitRefundRate, 0f, 1f);
                Settings.traitRefundRate = Mathf.Round(Settings.traitRefundRate * 20f) / 20f;
            }

            listing.Gap(RowGap);

            string rarityCapText = Settings.rarityCostCap.ToString("0.##");
            string rarityCapLabel = "UWU_RarityCostCap".Translate(rarityCapText);
            if (Settings.rarityCostCap == Defaults.rarityCostCap)
                rarityCapLabel += "UWU_DefaultSuffix".Translate();
            if (costsFree)
            {
                DrawInertSlider(listing, rarityCapLabel, Settings.rarityCostCap, 1f, 4f,
                    "UWU_CostSettingNoEffect".Translate());
            }
            else
            {
                listing.Label(rarityCapLabel, tooltip: "UWU_RarityCostCapDesc".Translate(
                    Defaults.rarityCostCap.ToString("0.##")));
                Settings.rarityCostCap = SliderRow(listing, Settings.rarityCostCap, 1f, 4f);
                Settings.rarityCostCap = Mathf.Round(Settings.rarityCostCap * 4f) / 4f;
            }

            listing.Gap(RowGap);

            string floorPct = PercentText(Settings.complexityFloorScale);
            string floorLabel = "UWU_ComplexityFloorScale".Translate(floorPct);
            if (Settings.complexityFloorScale == Defaults.complexityFloorScale)
                floorLabel += "UWU_DefaultSuffix".Translate();
            if (costsFree)
            {
                DrawInertSlider(listing, floorLabel, Settings.complexityFloorScale, 0f, 2f,
                    "UWU_CostSettingNoEffect".Translate());
            }
            else
            {
                listing.Label(floorLabel, tooltip: "UWU_ComplexityFloorScaleDesc".Translate(
                    PercentText(Defaults.complexityFloorScale)));
                Settings.complexityFloorScale = SliderRow(listing, Settings.complexityFloorScale, 0f, 2f);
                Settings.complexityFloorScale = Mathf.Round(Settings.complexityFloorScale * 20f) / 20f;
            }

            EndSection(listing);

            BeginSection(listing, "UWU_SettingsPrerequisites".Translate());

            string qualityLabel = "UWU_MinimumQuality".Translate(Settings.minimumQuality.GetLabel());
            if (Settings.minimumQuality == Defaults.minimumQuality)
                qualityLabel += "UWU_DefaultSuffix".Translate();
            else if (Settings.minimumQuality == QualityCategory.Normal)
                qualityLabel += "UWU_RecommendedSuffix".Translate();
            listing.Label(qualityLabel, tooltip: "UWU_MinimumQualityDesc".Translate(
                Defaults.minimumQuality.GetLabel()));
            float qualityValue = (int)Settings.minimumQuality;
            qualityValue = SliderRow(listing, qualityValue, 0f, (int)QualityCategory.Legendary);
            Settings.minimumQuality = (QualityCategory)Mathf.RoundToInt(qualityValue);

            listing.Gap(RowGap);

            listing.CheckboxLabeled(
                "UWU_AllowDefConversion".Translate(),
                ref Settings.allowDefConversion,
                "UWU_AllowDefConversionDesc".Translate(StateWord(Defaults.allowDefConversion)).Resolve());

            listing.Gap(RowGap);

            listing.CheckboxLabeled(
                "UWU_RequireCustomizationResearch".Translate(),
                ref Settings.requireCustomizationResearch,
                "UWU_RequireCustomizationResearchDesc".Translate(
                    UWU_ResearchDefOf.UniqueSmithing.label,
                    UWU_ResearchDefOf.UniqueMachining.label,
                    UWU_ResearchDefOf.UniqueFabrication.label,
                    StateWord(Defaults.requireCustomizationResearch)).Resolve());

            listing.Gap(RowGap);

            listing.CheckboxLabeled(
                "UWU_RequireRecipeResearch".Translate(),
                ref Settings.requireRecipeResearch,
                "UWU_RequireRecipeResearchDesc".Translate(
                    UWU_ThingDefOf.Gun_ChargeRifle.label,
                    UWU_ResearchDefOf.ChargedShot.label,
                    StateWord(Defaults.requireRecipeResearch)).Resolve());

            listing.Gap(RowGap);

            listing.CheckboxLabeled(
                "UWU_RequireWorkbench".Translate(),
                ref Settings.requireAppropriateWorkbench,
                "UWU_RequireWorkbenchDesc".Translate(StateWord(Defaults.requireAppropriateWorkbench)).Resolve());

            listing.Gap(RowGap);

            listing.CheckboxLabeled(
                "UWU_AllowUncraftable".Translate(),
                ref Settings.allowUncraftableCustomization,
                "UWU_AllowUncraftableDesc".Translate(StateWord(Defaults.allowUncraftableCustomization)).Resolve());

            listing.Gap(RowGap);

            if (Settings.allowArchotechCustomization)
            {
                // Held on: Archotech implies Ultratech at runtime (see
                // CustomizationRules.GetRequiredResearch). The stored setting
                // is left untouched so toggling Archotech off restores prior
                // intent.
                CheckboxRow(listing,
                    "UWU_AllowUltratech".Translate() + "UWU_IncludedByArchotechSuffix".Translate(),
                    "UWU_AllowUltratechImpliedDesc".Translate(),
                    ref Settings.allowUltratechCustomization,
                    forced: true);
            }
            else
            {
                listing.CheckboxLabeled(
                    "UWU_AllowUltratech".Translate(),
                    ref Settings.allowUltratechCustomization,
                    "UWU_AllowUltratechDesc".Translate(
                        UWU_ResearchDefOf.UniqueFabrication.label,
                        StateWord(Defaults.allowUltratechCustomization)).Resolve());
            }

            listing.Gap(RowGap);

            listing.CheckboxLabeled(
                "UWU_AllowArchotech".Translate(),
                ref Settings.allowArchotechCustomization,
                "UWU_AllowArchotechDesc".Translate(
                    UWU_ResearchDefOf.UniqueFabrication.label,
                    StateWord(Defaults.allowArchotechCustomization)).Resolve());

            listing.Gap(RowGap);

            DrawSkillCheckSettings(listing);

            EndSection(listing);

            BeginSection(listing, "UWU_SettingsHaulPlanner".Translate());

            DrawHaulPlannerOption(listing,
                HaulPlannerKind.Sequential,
                "UWU_HaulPlannerSequential".Translate() + "UWU_VanillaSuffix".Translate(),
                "UWU_HaulPlannerSequentialDesc".Translate(),
                enabled: true);

            listing.Gap(OptionGap);

            DrawHaulPlannerOption(listing,
                HaulPlannerKind.Sweep,
                "UWU_HaulPlannerSweep".Translate() + "UWU_DefaultSuffix".Translate(),
                "UWU_HaulPlannerSweepDesc".Translate(),
                enabled: true);

            listing.Gap(OptionGap);

            DrawHaulPlannerOption(listing,
                HaulPlannerKind.Thorough,
                "UWU_HaulPlannerThorough".Translate() + "UWU_ExperimentalSuffix".Translate(),
                "UWU_HaulPlannerThoroughDesc".Translate(),
                enabled: true);

            EndSection(listing);

            BeginSection(listing, "UWU_SettingsMiscellaneous".Translate());

            listing.CheckboxLabeled(
                "UWU_EnableGroundCustomization".Translate(),
                ref Settings.enableGroundCustomization,
                "UWU_EnableGroundCustomizationDesc".Translate(StateWord(Defaults.enableGroundCustomization)).Resolve());

            listing.Gap(RowGap);

            // Locked off without Ideology, whose palettes these are. The label
            // and tooltip name the DLC in its colour whether or not it is
            // active (a passing mention, coloured like any other); the
            // requirement suffix repeats the name only while it is missing.
            bool ideologyActive = ModsConfig.IdeologyActive;
            string ideologyName = IdeologyName().Colorize(IdeologyColor);
            TaggedString ideoColorsLabel = "UWU_EnableIdeoColors".Translate(ideologyName);
            if (!ideologyActive)
                ideoColorsLabel += "UWU_RequiresSuffix".Translate(ideologyName);
            CheckboxRow(listing,
                ideoColorsLabel.Resolve(),
                "UWU_EnableIdeoColorsDesc".Translate(
                    ideologyName,
                    StateWord(Defaults.enableIdeologyColors)).Resolve(),
                ref Settings.enableIdeologyColors,
                forced: ideologyActive ? (bool?)null : false);

            listing.Gap(RowGap);

            listing.CheckboxLabeled(
                "UWU_EnableStructureColors".Translate(),
                ref Settings.enableStructureColors,
                "UWU_EnableStructureColorsDesc".Translate(StateWord(Defaults.enableStructureColors)).Resolve());

            listing.Gap(RowGap);

            listing.CheckboxLabeled(
                "UWU_EnforceTraitColors".Translate(),
                ref Settings.enforceTraitColors,
                "UWU_EnforceTraitColorsDesc".Translate(StateWord(Defaults.enforceTraitColors)).Resolve());

            listing.Gap(RowGap);

            listing.CheckboxLabeled(
                "UWU_EnforceSoleTrait".Translate(),
                ref Settings.enforceCanGenerateAlone,
                "UWU_EnforceSoleTraitDesc".Translate(StateWord(Defaults.enforceCanGenerateAlone)).Resolve());

            listing.Gap(RowGap);

            DrawTraitLimitSettings(listing);

            EndSection(listing);

            // Room under the last section, so its final row scrolls clear of
            // the bottom edge.
            listing.Gap(SectionGap);

            Text.Font = prev;
            settingsHeight = listing.CurHeight;
            listing.End();
            Widgets.EndScrollView();

            if (Widgets.ButtonText(buttonRect, "RestoreToDefaultSettings".Translate()))
            {
                Settings.ResetToDefaults();
                skillCheckExpanded = null;
            }
        }

        // Every row sits one step in from its section heading, so the rows
        // read as the heading's children; the nested groups below (the skill
        // check, the trait limit options) add their own indent on top of it.
        private const float SectionIndent = 16f;

        // The window's vertical rhythm, tightest first. Every gap in the
        // listing is one of these four, and each sits between two rows, never
        // after a row as part of drawing it, so how far a row is from its
        // neighbour depends on how the two are related and not on which
        // helper drew them.
        //   OptionGap:  a radio group's label and its options, and a radio
        //               row and the slider that belongs to it
        //   HeadingGap: a section heading and its first row
        //   RowGap:     one setting and the next
        //   SectionGap: a section's last row and the next heading
        private const float OptionGap = 4f;
        private const float HeadingGap = 6f;
        private const float RowGap = 12f;
        private const float SectionGap = 30f;

        // The height a slider row takes. Listing_Standard.Slider takes 22,
        // but Widgets.HorizontalSlider draws its rail 2 to 10 down whatever
        // rect it is given, with the handle over it at 0 to 12 (identical on
        // 1.6 and 1.7). That leaves 12 empty under the rail where a line of
        // text has about 6 under its baseline, so the same gap reads wider
        // after a slider than after a checkbox. 16 leaves the rail that 6.
        private const float SliderHeight = 16f;

        // A section heading, then the indent its rows share until EndSection.
        // Leaves the font at Small, which every row is drawn in.
        private static void BeginSection(Listing_Standard listing, string heading)
        {
            Text.Font = GameFont.Medium;
            listing.Label(heading);
            Text.Font = GameFont.Small;
            listing.Gap(HeadingGap);
            IndentRows(listing, SectionIndent);
        }

        private static void EndSection(Listing_Standard listing)
        {
            OutdentRows(listing, SectionIndent);
            listing.Gap(SectionGap);
        }

        // The rect for one slider, followed by the listing's own row spacing
        // like every Listing_Standard row, so a slider that closes a block
        // leaves the same space behind it as any other row would.
        private static Rect SliderRect(Listing_Standard listing)
        {
            Rect rect = listing.GetRect(SliderHeight);
            listing.Gap(listing.verticalSpacing);
            return rect;
        }

        // Listing_Standard.Slider at this window's slider height.
        private static float SliderRow(Listing_Standard listing, float value, float min, float max)
        {
            return Widgets.HorizontalSlider(SliderRect(listing), value, min, max);
        }

        // Listing.Indent moves only the left edge, and every row is laid out
        // ColumnWidth wide from it (Listing.GetRect; identical on 1.6 and
        // 1.7), so the width has to come off as well or the row's right edge,
        // and with it the checkbox, the radio button or the end of the slider,
        // runs past the rows that are not indented. Rows drawn through
        // listing.GetRect or the Listing_Standard widgets need nothing more.
        private static void IndentRows(Listing_Standard listing, float width)
        {
            listing.Indent(width);
            listing.ColumnWidth -= width;
        }

        private static void OutdentRows(Listing_Standard listing, float width)
        {
            listing.ColumnWidth += width;
            listing.Outdent(width);
        }

        // The optional skill prerequisite, behind a "Require minimum crafting
        // skill" checkbox that expands two radio groups (who is checked, what
        // is demanded) and the flat-minimum slider. Unticking the checkbox
        // resets the subject to "no one" and collapses the section; ticking it
        // only expands (the subject stays "no one" until the player picks
        // one). Picking "no one" from the radio group does not collapse the
        // section — only reopening the dialog re-derives the expanded state.
        //
        // Within the section the second group and the slider render inert
        // while the subject is "no one"; the slider is also inert unless the
        // flat kind is in force. The weaponsmithing row is locked without
        // Vanilla Skills Expanded (shown unselected, with the requirement in
        // its label), and when it is nonetheless the stored selection the
        // flat row simply renders as active at the fallback level — mirroring
        // what SkillCheckRules.EffectiveKind enforces — without touching the
        // stored value, so installing VSE later restores the player's intent
        // (same non-mutating treatment as the Archotech-implies-Ultratech
        // checkbox above).
        private const float SkillCheckLabelIndent = 16f;
        private const float SkillCheckOptionIndent = 32f;

        private static void DrawSkillCheckSettings(Listing_Standard listing)
        {
            if (skillCheckExpanded == null)
                skillCheckExpanded = SkillCheckRules.Enabled;

            bool expanded = skillCheckExpanded.Value;
            listing.CheckboxLabeled("UWU_SkillCheckEnable".Translate(), ref expanded,
                "UWU_SkillCheckEnableDesc".Translate(
                    StateWord(Defaults.skillCheckSubject != SkillCheckSubject.None)).Resolve());
            if (expanded != skillCheckExpanded.Value)
            {
                skillCheckExpanded = expanded;
                if (!expanded)
                    Settings.skillCheckSubject = SkillCheckSubject.None;
            }
            if (!expanded)
                return;

            listing.Gap(RowGap);
            IndentRows(listing, SkillCheckLabelIndent);
            float optionTab = SkillCheckOptionIndent - SkillCheckLabelIndent;

            listing.Label("UWU_SkillCheckSubject".Translate(),
                tooltip: "UWU_SkillCheckSubjectDesc".Translate());

            DrawSubjectOption(listing, SkillCheckSubject.None,
                "UWU_SkillCheckSubjectNone".Translate() + "UWU_DefaultSuffix".Translate(),
                "UWU_SkillCheckSubjectNoneDesc".Translate(), optionTab);
            DrawSubjectOption(listing, SkillCheckSubject.CustomizingPawn,
                "UWU_SkillCheckSubjectPawn".Translate(),
                "UWU_SkillCheckSubjectPawnDesc".Translate(), optionTab);
            DrawSubjectOption(listing, SkillCheckSubject.BestOnMap,
                "UWU_SkillCheckSubjectMap".Translate(),
                "UWU_SkillCheckSubjectMapDesc".Translate(), optionTab);
            DrawSubjectOption(listing, SkillCheckSubject.BestAnywhere,
                "UWU_SkillCheckSubjectWorld".Translate(),
                "UWU_SkillCheckSubjectWorldDesc".Translate(), optionTab);

            listing.Gap(RowGap);

            bool enabled = SkillCheckRules.Enabled;
            string inertTip = "UWU_SkillCheckKindNoEffect".Translate();
            bool vseAvailable = VanillaSkillsExpandedIntegration.Available;
            SkillCheckKind effective = SkillCheckRules.EffectiveKind(out int flatLevel);

            Color prevColor = GUI.color;
            if (!enabled)
                GUI.color = Color.gray;
            listing.Label("UWU_SkillCheckKind".Translate(),
                tooltip: enabled ? "UWU_SkillCheckKindDesc".Translate() : inertTip);
            GUI.color = prevColor;

            if (DrawRadioOption(listing,
                "UWU_SkillCheckKindRecipe".Translate() + "UWU_DefaultSuffix".Translate(),
                enabled ? "UWU_SkillCheckKindRecipeDesc".Translate(TechTierSummary()) : inertTip,
                active: effective == SkillCheckKind.RecipeOrTechTier,
                enabled: enabled, tabIn: optionTab))
            {
                Settings.skillCheckKind = SkillCheckKind.RecipeOrTechTier;
            }

            if (DrawRadioOption(listing,
                "UWU_SkillCheckKindTechTier".Translate(TechTierLevels()),
                enabled ? "UWU_SkillCheckKindTechTierDesc".Translate(TechTierSummary()) : inertTip,
                active: effective == SkillCheckKind.TechTier,
                enabled: enabled, tabIn: optionTab))
            {
                Settings.skillCheckKind = SkillCheckKind.TechTier;
            }

            // Locked without VSE, never hidden, so the player can see what
            // the integration offers. A stored weaponsmithing selection then
            // shows as the flat row active at the fallback level (see the
            // summary comment above), which leaves this row unselected, and is
            // kept for when VSE returns. The requirement is named only while
            // VSE is missing; the tooltip credits the mod either way. With VSE
            // active but its API unresolved (logged at startup) the row is
            // locked with no suffix, since the requirement it would name is
            // met.
            string vseName = VanillaSkillsExpandedIntegration.ModName.Colorize(VseColor);
            TaggedString weaponsmithLabel = "UWU_SkillCheckKindWeaponsmith".Translate();
            if (!ModDetection.IsActive(VanillaSkillsExpandedIntegration.PackageId))
                weaponsmithLabel += "UWU_RequiresSuffix".Translate(vseName);
            if (DrawRadioOption(listing,
                weaponsmithLabel.Resolve(),
                enabled ? "UWU_SkillCheckKindWeaponsmithDesc".Translate(vseName).Resolve() : inertTip,
                active: effective == SkillCheckKind.WeaponsmithExpertise,
                enabled: enabled && vseAvailable, tabIn: optionTab))
            {
                Settings.skillCheckKind = SkillCheckKind.WeaponsmithExpertise;
            }

            // The flat row sits last so its slider closes the group instead of
            // splitting it. The radio label doubles as the slider's value label
            // (no "(default)" suffix here — on a radio row it would read as the
            // default option rather than the default level).
            string flatLabel = "UWU_SkillCheckKindFlat".Translate(flatLevel);
            string flatTip = enabled
                ? "UWU_SkillCheckKindFlatDesc".Translate(Defaults.skillCheckMinimumLevel)
                : inertTip;
            if (DrawRadioOption(listing, flatLabel, flatTip,
                active: effective == SkillCheckKind.FlatMinimum,
                enabled: enabled, tabIn: optionTab))
            {
                Settings.skillCheckKind = SkillCheckKind.FlatMinimum;
            }

            // Slider indented under its radio row's label. Live whenever the
            // group is, and touching it (a press over it or a value change)
            // also selects the flat kind, so the player needn't click the radio
            // first (under the weaponsmithing fallback that makes the displayed
            // fallback level the permanent choice). With the group inert
            // (subject "no one") the slider is grey and non-interactive, and
            // never re-enables anything.
            listing.Gap(OptionGap);
            Rect sliderRect = SliderRect(listing);
            sliderRect.xMin += optionTab + 12f;
            if (enabled)
            {
                // Read before the slider consumes the event.
                bool pressed = Event.current.type == EventType.MouseDown
                    && Event.current.button == 0 && Mouse.IsOver(sliderRect);
                int chosen = Mathf.RoundToInt(Widgets.HorizontalSlider(sliderRect, flatLevel,
                    SkillCheckRules.MinFlatLevel, SkillCheckRules.MaxFlatLevel));
                if (pressed || chosen != flatLevel)
                {
                    Settings.skillCheckMinimumLevel = chosen;
                    Settings.skillCheckKind = SkillCheckKind.FlatMinimum;
                }
                if (effective != SkillCheckKind.FlatMinimum)
                    TooltipHandler.TipRegion(sliderRect, "UWU_SkillCheckFlatSliderSelects".Translate());
            }
            else
            {
                GUI.color = Color.gray;
                Widgets.HorizontalSlider(sliderRect, flatLevel,
                    SkillCheckRules.MinFlatLevel, SkillCheckRules.MaxFlatLevel);
                GUI.color = prevColor;
                TooltipHandler.TipRegion(sliderRect, inertTip);
            }

            OutdentRows(listing, SkillCheckLabelIndent);
        }

        // The trait count limit, a radio group that closes the Miscellaneous
        // section so its rows do not split the checkboxes above. The
        // by-quality row's label and tooltip are built from the rule table
        // (see QualityLimitLevels and QualityLimitSummary), so the text cannot
        // drift from what TraitLimitRules enforces.
        private const float TraitLimitOptionIndent = 16f;

        private static void DrawTraitLimitSettings(Listing_Standard listing)
        {
            listing.Label("UWU_TraitLimit".Translate(),
                tooltip: "UWU_TraitLimitDesc".Translate());

            DrawTraitLimitOption(listing, TraitLimitMode.Vanilla,
                "UWU_TraitLimitVanilla".Translate() + "UWU_DefaultSuffix".Translate(),
                "UWU_TraitLimitVanillaDesc".Translate());
            DrawTraitLimitOption(listing, TraitLimitMode.ByQuality,
                "UWU_TraitLimitByQuality".Translate(QualityLimitLevels()),
                "UWU_TraitLimitByQualityDesc".Translate(
                    QualityLimitSummary(),
                    TraitLimitRules.LowestQualityWithTraits.GetLabel()));
            DrawTraitLimitOption(listing, TraitLimitMode.Unlimited,
                "UWU_TraitLimitUnlimited".Translate(),
                "UWU_TraitLimitUnlimitedDesc".Translate());
        }

        private static void DrawTraitLimitOption(
            Listing_Standard listing, TraitLimitMode mode, string label, string tooltip)
        {
            if (DrawRadioOption(listing, label, tooltip,
                active: Settings.traitLimitMode == mode, enabled: true,
                tabIn: TraitLimitOptionIndent))
            {
                Settings.traitLimitMode = mode;
            }
        }

        // The by-quality limits compressed for the radio label
        // ("0/0/0/1/2/3/3"), awful first. Every quality is listed, zeroes
        // included, so the row reads as one entry per quality the way the
        // tech-level skill row reads as one per tech level.
        private static string QualityLimitLevels()
        {
            var parts = new List<string>();
            foreach (QualityCategory quality in QualityUtility.AllQualityCategories)
                parts.Add(TraitLimitRules.QualityLimit(quality).ToString());
            return string.Join("/", parts);
        }

        // The same table spelled out for the tooltip ("good 1, excellent 2,
        // ..."), from the lowest quality that can hold a trait; the tooltip
        // covers the qualities below it in a sentence of their own.
        private static string QualityLimitSummary()
        {
            var parts = new List<string>();
            foreach (QualityCategory quality in QualityUtility.AllQualityCategories)
            {
                int limit = TraitLimitRules.QualityLimit(quality);
                if (limit > 0)
                    parts.Add("UWU_TraitLimitQualityEntry".Translate(quality.GetLabel(), limit));
            }
            return string.Join(", ", parts);
        }

        private static void DrawSubjectOption(
            Listing_Standard listing, SkillCheckSubject subject, string label, string tooltip,
            float tabIn)
        {
            if (DrawRadioOption(listing, label, tooltip,
                active: Settings.skillCheckSubject == subject, enabled: true, tabIn: tabIn))
            {
                Settings.skillCheckSubject = subject;
            }
        }

        // A 0..1 (or wider) fraction as the whole-number percentage the slider
        // labels and their tooltips' defaults show; the "%" itself is in the
        // Keyed strings.
        private static string PercentText(float fraction) => (fraction * 100f).ToString("F0");

        // A checkbox's default as its tooltip names it, in the colours of the
        // box's two states. Colorize returns a tagged plain string, so the
        // composed tooltip needs Resolve() rather than the implicit
        // TaggedString-to-string conversion, which strips the colour tags.
        private static string StateWord(bool enabled) => enabled
            ? "UWU_Enabled".Translate().Colorize(Color.green)
            : "UWU_Disabled".Translate().Colorize(ColorLibrary.RedReadable);

        // Ideology's name as the game localizes it, from its ExpansionDef, which
        // Core ships whether or not the DLC is owned (so the fallback is never
        // reached). The lookup is our own, case-insensitive one:
        // ModLister.GetExpansionWithIdentifier compares linkedMod
        // ("Ludeon.RimWorld.Ideology") exactly, so the lowercase
        // ModContentPack.IdeologyModPackageId never matches it
        // (decompile-verified on 1.6 and 1.7).
        private static string IdeologyName()
        {
            foreach (ExpansionDef expansion in ModLister.AllExpansions)
            {
                if (string.Equals(expansion.linkedMod, ModContentPack.IdeologyModPackageId,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return expansion.label;
                }
            }
            return "Ideology";
        }

        // A checkbox row that can be locked (the family settings rules'
        // model). forced: null for a live row; false for one a missing mod or
        // DLC locks off; true for one another setting holds on. A locked row
        // shows the forced value, never the stored one, so a greyed box cannot
        // read as an integration that is running; it ignores clicks and never
        // writes the stored field, so the player's choice returns once the row
        // unlocks. The whole row is greyed, because
        // Widgets.CheckboxLabeled(disabled: true) greys only the box. Laid out
        // as Listing_Standard.CheckboxLabeled lays out the live rows around
        // it.
        private static void CheckboxRow(
            Listing_Standard listing, string label, string tooltip, ref bool value,
            bool? forced = null)
        {
            if (!(forced is bool shown))
            {
                listing.CheckboxLabeled(label, ref value, tooltip);
                return;
            }

            Rect rect = listing.GetRect(Text.CalcHeight(label, listing.ColumnWidth));
            Widgets.DrawHighlightIfMouseover(rect);
            TooltipHandler.TipRegion(rect, tooltip);
            Color prevColor = GUI.color;
            GUI.color = Widgets.InactiveColor;
            Widgets.CheckboxLabeled(rect, label, ref shown, disabled: true);
            GUI.color = prevColor;
            listing.Gap(listing.verticalSpacing);
        }

        // The per-tier minimums for the radio tooltips ("neolithic 4, medieval
        // 5, ..."), read from the rule table so the text can't drift from the
        // behaviour.
        private static string TechTierSummary()
        {
            TechLevel[] tiers = SkillCheckRules.TechTiers;
            var parts = new string[tiers.Length];
            for (int i = 0; i < tiers.Length; i++)
            {
                parts[i] = "UWU_SkillCheckTierEntry".Translate(
                    tiers[i].ToStringHuman(),
                    SkillCheckRules.TechTierMinimumCraftingSkill(tiers[i]));
            }
            return string.Join(", ", parts);
        }

        // The same table compressed for the tech-level radio label
        // ("4/5/7/9/12/15"), lowest tier first.
        private static string TechTierLevels()
        {
            TechLevel[] tiers = SkillCheckRules.TechTiers;
            var parts = new string[tiers.Length];
            for (int i = 0; i < tiers.Length; i++)
                parts[i] = SkillCheckRules.TechTierMinimumCraftingSkill(tiers[i]).ToString();
            return string.Join("/", parts);
        }

        // One radio row of a labelled group, led by the option gap so the
        // first option sits as far under the group's label as the options sit
        // from each other, and the last leaves nothing behind it. Disabled
        // rows render in vanilla's subtle grey and ignore clicks
        // (Widgets.RadioButtonLabeled still reports the click, so the enabled
        // check lives here). Returns true when an enabled row was clicked.
        private static bool DrawRadioOption(
            Listing_Standard listing, string label, string tooltip, bool active, bool enabled,
            float tabIn = 0f)
        {
            listing.Gap(OptionGap);
            bool clicked = listing.RadioButton(label, active, tabIn, tooltip, null, disabled: !enabled);
            return clicked && enabled;
        }

        // A grayed, non-interactive slider row for a setting that currently has
        // no effect, with the explanation as a tooltip over the slider.
        private static void DrawInertSlider(
            Listing_Standard listing, string label, float value, float min, float max,
            string tooltip)
        {
            Color prevColor = GUI.color;
            GUI.color = Color.gray;
            listing.Label(label);
            Rect sliderRect = SliderRect(listing);
            Widgets.HorizontalSlider(sliderRect, value, min, max);
            TooltipHandler.TipRegion(sliderRect, tooltip);
            GUI.color = prevColor;
        }

        // Renders one row of the haul-planner radio group. Disabled options
        // render darkened and ignore clicks. Selecting an enabled option flips
        // Settings.haulPlannerKind to that value. The label is passed in fully
        // composed (including any "(default)" / "(vanilla)" suffix).
        private static void DrawHaulPlannerOption(
            Listing_Standard listing,
            HaulPlannerKind kind,
            string label,
            string tooltip,
            bool enabled)
        {
            bool active = Settings.haulPlannerKind == kind;

            if (enabled)
            {
                if (listing.RadioButton(label, active, tabIn: 0f, tooltip: tooltip))
                {
                    Settings.haulPlannerKind = kind;
                }
            }
            else
            {
                Color prevColor = GUI.color;
                Color prevContent = GUI.contentColor;
                // Compound the tint: GUI.color attenuates the whole control,
                // GUI.contentColor specifically attenuates text/icon glyphs.
                // Together they multiply (~0.4 * 0.5 = 0.2 effective), which
                // reads as visibly darker than plain Color.gray would.
                GUI.color = new Color(0.4f, 0.4f, 0.4f);
                GUI.contentColor = new Color(0.5f, 0.5f, 0.5f);
                // Force-render as inactive even if Settings somehow points
                // here (e.g. via a save from a future build); the runtime
                // factory falls back to Sequential for unrecognized values
                // anyway, so showing it inactive here matches behavior.
                listing.RadioButton(label, active: false, tabIn: 0f, tooltip: tooltip);
                GUI.contentColor = prevContent;
                GUI.color = prevColor;
            }
        }
    }
}
