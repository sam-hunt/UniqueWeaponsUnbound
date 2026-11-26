using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace UniqueWeaponsUnbound
{
    // Work phase: ledger reads/writes against placedIngredients (populated
    // by the Haul phase) and the refundLedger float credits, around the
    // per-op mutation of the weapon Thing. Pays each op's cost from the
    // ledger, then hands the trait/cosmetics/color change (and the
    // base<->unique conversion when the trait count crosses the 0<->1
    // boundary) to CustomizationApplier. A throw inside an op bails the
    // whole job rather than continuing onto the next op (which could blow
    // trait limits or depend on a refund credit that never materialised).
    public partial class JobDriver_CustomizeWeapon
    {
        // Consumes resources from the tracked placedIngredients list rather
        // than scanning nearby cells. Mirrors vanilla's pattern of consuming
        // from job.placedThings. Destroyed stacks are removed from the list.
        private bool ConsumeFromPlacedIngredients(List<ThingDefCountClass> costs)
        {
            foreach (ThingDefCountClass cost in costs)
            {
                int remaining = cost.count;
                for (int i = placedIngredients.Count - 1; i >= 0 && remaining > 0; i--)
                {
                    Thing stack = placedIngredients[i];
                    if (stack.Destroyed || !stack.Spawned || stack.def != cost.thingDef)
                        continue;

                    int take = Mathf.Min(remaining, stack.stackCount);
                    remaining -= take;

                    if (take >= stack.stackCount)
                    {
                        stack.Destroy();
                        placedIngredients.RemoveAt(i);
                    }
                    else
                    {
                        stack.SplitOff(take).Destroy();
                    }
                }

                if (remaining > 0)
                {
                    Log.Warning($"[Unique Weapons Unbound] Could not consume all " +
                        $"{cost.thingDef.LabelCap} from placed ingredients: " +
                        $"needed {cost.count}, short by {remaining}.");
                    return false;
                }
            }
            return true;
        }

        // Returns the total reservable count of thingDef across all currently
        // placed ingredient stacks, ignoring destroyed/despawned ones.
        private int CountInPlaced(ThingDef thingDef)
        {
            int available = 0;
            for (int i = 0; i < placedIngredients.Count; i++)
            {
                Thing stack = placedIngredients[i];
                if (stack.Destroyed || !stack.Spawned || stack.def != thingDef)
                    continue;
                available += stack.stackCount;
            }
            return available;
        }

        // Returns true if an op's cost could currently be paid from the refund
        // ledger plus placed ingredients, without committing any state. Used as
        // a pre-flight check before starting an op's work cycle so the pawn
        // doesn't waste 1000 ticks of work on an op we already know will abort.
        private bool CanAffordOpCost(List<ThingDefCountClass> opCost)
        {
            if (opCost == null || opCost.Count == 0)
                return true;

            foreach (ThingDefCountClass cost in opCost)
            {
                int remaining = cost.count;
                if (refundLedger.TryGetValue(cost.thingDef, out float credit) && credit > 0f)
                    remaining -= Mathf.Min(remaining, Mathf.FloorToInt(credit));
                if (remaining > 0 && CountInPlaced(cost.thingDef) < remaining)
                    return false;
            }
            return true;
        }

        // Pays an op's cost: debits the refund ledger first, then consumes the
        // remainder from placed ingredient stacks at the workbench. Pre-checks
        // availability and only commits if the cost can be fully paid, so a
        // shortfall (e.g. ingredients destroyed by
        // fire/explosion/deterioration) leaves the ledger and the weapon
        // untouched. Returns false on shortfall — caller should notify the
        // player and abort the job.
        private bool TryConsumeOpCost(List<ThingDefCountClass> opCost)
        {
            if (opCost == null || opCost.Count == 0)
                return true;

            // First pass: compute what we'd take from the ledger and from placed
            // ingredients, without committing.
            var fromPlaced = new List<ThingDefCountClass>();
            var pendingDebit = new Dictionary<ThingDef, int>();
            foreach (ThingDefCountClass cost in opCost)
            {
                int remaining = cost.count;
                if (refundLedger.TryGetValue(cost.thingDef, out float credit) && credit > 0f)
                {
                    int debit = Mathf.Min(remaining, Mathf.FloorToInt(credit));
                    if (debit > 0)
                    {
                        pendingDebit[cost.thingDef] = debit;
                        remaining -= debit;
                    }
                }
                if (remaining > 0)
                    fromPlaced.Add(new ThingDefCountClass(cost.thingDef, remaining));
            }

            // Verify the placed-ingredient remainder can be satisfied before
            // mutating any state.
            foreach (ThingDefCountClass need in fromPlaced)
            {
                if (CountInPlaced(need.thingDef) < need.count)
                    return false;
            }

            // Commit ledger debits and ingredient consumption.
            foreach (KeyValuePair<ThingDef, int> kv in pendingDebit)
                refundLedger[kv.Key] -= kv.Value;
            if (fromPlaced.Count > 0)
                ConsumeFromPlacedIngredients(fromPlaced);
            return true;
        }

        private void ApplyOperation(CustomizationOp op)
        {
            try
            {
                ApplyOperationInner(op);
            }
            catch (Exception ex)
            {
                // The weapon may be in a partial state — e.g. cost paid but
                // trait not yet added, or trait added but ability comp not
                // wired. Continuing would compound the damage: a failed remove
                // leaves the trait in place (and no refund credit to the
                // ledger), so a subsequent add could push the count past the
                // trait limit and/or run short on materials the refund was
                // funding. Bail here; placed ingredients consumed by
                // TryConsumeOpCost prior to the throw are not recovered.
                RecordOpFailureBail(op, ex);
                EndJobWith(JobCondition.Incompletable);
            }
        }

        // Records a structured log line plus a translated, op-type-specific
        // bail message for an unexpected throw inside ApplyOperation. The log
        // names the op index, op type, trait defName, and weapon defName so
        // post-mortem triage doesn't have to reconstruct the failing op from
        // the surrounding toil context. The bail message is routed through the
        // first-set-wins SetBailMessage channel so a cascade failure can't
        // overwrite the original cause.
        private void RecordOpFailureBail(CustomizationOp op, Exception ex)
        {
            string opDescr;
            string bailMessageText;
            switch (op.type)
            {
                case OpType.AddTrait:
                    opDescr = "adding trait " + (op.trait?.defName ?? "(null)");
                    bailMessageText = "UWU_BailOpAddTraitFailed".Translate(
                        WeaponLabel, op.trait?.label ?? "");
                    break;
                case OpType.RemoveTrait:
                    opDescr = "removing trait " + (op.trait?.defName ?? "(null)");
                    bailMessageText = "UWU_BailOpRemoveTraitFailed".Translate(
                        WeaponLabel, op.trait?.label ?? "");
                    break;
                case OpType.ApplyCosmetics:
                    opDescr = "applying cosmetics";
                    bailMessageText = "UWU_BailOpCosmeticsFailed".Translate(WeaponLabel);
                    break;
                default:
                    opDescr = "op type " + op.type;
                    bailMessageText = "UWU_BailUnexpected".Translate(WeaponLabel);
                    break;
            }

            int totalOps = spec?.operations?.Count ?? -1;
            string weaponDefName = weapon?.def?.defName
                ?? job?.GetTarget(WeaponIndex).Thing?.def?.defName
                ?? "(null)";
            Log.Error("[Unique Weapons Unbound] Customization aborted while " + opDescr
                + " on " + WeaponLabel + " [" + weaponDefName + "] "
                + "(op " + (currentOpIndex + 1) + "/" + totalOps + "): " + ex);
            SetBailMessage(bailMessageText);
        }

        private void ApplyOperationInner(CustomizationOp op)
        {
            // Pay the cost first, before any mutation (def conversion, trait
            // add or removal) can leave a partial state: placed ingredients
            // may have been destroyed since the precheck (fire, explosion,
            // deterioration). Negative-trait removals carry a cost just as
            // additions do; cosmetics ops carry none.
            if (op.type != OpType.ApplyCosmetics && !TryConsumeOpCost(op.cost))
            {
                RecordShortfallBail(op.trait);
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            // The mutation itself is shared with the dev god-mode edit; see
            // CustomizationApplier. This job's parts arrive as the two
            // callbacks.
            CustomizationApplier.ApplyOp(
                weapon, op, spec.finalTextureIndex, UWU_Mod.Settings.allowDefConversion,
                onConverted: AdoptConvertedWeapon,
                onTraitRemoved: () => CreditRefund(op));
        }

        // Credits a removal's refund to the virtual ledger atomically with the
        // removal. Raw costs are stored on the op; apply CostMultiplier and
        // RefundRate here as float to defer rounding until resources are
        // actually spawned or consumed.
        private void CreditRefund(CustomizationOp op)
        {
            if (op.refund == null)
                return;
            foreach (ThingDefCountClass refund in op.refund)
            {
                float credit = refund.count
                    * TraitCostUtility.CostMultiplier
                    * TraitCostUtility.RefundRate;
                if (refundLedger.ContainsKey(refund.thingDef))
                    refundLedger[refund.thingDef] += credit;
                else
                    refundLedger[refund.thingDef] = credit;
            }
        }

        // Takes over the replacement weapon a base↔unique conversion just
        // spawned in place of the old one: moves the reservations across and
        // repoints the driver at it.
        private void AdoptConvertedWeapon(Thing newWeapon)
        {
            pawn.Reserve(newWeapon, job);
            pawn.Map.physicalInteractionReservationManager.Reserve(pawn, job, newWeapon);
            weapon = newWeapon;
            // Keep the job target in sync with the live weapon: a save taken
            // after a conversion must not scribe targetB as a destroyed ref.
            job.SetTarget(WeaponIndex, newWeapon);
        }

        // --- Dev god-mode edit (CustomizationApplier.ApplyInstantly) ---

        // Every customization job currently running against this weapon,
        // from the walk to a ground weapon through to the work loop. Queued
        // jobs are left out, ours and the Equip/TakeInventory a previous
        // interruption queued alike: they hold no spec to go stale, and if
        // the edit converts the def they find their target destroyed when
        // they start and end there (a queued customization reports the
        // weapon as lost). Accepted for a dev-only edit.
        internal static List<JobDriver_CustomizeWeapon> ActiveOn(Thing weapon)
        {
            var result = new List<JobDriver_CustomizeWeapon>();
            Map map = weapon.MapHeld;
            if (map == null)
                return result;

            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (pawns[i].jobs?.curDriver is JobDriver_CustomizeWeapon driver
                    && driver.job?.GetTarget(WeaponIndex).Thing == weapon)
                {
                    result.Add(driver);
                }
            }
            return result;
        }

        // A god-mode edit replaced the weapon Thing under this job. Follow it
        // so the interruption that comes next cleans up against the live
        // weapon. The field stays null before the acquire toil has set it, as
        // everywhere else in the driver.
        internal void RetargetWeapon(Thing newWeapon)
        {
            if (weapon != null)
                weapon = newWeapon;
            job.SetTarget(WeaponIndex, newWeapon);
        }

        // Cancels this job because a god-mode edit changed the weapon under
        // it. An ordinary forced interruption, so the finish action runs as
        // for a draft or a cancel: carried ingredients are dropped, refunds
        // already earned are spawned, and the weapon's return is queued.
        internal void InterruptForInstantEdit()
        {
            if (pawn.jobs?.curDriver == this)
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }
    }
}
