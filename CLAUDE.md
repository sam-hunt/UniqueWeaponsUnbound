# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

**Unique Weapons Unbound** is a RimWorld 1.6 and 1.7 mod that allows players to customize unique weapons. Requires the Harmony mod and the Odyssey DLC.

## Build Commands

```bash
# Build the mod (outputs to 1.6/Assemblies/ AND atomically redeploys to the RimWorld Mods folder)
dotnet build UniqueWeaponsUnbound.sln -c Release

# Build only the main project (also triggers the deploy)
dotnet build Source/1.6/UniqueWeaponsUnbound.csproj

# Override RimWorld install path
RIMWORLD_PATH="/path/to/RimWorld" dotnet build UniqueWeaponsUnbound.sln -c Release
# Or: dotnet build -p:RimWorldPath="/path/to/RimWorld"
```

The build compiles against the `Krafs.Rimworld.Ref` NuGet package (pinned to the final 1.6 build, `1.6.4871`) everywhere, locally and in CI; the local RimWorld install is never referenced, only deployed to and decompiled. The install path (auto-detected on Windows/Linux/Mac including WSL targeting a Windows install, or `RIMWORLD_PATH`) decides only whether the build deploys, gated on the game's `Mods/` folder existing so it works on the 1.6 Unity layout and the flat 1.7 Waylith layout alike. For api inspection (monodis, ilspycmd etc), the local installation is the source of truth, but its assembly is whichever Steam branch is installed (now 1.7), so a decompile-verified call path recorded against 1.6 should say which version it was verified on, and say so again if a re-verification on 1.7 differs. The `rimworld-logs` skill has the per-version paths.

### Deployment

Every local build auto-deploys into the RimWorld `Mods/` folder (when a local install is detected) — no separate clean/copy step. The `StageMod` target in `Source/1.6/UniqueWeaponsUnbound.csproj` is the **single source of truth** for what ships: it wipes the target dir and recopies a whitelist of runtime file types, so deleted/renamed files never linger. To change what ships, edit its `_ModFiles` ItemGroup. CI (`.github/workflows/release.yml`) and the local Stop hook both reuse this target, so the release zip can't drift from the local deploy. After the copy it rewrites every staged `.xml` without its comments (the inline `StripXmlComments` task beside it); the repo files are untouched, and everything that reads XML from disk (the translation checker, the probe, the tests) reads the repo, while the smoke test boots the stripped copy. The Steam upload is this same local deploy, so it ships stripped too.

A tracked Stop hook (`.claude/hooks/sync-mod.sh`, wired by the tracked `.claude/settings.json`; logs to `$TMPDIR/UniqueWeaponsUnbound-build.log`) rebuilds + redeploys after any turn that touched mod source/content. The script is byte-identical across the mod family and derives the solution, project folder and mod name itself, so change it in the template and copy it verbatim, never per repo; it bails when no RimWorld install is found, so CI and contributors without the game are unaffected. Its `find` watch list must cover every content root `StageMod` ships (root, any version folder, and the compat roots `Mods/` and `*/Mods/`), or edits under a missed root silently stop redeploying.

**WSL Setup:** Requires `RIMWORLD_PATH` env var in `~/.bashrc` pointing to the Windows RimWorld install (e.g., `/mnt/c/Program Files (x86)/Steam/steamapps/common/RimWorld`). The test suite's 1.6 runtime assemblies come from `~/.local/share/RimWorld-1.6/Managed` by default, or `RIMWORLD_MANAGED_1_6` (see Tests).

**Releases:** Push a tag matching `v*.*.*` to trigger the release workflow (`.github/workflows/release.yml`). Tags include `X.Y.Z-rc.N` release candidates: CHANGELOG-less and Workshop-less, with the suffix only in `modVersion` and `AssemblyInformationalVersion` (the numeric assembly attributes stay `X.Y.Z.0`); `release.yml` treats any suffixed tag as a prerelease to match, and the `/release` skill resolves the version and measures ranges from the last *stable* tag.

### Tests

xUnit suite under `Tests/1.6/` (a separate project, never shipped). Run natively:

