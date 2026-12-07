# Changelog

All notable changes to Unique Weapons Unbound will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

<!-- Entries are short one-liners ready to paste as Steam Workshop change notes: what changed for the player, no rationale, no def names, no sub-bullets. -->

## [1.9.0] - 2026-12-08

### Added

- Trait count limit can now scale with weapon quality.
- Dev mode: a free, instant customize button in god mode.

### Changed

- Settings that need a missing DLC or mod are shown locked instead of hidden.
- Tidier settings layout.
- Translations updated for every language.

### Fixed

- Weapons in containers such as outfit stands now count as discovered.
- Confirm no longer starts enabled on an unchanged weapon.
- Royalty techprint requirement no longer lost after a language switch.

## [1.8.0] - 2026-11-26

### Added

- Setting to stop traits from enforcing their color, so a weapon with a trait such as tox rounds or gold inlay can be given any color. Enforced by default, as before.
- Every setting's tooltip now shows its default, and the trait cost and refund rate sliders gain tooltips.

### Changed

- Smaller download: the shipped XML no longer carries developer comments, and every image is recompressed without any change to the pixels
- Settings, messages and descriptions reworded to match the game's own wording, such as colonist, ingredients and fire rate.
- Customization dialog buttons use the game's own translated labels.
- The Customize button on weapons is now delivered more efficiently, and also appears on modded weapons that cannot be forbidden.
- Translations updated for every language.

## [1.7.2] - 2026-10-17

### Changed

- Mod preview image now shows RimWorld 1.7.

## [1.7.1] - 2026-10-16

### Changed

- Hardened the customization dialog so an error inside it no longer breaks the rest of the UI.
- Hardened the customize menu option against weapons with broken labels.
- Preview now uses the game's own icon renderer.
- Reset button now uses vanilla's translated "Restore defaults" label.

## [1.7.0] - 2026-10-15

### Added

- RimWorld 1.7 support.

### Fixed

- Customize gizmo icon no longer goes blank after switching language.

## [1.6.0] - 2026-10-04

### Added

- Optional crafting skill check for customization (off by default).
- Skill check subject: the customizing pawn, or the best colonist on the map or anywhere.
- Skill requirement: recipe, tech level, flat minimum, or VSE weaponsmithing expertise.
- Traditional Chinese localization (machine-assisted; review welcome).

### Changed

- Higher-quality customize gizmo icon.

### Fixed

- Customization keeps working after switching language mid-session.
- No duplicate texture variants when a mod is loaded twice.

## [1.5.2] - 2026-08-07

### Fixed

- Labels read lowercase mid-sentence, matching vanilla.
- Multi-weapon selection no longer shows a merged customize gizmo.
- Customize gizmo costs much less per frame.
- Hardened the variant preview against destroyed Unity materials.

## [1.5.1] - 2026-08-04

### Fixed

- Trait stat changes now apply immediately, without a save reload.
- The preview weapon's info card now shows the stats and abilities you will actually get.

## [1.5.0] - 2026-08-03

### Added

- Simplified Chinese, Korean, German, Spanish, French, and Brazilian Portuguese localizations (machine-assisted; review welcome).
- Trait-aware customization costs — traits now price the fitting rather than a flat material bill.
- Trait matching on defName tokens, so localized and modded trait labels still price correctly.
- Melee cost vocabulary, plus new metal-fittings, blood, and oversized rules.
- Rare traits cost more, scaled by rarity and capped. Negative traits unaffected.
- A minimum cost for component-less spacer weapons, scaled by quality and rarity.
- Setting: rare trait cost cap (1-4x, default 2x; 1x disables the rule).
- Setting: advanced trait minimum cost (0-200%, default 100%; 0% removes the floor).
- Melee trait effects published by other mods now appear in trait tooltips.

### Changed

- RimWorld Multiplayer marked incompatible — client-local cost settings can desync.

### Fixed

- Trait stat rows render unfinalized; `MeleeHitChance -1` no longer shows as `-100%`.
- Wielder-side stat offsets are no longer double-reported.

## [1.4.2] - 2026-07-24

### Added

- Russian localization.
- Japanese localization (machine-assisted).
- Generated weapon names can now reference the weapon's material via a new `stuff_adjective` grammar symbol.

## [1.4.1] - 2026-07-23

### Added

- **Per-phase startup timing** — the init diagnostics log now breaks down total startup time by phase, so slowness can be pinned down without external profiling.

## [1.4.0] - 2026-07-21

### Added

- InfoCard button on the customization preview, showing full stats and quality
- Full weapon identity stamped onto the info card preview, plus an original-weapon card for side-by-side comparison

### Fixed

- Negative traits are now also detected via marketValueOffset

## [1.3.0] - 2026-07-05

### Added

- Improved weapon preview shows the actual resulting appearance rather than a prediction
- Thorough Haul planner added, customization materials can be gathered in fewer trips
- Warning when multiple unique defs claim the same base weapon, to help spot mod conflicts

### Fixed

- No longer errors on techprint fields without Royalty DLC active
- Material, biocoding, and art are preserved across def conversion
- Haul trips now account for mass already carried
- Base->unique collisions resolve deterministically

## [1.2.2] - 2026-05-25

### Added

