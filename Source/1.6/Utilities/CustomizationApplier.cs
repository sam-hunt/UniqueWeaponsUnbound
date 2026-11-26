using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace UniqueWeaponsUnbound
{
    // The weapon-mutation half of a customization: what each op of a
    // CustomizationSpec does to the weapon Thing, with nothing about who is
    // doing it or what it costs. Two hosts drive it:
    //
    //   JobDriver_CustomizeWeapon - one op per work cycle, paying each op's
    //     cost and crediting its refund around the call.
    //   ApplyInstantly (below)    - the dev god-mode edit: every op at once,
    //     free, no pawn.
    //
    // Both go through ApplyOp and FinalizeWeapon, so the instant path cannot drift
    // from what a real job produces. Anything a host needs at a precise point
    // inside an op arrives as a callback rather than a second copy of the
    // sequencing.
    public static class CustomizationApplier
    {
        // Applies one op to the weapon and returns the live weapon Thing,
        // which is a different instance when the op crossed the 0<->1 trait
        // boundary and converted the def (base<->unique).
        //
        // onConverted fires right after the replacement weapon spawns and
        // before anything else touches it, so a host that tracks the weapon
        // (job target, reservations, selection) is already pointing at the
        // live Thing if a later step of the same op throws. onTraitRemoved
        // fires between a trait removal and the conversion it may trigger,
        // which is where the job credits the refund: a removal that then
        // fails to convert has still earned it.
        public static Thing ApplyOp(
            Thing weapon, CustomizationOp op, int? finalTextureIndex,
            bool allowDefConversion, Action<Thing> onConverted,
            Action onTraitRemoved = null)
        {
            switch (op.type)
            {
                case OpType.RemoveTrait:
                    WeaponModificationUtility.RemoveTrait(weapon, op.trait);
                    onTraitRemoved?.Invoke();

                    // If removing the last trait, convert unique→base atomically
                    CompUniqueWeapon removeComp = weapon.TryGetComp<CompUniqueWeapon>();
                    if (removeComp?.TraitsListForReading.Count == 0 && allowDefConversion)
                    {
                        ThingDef baseDef = WeaponRegistry.GetBaseVariant(weapon.def);
                        if (baseDef != null)
                            weapon = ConvertInPlace(weapon, baseDef, finalTextureIndex, onConverted);
                    }
                    break;

                case OpType.ApplyCosmetics:
                    ApplyNameAndTexture(weapon, op);
                    break;

                case OpType.AddTrait:
                    // If weapon is currently base, convert base→unique first
                    if (!WeaponRegistry.IsUniqueWeapon(weapon.def) && allowDefConversion)
                    {
                        ThingDef uniqueDef = WeaponRegistry.GetUniqueVariant(weapon.def);
                        if (uniqueDef != null)
                            weapon = ConvertInPlace(weapon, uniqueDef, finalTextureIndex, onConverted);
                    }

                    WeaponModificationUtility.AddTrait(weapon, op.trait);

                    // Apply bundled cosmetics (merged from a cosmetics op that
                    // would have been a no-op when the weapon was in base state)
                    ApplyNameAndTexture(weapon, op);
                    break;
            }

            // Apply color change if this op carries one
            if (weapon.TryGetComp<CompUniqueWeapon>() != null)
            {
                if (op.clearColor)
                    WeaponModificationUtility.SetColor(weapon, null);
                else if (op.colorToApply != null)
                    WeaponModificationUtility.SetColor(weapon, op.colorToApply);
            }

            return weapon;
        }

        // Name and texture ride on a cosmetics op, or on the first AddTrait
        // op when the weapon had to become unique first. Both need the unique
        // comp, so a weapon still in base state takes neither.
        private static void ApplyNameAndTexture(Thing weapon, CustomizationOp op)
        {
            if (weapon.TryGetComp<CompUniqueWeapon>() == null)
                return;
            if (op.nameToApply != null)
                WeaponModificationUtility.SetName(weapon, op.nameToApply);
            if (op.textureIndexToApply.HasValue)
                WeaponModificationUtility.SetTextureIndex(weapon, op.textureIndexToApply.Value);
        }

        // Converts a spawned weapon to a different ThingDef in place
        // (base↔unique): destroys it, spawns the replacement on the same
        // cell, tells the host, and returns the replacement.
        private static Thing ConvertInPlace(
            Thing weapon, ThingDef targetDef, int? finalTextureIndex, Action<Thing> onConverted)
        {
            Thing newWeapon = WeaponDefConversion.ConvertWeaponDef(weapon, targetDef);
            IntVec3 pos = weapon.Position;
            Map map = weapon.Map;

            // Transfer relic status and authored art BEFORE destroying the old
            // weapon: relic transfer keeps Thing.Destroy() from firing
            // Notify_ThingLost on the precept, and art transfer hands off the
            // TaleReference before PostDestroy would tear it down.
            WeaponDefConversion.TransferRelicStatus(weapon, newWeapon);
            WeaponDefConversion.TransferArt(weapon, newWeapon);

            if (!weapon.Destroyed)
                weapon.Destroy();

            // Apply desired texture on base→unique so it doesn't flash a random variant
            if (WeaponRegistry.IsUniqueWeapon(targetDef) && finalTextureIndex.HasValue)
                WeaponModificationUtility.SetTextureIndex(newWeapon, finalTextureIndex.Value);

            GenSpawn.Spawn(newWeapon, pos, map);
            onConverted?.Invoke(newWeapon);
            return newWeapon;
        }

        // Post-op cleanup once every op has been applied. Each step is
        // isolated: by now the weapon is already traited (and, in a job, the
        // ingredients are consumed), so a failure here must not undo or
        // abort anything. It raises a soft message naming what specifically
        // didn't stick and carries on. label is a factory because it is only
        // needed on those failure paths.
        public static void FinalizeWeapon(Thing weapon, ColorDef finalColor, Func<string> label)
        {
            // Final Setup call for ability prop wiring. Routed through the
            // utility so cosmetics-only customizations don't free-reload
            // unchanged ability traits — vanilla Setup() forces
            // RemainingCharges = MaxCharges on every ability trait it sees.
            try
            {
                EquippableAbilityUtility.SyncToTraits(weapon);
            }
            catch (Exception ex)
            {
                string weaponLabel = label();
                Log.Error("[Unique Weapons Unbound] Ability sync failed during finalize on "
                    + weaponLabel + ": " + ex);
                Messages.Message(
                    "UWU_FinalizeAbilitySyncFailed".Translate(weaponLabel).CapitalizeFirst(),
                    weapon, MessageTypeDefOf.NegativeEvent, historical: false);
            }

            // Apply final color after Setup() to ensure it sticks
            try
            {
                CompUniqueWeapon uniqueComp = weapon.TryGetComp<CompUniqueWeapon>();
                if (finalColor != null && uniqueComp != null)
                    WeaponModificationUtility.SetColor(weapon, finalColor);
            }
            catch (Exception ex)
            {
                string weaponLabel = label();
                Log.Error("[Unique Weapons Unbound] Final color application failed on "
                    + weaponLabel + ": " + ex);
                Messages.Message(
                    "UWU_FinalizeColorFailed".Translate(weaponLabel).CapitalizeFirst(),
                    weapon, MessageTypeDefOf.NegativeEvent, historical: false);
            }

            // Refresh VEF / Alpha Armoury's trait-driven graphic override now the
            // trait list (and color-one) are final. VEF only recomputes on
            // equip/load, so without this a freshly added attachment texture
            // wouldn't show — and a removed one wouldn't clear — until the next
            // equip/drop. Self-guarding and self-catching: a no-op when VEF is
            // absent, and a soft cosmetic catch-up that self-heals on next equip
            // even if it fails, so no player-facing message.
            VEFWeaponTraitGraphicsIntegration.RefreshTraitGraphic(weapon);
        }

        // The dev god-mode edit: applies a whole spec to a spawned weapon on
        // the spot. No pawn, no workbench, no work, and nothing is paid or
        // refunded; the spec's cost fields are ignored. Def conversion is
        // always allowed, whatever the allowDefConversion setting says.
        // Returns the live weapon, a different Thing after a conversion.
        //
        // A conversion spawns a fresh Thing, so the old one's selection and
        // forbidden flag are carried over by hand (both sampled up front: a
        // spec can convert twice, unique→base then base→unique).
        //
        // A customization job already under way on this weapon is cancelled,
        // whatever phase it is in: its spec was built against the weapon as
        // it was, and applying those ops on top of this edit would add traits
        // twice or remove ones no longer there. The cancel runs after the
        // edit rather than before so the job's own interruption cleanup sees
        // the live weapon: each conversion retargets the job first, and the
        // interrupt then queues the usual walk-back-and-re-equip against a
        // Thing that still exists. It is in a finally so a throw part-way
        // through the edit still cancels the job. The dialog that calls this
        // holds the game paused, so no tick runs in between.
        //
        // Throws whatever an op throws; the weapon is then part-edited and
        // the caller reports it.
        public static Thing ApplyInstantly(Thing weapon, CustomizationSpec spec)
        {
            bool wasSelected = Find.Selector.IsSelected(weapon);
            bool wasForbidden = weapon.TryGetComp<CompForbiddable>()?.Forbidden == true;
            List<JobDriver_CustomizeWeapon> jobs = JobDriver_CustomizeWeapon.ActiveOn(weapon);

            Thing live = weapon;
            try
            {
                foreach (CustomizationOp op in spec.operations)
                {
                    ApplyOp(live, op, spec.finalTextureIndex, allowDefConversion: true,
                        onConverted: converted =>
                        {
                            live = converted;
                            if (wasForbidden)
                                converted.SetForbidden(true, warnOnFail: false);
                            if (wasSelected)
                                Find.Selector.Select(converted,
                                    playSound: false, forceDesignatorDeselect: false);
                            foreach (JobDriver_CustomizeWeapon driver in jobs)
                                driver.RetargetWeapon(converted);
                        });
                }

                FinalizeWeapon(live, spec.finalColor, () => live.LabelShort);
            }
            finally
            {
                // Contained per job: a throw here would otherwise replace
                // the op exception already on its way to the caller.
                foreach (JobDriver_CustomizeWeapon driver in jobs)
                {
                    try
                    {
                        driver.InterruptForInstantEdit();
                    }
                    catch (Exception ex)
                    {
                        Log.Error("[Unique Weapons Unbound] Could not cancel the customization "
                            + "job running on a god-mode edited weapon: " + ex);
                    }
                }
            }

            return live;
        }
    }
}