```bash
dotnet test Tests/1.6/UniqueWeaponsUnbound.Tests.csproj
```

vstest hosts the net472 suite via mono automatically. CI builds but doesn't run it. The release skill runs the suite and a Release build as its first gate.

The suite loads the game's real 1.6 runtime assemblies (Krafs's reference-only stubs
cannot be loaded at run time). The Tests csproj resolves their folder in order:
`RIMWORLD_MANAGED_1_6`, then a 1.6 install's `<Data>/Managed/`, then the frozen copy at
`~/.local/share/RimWorld-1.6/Managed` (its README.txt records provenance). A 1.7 install
has no 1.6 assemblies at all, so on 1.7 the frozen copy is the only source; without one
the build still succeeds on the Krafs fallback but every test fails with
`TypeLoadException` on Assembly-CSharp, and that fallback run overwrites any real DLLs an
earlier build had copied into the test bin.

If a native test failure looks runtime-flavored, suspect assembly resolution first:
mono resolves field types eagerly where the Windows CLR is lazy, so a DLL missing
from the test bin copy target (see the comment in the test csproj) throws
`BadImageFormatException`/`TypeLoadException` under mono only — and one such failure
can poison static state and surface as unrelated value mismatches downstream.

**Startup smoke test (pre-release):** `python3 Scripts/integration-smoke-test.py` (game
closed) boots UWU plus its optional integration mods (VEF, Alpha Armoury) and family
siblings on a pinned list, then classifies Player.log errors by origin and fails on
anything attributed to UWU or an integration seam. Run before every release (wired into
the release skill); thin shim over the shared engine in `l10n/smoke/` (born from the
BetterTradersGuild v1.1.0 CWTL incident).

## Architecture

### Entry Point

`Source/1.6/Core/ModInitializer.cs` - Static constructor with `[StaticConstructorOnStartup]` auto-patches via Harmony attribute discovery. Harmony ID: `shunter.uniqueweaponsunbound`.