- Log a startup warning and surface an "Orphan Unique Weapons" row in startup diagnostics for unique weapons with no detectable base (mod-author visibility)
- Dev diagnostics for tech-level gating, with hardened tech-level enforcement

### Fixed

- Invalidate Verb burst caches when traits change so cached projectile/burst behavior refreshes
- Close double-recovery window in the weapon return toil
- Prevent phantom abilities on customized weapons
- Surface no-compatible-traits state in the customization dialog
- Surface ingredient reservation failures at confirm time
- Surface bail messages on silent customization paths
- Detect Alpha Armoury API drift without nagging users who don't have it
- Surface CompUniqueWeapon reflection failures at startup

### Changed

- Isolate dialog open and per-frame render failures
- Harden research-tab filter against throws and reduce per-frame work
- Verify and harden remaining reflection sites
- Isolate finalize-toil failures from the job error path
- Isolate ApplyOperation failures per customization op
- Isolate ability heal failures at job start
- Isolate gizmo build and click failures
- Isolate float menu failures per weapon entry
- Isolate Initialize failures across subsystems
- Narrow weapon gizmo patch to CompForbiddable
- Consolidate tech-level gate around configured ceiling
- Align UWU_Settings field lists to UI section order
- Split JobDriver_CustomizeWeapon into phase partials

## [1.2.1] - 2026-05-12

### Added

- Alpha Armoury weapon tweaking kits now contribute their stored trait to the discovered-trait pool

## [1.2.0] - 2026-05-07

### Added

- New setting to restrict trait additions to discovered weapons' traits only
- Trait cost multiplier slider now goes up to 500% (previously 300%)
- Customization dialog now caches available ingredient counts for its lifetime, reducing per-frame work

## [1.1.0] - 2026-05-06

### Added

- Sweep + Held-Karp haul planner is now the default. Pawns batch ingredient pickups using both the carry tracker and inventory, dramatically cutting trips for resource-heavy customizations
- Customize-weapon jobs now save and resume correctly mid-round (job state and spec are scribed)
- New "Ingredient hauling" settings section to choose the planner. Sequential remains as a safe fallback
- xUnit test project with Sequential and Sweep coverage

### Fixed

- Static-init scans and the runtime cost pipeline now isolate per-def errors, so a single malformed third-party def can no longer silently break the mod (float menu options going missing). Errors are logged with the originating mod for bug-report routing

### Changed

- Internal refactor: introduced a haul planner abstraction (`IHaulPlanner` plus DTOs), and split `WeaponModificationUtility` into focused helpers

## [1.0.4] - 2026-05-01

### Fixed

- Drafted pawns can no longer use forbidden ingredients to pay customization costs
- Preserve ability charges across customization operations
- Clear stale ability and accuracy caches when traits change
- Survive grammar resolver failures during name regeneration

### Changed

- Repositioned Unique Fabrication on the research tree

## [1.0.3] - 2026-04-29

### Fixed

- Surface accurate bails for haul-phase placement edge cases
- Track placed ingredients via `placedAction` callback

## [1.0.2] - 2026-04-28

### Added

- Minimum weapon quality threshold gate for customization

### Fixed

- Customization now aborts cleanly when placed ingredients are lost mid-job
- Ingredient stacks that fail to reserve mid-job are now skipped instead of stalling
- Unreachable materials are now reported as availability failures
- Customization job failures are now surfaced to the player
- When the weapon is lost simultaneously with another failure, the weapon-loss message takes priority

## [1.0.1] - 2026-04-21

### Added

- Setting to disable trait count limit
- Search bar in customize dialog traits tab
- Settings for recipe base cost and ground menu toggles

### Fixed

- Texture variant grid now scrolls when overflowing the tab area

## [1.0.0] - 2026-04-15

### Added

- Customize unique weapons at workbenches — add, remove, and swap traits
- Three customization entry points: equipped, inventory, and ground items
- Weapon gizmo for ground-item customization
- Asymmetric cost pipeline with tech-level fallback and data-driven trait cost rules
- Negative trait economics and thematic cost rules
- Global cost multiplier setting and configurable refund rate
- Research toggle and settings to bypass workbench tech-level and crafting research requirements
- Mod settings panel with sections and smart controls
- Multi-palette color picker with Ideology DLC support
- Relic Ideology color overlay and stacking tooltips
- Relic weapon name locking in customization dialog
- Support for unique weapons without a base weapon variant
- Full localization support — all UI strings extracted into keyed files

[1.9.0]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.9.0
[1.8.0]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.8.0
[1.7.2]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.7.2
[1.7.1]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.7.1
[1.7.0]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.7.0
[1.6.0]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.6.0
[1.5.2]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.5.2
[1.5.1]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.5.1
[1.5.0]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.5.0
[1.4.2]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.4.2
[1.4.1]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.4.1
[1.4.0]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.4.0
[1.3.0]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.3.0
[1.2.2]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.2.2
[1.2.1]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.2.1
[1.2.0]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.2.0
[1.1.0]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.1.0
[1.0.4]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.0.4
[1.0.3]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.0.3
[1.0.2]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.0.2
[1.0.1]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.0.1
[1.0.0]: https://github.com/sam-hunt/UniqueWeaponsUnbound/releases/tag/v1.0.0