**Patch-timing hazard (other mods' methods):** applying a Harmony detour JIT-compiles the target method, which runs its declaring type's static ctor — done before defs load, a target cctor that resolves defs breaks permanently (the BetterTradersGuild v1.1.0 CWTL incident). This repo patches from `[StaticConstructorOnStartup]` (post-defs), which guards against it; that placement is load-bearing — never move `PatchAll()` or a manual `Patch()` onto the `Mod` constructor path, especially for a patch targeting another mod's method. Worked example of deferring foreign-target patches when ctor-time patching is required: BetterTradersGuild's `Core/DeferredModPatches.cs`.

### Key Patterns

**Mod-active checks from C#:** always `ModDetection.IsActive(packageId)` (`Utilities/ModDetection.cs`), never `ModsConfig.IsActive(string)`: the latter is an exact match on the stored ids, and when a packageId is installed both locally and from the Workshop, the Workshop copy is stored with a `_steam` postfix, so the exact match misses it whenever that copy is the active one (a Workshop-only install keeps the plain id; decompile-verified in `ModLister.TryAddMod` on 1.6 and 1.7). The engine's own `MayRequire`/`IfModActive` gates are postfix-tolerant, so XML never had the problem.

**Customize gizmo is a startup-injected comp (`Comps/CompCustomizeGizmo.cs`):** the ground-weapon gizmo comes from our own `ThingComp` overriding `CompGetGizmosExtra`, not a Harmony patch. Its `CompProperties` is not in XML: `UWU_Startup.Run` appends it to every def in `WeaponRegistry.AllCustomizableDefs` right after the registry is built, because "has a unique variant" is computed and XPath cannot express it. Consequences: a weapon def outside the registry never shows the gizmo (so the dev-mode "no unique variant" reason is right-click only), the injection must stay idempotent and per-load like everything else in `Run`, and the comp must never scribe anything (vanilla rebuilds comps from `def.comps` on load, which is what keeps the mod safe to add and remove). A `DefModExtension` cannot replace it: it has no runtime hooks. An equipped-weapon gizmo cannot use it either, since `CompGetEquippedGizmosExtra` exists only on `CompEquippable` (decompile-verified on 1.6 and 1.7), so that entry point would need a `Pawn_EquipmentTracker.GetGizmos` postfix.

**One applier, two hosts (`Utilities/CustomizationApplier.cs`):** what a `CustomizationSpec` op does to the weapon Thing (trait add/remove, the base<->unique conversion at the 0<->1 trait boundary, cosmetics, finalize) lives only in `CustomizationApplier`. `JobDriver_CustomizeWeapon` wraps each op in payment and the refund ledger; the dev god-mode edit (`ApplyInstantly`) runs the whole spec at once for free. Never mutate the weapon from a host directly, or the instant path drifts from what a real job produces. A host that needs something at a precise point inside an op gets a callback (`onConverted` fires right after the replacement Thing spawns, `onTraitRemoved` between a removal and the conversion it may trigger), and that ordering is what keeps the driver's weapon pointer and refund credit right when a later step of the same op throws.

**Trait count limit (`Utilities/TraitLimitRules.cs`):** the `traitLimitMode` setting (vanilla's three by default, by weapon quality, or unlimited) resolves to one number per weapon, `TraitLimitRules.MaxTraitsFor`, and the settings label and tooltip are built from the same table. Vanilla has no limit outside generation (`CanAddTrait` never checks one), and ours is enforced in exactly one place, the dialog's add-a-trait check (`TraitValidationUtility.GetRejectionReason`): the job driver and the applier never re-check, so a spec built under one setting is honored as written. A weapon already at or over its limit is left alone and simply takes no additions until traits are removed. Under the by-quality mode a quality that allows no traits blocks a non-unique weapon at `CustomizationRules.IsCustomizable` (it could only open a dialog with nothing to do, since cosmetics live on the unique comp), after the minimum-quality prerequisite, which stays the blunter gate and names its own threshold; an already-unique weapon still opens so its traits can come off. The table tops out at vanilla's three for masterwork and legendary, the only qualities a generated unique can have (see the research doc's Quality System section), so no vanilla-generated weapon starts over its limit.

**Dev god-mode edit:** with `DebugSettings.ShowDevGizmos` (dev mode and god mode; identical on 1.6 and 1.7) a second, iconless `DEV:` gizmo appears after the real Customize gizmo on a ground weapon, the vanilla idiom (of the 117 vanilla files with a `DEV:` gizmo, 106 gate it on `ShowDevGizmos` and most of the rest on `godMode` directly, none on dev mode alone, and 4 of the 219 gizmos set an icon; counted on 1.6 and 1.7): it is added, never swapped in for the real gizmo. It skips every gate and the targeter (only the spawned and multi-select checks still apply, so it also shows where the real gizmo is hidden), opens the dialog pawnless, and Confirm applies on the spot. Trait validity rules still hold in it, except that the by-quality trait limit falls back to the flat three, quality being a prerequisite like the rest. The mode is fixed when the dialog is constructed, never re-read. In that mode the dialog has no pawn, so costs are zeroed at a single choke point (`CachedPipelineCost` returns empty), which is also what keeps the pawn-dependent resource count unreachable: do not add a second cost source that bypasses it. A customization job already running on the weapon is cancelled by the edit (retargeted on each conversion, then interrupted, so its normal weapon-return still finds a live Thing). Dev mode without god mode is untouched and still shows the diagnostic disabled reasons; the real gizmo and the right-click options stay on the real job flow even in god mode, which is how the real flow is tested with god mode on. Its strings are hardcoded English like vanilla's `DEV:` gizmos, so it adds no translation surface.

**Namespace Convention:** Use `*Patches` suffix for patch namespaces to avoid RimWorld type conflicts.

**Warnings are build errors:** The csproj files set `TreatWarningsAsErrors`, so every compiler and analyzer warning fails the build, locally, in the Stop hook and in CI. Severities are pinned in `.editorconfig`: `warning` blocks the build, `suggestion` is IDE-only. Fix the code, not the severity, unless the rule is wrong for this domain.

**Comments:** Plain `//` comments only — never XML doc comments (`///` with `<summary>` etc.). No tooling consumes the doc XML in this project, so the tag scaffolding is noise.

**Serialized Fields:** Use camelCase for fields serialized via `Scribe_Values.Look` to match save file XML element names (per .editorconfig). PascalCase for all other public members.

**Trait-effect-lines contract (`Utilities/TraitEffectLinesIntegration.cs`):** our trait tooltip's
"Effects" block is built from vanilla `WeaponTraitDef` fields, and for a **melee** trait nearly all of
them are inert — `damageDefOverride`, `extraDamages` and `equippedStatOffsets` are read only by the
projectile and bladelink paths, so such a trait would list a market value and nothing else. A
publisher mod (Unique Melee Weapons) supplies the missing lines by attaching a `DefModExtension`
whose **simple type name** is `TraitEffectLinesExtension`, exposing a public `List<string> lines`
of unstyled, already-localized text. We duck-type it, so neither assembly references the other.
**The type name and field name are the contract** — changing what we match on silently empties those
tooltips. Resolved once at startup via `VerifyReflection()` (called from `ModInitializer` beside the
other reflection checks) so a shape mismatch is reported during load, leaving draw time a plain
dictionary lookup. Covered by `TraitEffectLinesIntegrationTests`, which guards our reader only; a
rename on the *publisher's* side is invisible to it.

A publisher can also make an "inert" field live via its own patch, in which case both sides would
describe it: Unique Melee Weapons routes `equippedStatOffsets` to the wielder, so `BuildTraitTooltip`
prints that list **only when the publisher produced no lines** for the trait, letting the publisher's
own wielder-marked line stand alone. `statOffsets`/`statFactors` need no such guard, since vanilla
already displays those and publishers leave them to it.

**Trait stat rows render unfinalized.** Every `StatModifier` on a trait is a raw, pre-curve delta, so
print it with `stat.Worker.ValueToString(value, finalized: false, sense)` — what vanilla
`CompUniqueWeapon` does. `StatDef.ValueToString` defaults to `finalized: true` and applies
`toStringStyle`, which renders `MeleeHitChance`'s raw `-1` as `-100%` instead of `-1.0`.

**No `?.`/`??`/`??=` on Unity objects:** Never use null propagation or null coalescing on
receivers deriving from `UnityEngine.Object` (`Material`, `Texture`, `RenderTexture`,
`GameObject`, ...). Unity overloads `==` so destroyed objects compare equal to null;
`?.` bypasses the overload with a raw reference check and then throws
`MissingReferenceException` on the member access. Use explicit `== null`/`!= null`
guards for those types. Verse types (`Thing`, `Pawn`, `ThingComp`, defs) are plain
classes where `?.` is fine. Enforced at build time by UNT0007/UNT0008/UNT0023
(Microsoft.Unity.Analyzers). Corollary: never bulk-apply Roslynator's RCS1146
(use conditional access) fixer to Unity-typed receivers; see the note in `.editorconfig`.

**Label casing (vanilla convention):** thing/trait/def labels placed mid-sentence in
player-facing text use the lowercase form (`LabelShort`, `.label`) — vanilla renders
"Pick up revolver x1", never "Pick up Revolver x1". Keyed strings carry their own
sentence-start capital; where a `{0}` placeholder can begin the sentence (bail messages,
some translations reorder it there), `CapitalizeFirst()` the composed string instead of
capitalizing the argument. `LabelCap`/`LabelShortCap` is for standalone display (list
rows, name fields) and proper nouns (pawns, precepts).

**Per-load startup (`Core/UWU_Startup.cs`):** an in-process play-data reload (mid-session language
switch) replaces every def instance, and a `[StaticConstructorOnStartup]` type initializer never
re-runs — so all def-derived/def-mutating startup work lives in `UWU_Startup.Run()`, fired once per
load (directly from `ModInitializer` on the first load, from the
`StaticConstructorOnStartupUtility.CallAll` postfix on every reload), and everything it calls must
stay idempotent. Texture-caching static ctors keep the attribute (it keeps the first
`ContentFinder` call on the main thread), but a mod-shipped texture must not sit in a plain static:
a reload `Object.Destroy`s every texture from a mod's `Textures/` folder (`ModContentPack.ClearDestroy`)
while the type initializer never re-runs, leaving a dead reference (the gizmo icon went blank).
Hold it behind a getter that re-resolves on an explicit Unity-null `== null` check (never `??`/`??=`);
vanilla/DLC paths survive via the `Resources.Load` fallback. See `Defs/UWU_Textures.cs`. Full rationale and the verified load ordering live in
`Patches/StaticConstructorOnStartupUtility_CallAll_Patch.cs`.

**Logging:** Prefix mod-specific logs with the mod name — `Log.Message("[Unique Weapons Unbound] ...")`.

**Settings Triple Invariant:** see `Source/1.6/Core/CLAUDE.md`.

## Localization

English (Keyed files + def fields) is the source of truth; other languages derive from it via the
`/translate` skill (`.claude/skills/translate/SKILL.md` — grounding rules, this mod's translation
surface, and the `labelKeywords` convention; per-language glossaries live beside it in
`glossary/<Language>.md`) and are validated deterministically by
`python3 Scripts/check-translations.py` (also a CI release gate). The DefInjected expected set is
the checked-in sidecar `Scripts/expected-injections.json`: a dump of every injection point the
*live* game sees for this mod — including any vanilla-inherited field or C#-default comp string
that never appears in this repo's XML — produced by `Scripts/refresh-translation-expectations.py`
driving the L10nProbe dev mod through the game's own walker. The checker refuses to run against
stale expectations (any defName in `Defs/` the sidecar has never seen, or label/description text
that drifted), so new content forces a regen and the regen sees everything the game sees; the
release skill regenerates every release, which also covers vanilla updates changing inherited text
under unchanged defNames. Def type folders are the loader-accepted names, so this mod's own def
class appears as the namespace-qualified `UniqueWeaponsUnbound.TraitCostRuleDef` in both the
sidecar and `DefInjected/`. The public language roster lives in CONTRIBUTING.md and must move in
the same commit as any language change.

- **Player-facing text follows `l10n/languages/English.md`** (def labels and descriptions, `Keyed/`,
  `About.xml`, `.steamworkshop/`): read it before writing or changing any. Its mechanical rules (no
  dashes, semicolons, "Whether" openers or parenthetical asides) are checked by
  `Scripts/check-translations.py` as `[player text]` warnings, which `--strict` turns into release
  errors. Code comments, def comments and this file are unaffected.
- **Shared l10n toolkit (`l10n/` submodule):** the family-wide translation process, per-language
  mechanics references, cross-language lessons, Workshop conventions, and the checker/refresh
  script engines live in the `rimworld-l10n` repo, consumed here as the `l10n/` git submodule
  (canonical working checkout: `~/dev/rimworld-l10n`). `Scripts/check-translations.py` and
  `Scripts/refresh-translation-expectations.py` are thin per-repo config shims over its engines. If
  `l10n/` is empty, run `git submodule update --init`. Never edit `l10n/` in place here:
  mod-independent learnings go upstream in the canonical checkout; mod-specific learnings (coined
  terms, `labelKeywords`, `RulePackDef` worked examples) go in this repo's skill/glossary. The
  L10nProbe dev mod's source now lives at `l10n/probe/`; build/deploy it only from the canonical
  `~/dev/rimworld-l10n` checkout. Upstream ships as semver release tags (`vMAJOR.MINOR.PATCH`; a
  major means this repo's shim or flow needs an edit), and the pin here moves only at release
  (release skill step 3), at the start of a translation pass, or when a new major lands, never per
  upstream commit, so `git submodule status` names the pinned tag and a stable repo's log stays
  free of pin bumps.

**Workshop title coupling:** each language's `UWU_SettingsCategory` Keyed value is the localized
Steam Workshop title and must equal the title line (line 1) of
`.steamworkshop/Description/<Language>.txt` — always change the two together (English keeps
`Unique Weapons Unbound` in both).

For reading `Player.log` or disassembling the RimWorld API, use the `rimworld-logs` skill.

