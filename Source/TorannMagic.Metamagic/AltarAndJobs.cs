using System.Collections.Generic;
using AbilityUser;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace TorannMagic.Metamagic
{
    public sealed class Building_AltarOfAspects : Building
    {
        public override string GetInspectString()
        {
            string baseStr = base.GetInspectString();
            var lib = GameComponent_MetamagicLibrary.Current;
            if (lib == null) return baseStr;
            string line = "TM_MM_Inspect_LibrarySummary".Translate(lib.TotalCount, lib.EquippedCount, lib.FreeCount);
            return string.IsNullOrEmpty(baseStr) ? line : baseStr + "\n" + line;
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (var opt in base.GetFloatMenuOptions(selPawn)) yield return opt;
            if (selPawn == null || !selPawn.IsColonistPlayerControlled || selPawn.Dead || selPawn.Downed) yield break;

            if (!selPawn.CanReserveAndReach(this, PathEndMode.InteractionCell, Danger.Deadly))
            {
                yield return new FloatMenuOption("CannotReach".Translate(), null);
                yield break;
            }

            if (MetamagicAbilityHelper.HasAnyAbilities(selPawn))
            {
                yield return new FloatMenuOption(
                    "TM_MM_FloatMenu_Attune".Translate(LabelShort),
                    () => DispatchAttune(selPawn, this));
            }
            else
            {
                yield return new FloatMenuOption(
                    "TM_MM_FloatMenu_NoAbilities".Translate(selPawn.LabelShortCap),
                    null);
            }

            Thing unknown = FindReachableUnknownAspect(selPawn, Map);
            if (unknown != null)
            {
                yield return new FloatMenuOption(
                    "TM_MM_FloatMenu_Decipher".Translate(LabelShort),
                    () => DispatchDecipher(selPawn, this, unknown));
            }
            else
            {
                yield return new FloatMenuOption(
                    "TM_MM_FloatMenu_NoUnknownAspect".Translate(),
                    null);
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (var g in base.GetGizmos()) yield return g;

            yield return new Command_Action
            {
                defaultLabel = "TM_MM_Gizmo_LibraryLabel".Translate(),
                defaultDesc = "TM_MM_Gizmo_LibraryDesc".Translate(),
                icon = def.uiIcon,
                action = () => Find.WindowStack.Add(new Dialog_AltarOfAspects(null, this))
            };

            if (Spawned && Map != null)
            {
                Thing unknown = FindAnyUnknownAspect(Map);
                var cmd = new Command_Action
                {
                    defaultLabel = "TM_MM_Gizmo_DecipherLabel".Translate(),
                    defaultDesc = "TM_MM_Gizmo_DecipherDesc".Translate(),
                    icon = MetamagicDefOf.TM_MM_UnknownAspect?.uiIcon ?? def.uiIcon,
                    action = () =>
                    {
                        Pawn worker = FindNearestAvailableColonist();
                        if (worker == null)
                        {
                            Messages.Message("TM_MM_NoColonistAvailable".Translate(), this, MessageTypeDefOf.RejectInput, false);
                            return;
                        }
                        Thing reachable = FindReachableUnknownAspect(worker, Map);
                        if (reachable == null)
                        {
                            Messages.Message("TM_MM_FloatMenu_NoUnknownAspect".Translate(), this, MessageTypeDefOf.RejectInput, false);
                            return;
                        }
                        DispatchDecipher(worker, this, reachable);
                    }
                };
                if (unknown == null)
                {
                    cmd.Disable("TM_MM_FloatMenu_NoUnknownAspect".Translate());
                }
                yield return cmd;
            }
        }

        public static void DispatchAttune(Pawn pawn, Building_AltarOfAspects altar)
        {
            MetamagicDefOf.EnsureResolved();
            if (pawn == null || altar == null || MetamagicDefOf.TM_MM_UseAltar == null) return;
            var job = JobMaker.MakeJob(MetamagicDefOf.TM_MM_UseAltar, altar);
            pawn.jobs?.TryTakeOrderedJob(job, JobTag.Misc);
        }

        public static void DispatchDecipher(Pawn pawn, Building_AltarOfAspects altar, Thing unknownAspect)
        {
            MetamagicDefOf.EnsureResolved();
            if (pawn == null || altar == null || unknownAspect == null || MetamagicDefOf.TM_MM_DecipherAspect == null) return;
            var job = JobMaker.MakeJob(MetamagicDefOf.TM_MM_DecipherAspect, altar, unknownAspect);
            job.count = 1;
            pawn.jobs?.TryTakeOrderedJob(job, JobTag.Misc);
        }

        public static Thing FindAnyUnknownAspect(Map map)
        {
            MetamagicDefOf.EnsureResolved();
            if (map == null || MetamagicDefOf.TM_MM_UnknownAspect == null) return null;
            var list = map.listerThings.ThingsOfDef(MetamagicDefOf.TM_MM_UnknownAspect);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && !list[i].Destroyed && list[i].Spawned) return list[i];
            }
            return null;
        }

        public static int CountUnknownAspects(Map map)
        {
            MetamagicDefOf.EnsureResolved();
            if (map == null || MetamagicDefOf.TM_MM_UnknownAspect == null) return 0;
            var list = map.listerThings.ThingsOfDef(MetamagicDefOf.TM_MM_UnknownAspect);
            int total = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && !list[i].Destroyed && list[i].Spawned) total += list[i].stackCount;
            }
            return total;
        }

        public static Thing FindReachableUnknownAspect(Pawn pawn, Map map)
        {
            MetamagicDefOf.EnsureResolved();
            if (pawn == null || map == null || MetamagicDefOf.TM_MM_UnknownAspect == null) return null;
            return GenClosest.ClosestThingReachable(
                pawn.Position,
                map,
                ThingRequest.ForDef(MetamagicDefOf.TM_MM_UnknownAspect),
                PathEndMode.ClosestTouch,
                TraverseParms.For(pawn),
                9999f,
                t => !t.IsForbidden(pawn) && pawn.CanReserve(t));
        }

        private Pawn FindNearestAvailableColonist()
        {
            var colonists = Map.mapPawns.FreeColonistsSpawned;
            Pawn best = null;
            int bestDist = int.MaxValue;
            for (int i = 0; i < colonists.Count; i++)
            {
                Pawn c = colonists[i];
                if (c.Dead || c.Downed || c.Drafted || c.InMentalState) continue;
                if (!c.CanReserveAndReach(this, PathEndMode.InteractionCell, Danger.Some)) continue;
                if (FindReachableUnknownAspect(c, Map) == null) continue;
                int dist = c.Position.DistanceToSquared(Position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = c;
                }
            }
            return best;
        }
    }

    public sealed class JobDriver_UseAltarOfAspects : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
            => pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
            var openUi = ToilMaker.MakeToil("OpenAltarOfAspects");
            openUi.initAction = () =>
            {
                var altar = TargetThingA as Building_AltarOfAspects;
                if (altar != null && pawn.Spawned)
                {
                    Find.WindowStack.Add(new Dialog_AltarOfAspects(pawn, altar));
                }
            };
            openUi.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return openUi;
        }
    }

    public sealed class JobDriver_DecipherAspect : JobDriver
    {
        private const int DefaultStudyTicks = 1800;
        private int workTicksDone;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref workTicksDone, "workTicksDone", 0);
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed)
                && pawn.Reserve(TargetB, job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);

            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(TargetIndex.B);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B, putRemainderInQueue: false, subtractNumTakenFromJobCount: true);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);

            var study = ToilMaker.MakeToil("DecipherUnknownAspect");
            study.initAction = () =>
            {
                pawn.pather?.StopDead();
                pawn.rotationTracker?.FaceTarget(TargetA);
            };
            study.tickIntervalAction = delta =>
            {
                pawn.rotationTracker?.FaceTarget(TargetA);
                float speed = pawn.GetStatValue(StatDefOf.ResearchSpeed);
                if (speed < 0.25f) speed = 0.25f;
                workTicksDone += Mathf.Max(1, Mathf.RoundToInt(delta * speed));

                if (pawn.IsHashIntervalTick(12, delta) && TargetThingA?.Map != null)
                {
                    FleckMaker.ThrowDustPuff(TargetThingA.DrawPos, TargetThingA.Map, 0.45f);
                }

                if (workTicksDone >= DefaultStudyTicks)
                {
                    ReadyForNextToil();
                }
            };
            study.defaultCompleteMode = ToilCompleteMode.Never;
            study.WithProgressBar(TargetIndex.A, () => Mathf.Clamp01((float)workTicksDone / DefaultStudyTicks));
            study.AddFinishAction(() =>
            {
                if (workTicksDone < DefaultStudyTicks) return;

                Thing carried = pawn.carryTracker?.CarriedThing;
                if (carried == null || carried.Destroyed || carried.def != MetamagicDefOf.TM_MM_UnknownAspect) return;

                var lib = GameComponent_MetamagicLibrary.Current;
                if (lib == null) return;
                var rolled = lib.RollRandomAspect();
                if (rolled == null)
                {
                    Messages.Message("TM_MM_DecipherFailedNoDefs".Translate(), TargetThingA, MessageTypeDefOf.RejectInput, false);
                    return;
                }

                // Consume exactly one item only upon successful completion.
                if (carried.stackCount > 1) carried.SplitOff(1).Destroy(DestroyMode.Vanish);
                else carried.Destroy(DestroyMode.Vanish);

                AspectRarity rolledRarity = lib.RollRandomRarity();
                AspectInstance unlocked = lib.UnlockAspect(rolled, rolledRarity);
                string classLabel = MetamagicAspectDef.ClassLabel(rolled.aspectClass);
                string rarityLabel = MetamagicAspectDef.RarityLabel(unlocked.Rarity);
                string stats = unlocked.BuildStatSummary();
                MetamagicDecipherVfx.Play(pawn, TargetThingA, unlocked);
                Find.LetterStack.ReceiveLetter(
                    "TM_MM_DecipheredTitle".Translate() + ": " + rarityLabel,
                    "TM_MM_DecipheredBody".Translate(pawn.LabelShortCap, unlocked.DisplayLabel, classLabel, stats, rarityLabel),
                    LetterDefOf.PositiveEvent,
                    TargetThingA);
                Messages.Message(
                    "TM_MM_DecipheredMessage".Translate(pawn.LabelShortCap, unlocked.DisplayLabel, classLabel, rarityLabel),
                    TargetThingA,
                    MessageTypeDefOf.PositiveEvent);
            });
            yield return study;
        }
    }

    public static class MetamagicAbilityHelper
    {
        public readonly struct PawnSkillEntry
        {
            public readonly string DefName;
            public readonly string Label;
            public readonly Texture2D Icon;
            public readonly bool IsMagic;
            public readonly float ResourceCost;
            public readonly float WarmupSeconds;
            public readonly float CooldownSeconds;
            public readonly float Range;
            public readonly float Radius;

            public PawnSkillEntry(string defName, string label, Texture2D icon, bool isMagic,
                float resourceCost, float warmupSeconds, float cooldownSeconds, float range, float radius)
            {
                DefName = defName;
                Label = label;
                Icon = icon;
                IsMagic = isMagic;
                ResourceCost = resourceCost;
                WarmupSeconds = warmupSeconds;
                CooldownSeconds = cooldownSeconds;
                Range = range;
                Radius = radius;
            }
        }

        public static bool HasAnyAbilities(Pawn pawn)
        {
            if (pawn?.AllComps == null) return false;
            var comps = pawn.AllComps;
            for (int i = 0; i < comps.Count; i++)
            {
                if (comps[i] is CompAbilityUser user && user.AbilityData?.Powers is { Count: > 0 } powers)
                {
                    for (int j = 0; j < powers.Count; j++)
                    {
                        if (powers[j]?.Def is TMAbilityDef) return true;
                    }
                }
            }
            return false;
        }

        public static List<PawnSkillEntry> CollectSkills(Pawn pawn)
        {
            var result = new List<PawnSkillEntry>();
            if (pawn?.AllComps == null) return result;
            var seen = new HashSet<string>(System.StringComparer.Ordinal);
            var comps = pawn.AllComps;
            for (int i = 0; i < comps.Count; i++)
            {
                if (comps[i] is not CompAbilityUser user) continue;
                var powers = user.AbilityData?.Powers;
                if (powers == null) continue;
                bool isMagic = user is CompAbilityUserMagic;
                for (int j = 0; j < powers.Count; j++)
                {
                    var pa = powers[j];
                    if (pa?.Def is not TMAbilityDef def) continue;
                    if (string.IsNullOrEmpty(def.defName) || !seen.Add(def.defName)) continue;
                    float cost = isMagic ? def.manaCost : def.staminaCost;
                    float warmup = def.MainVerb?.warmupTime ?? 0f;
                    float cd = def.MainVerb?.SecondsToRecharge ?? 0f;
                    float range = def.MainVerb?.range ?? 0f;
                    float radius = def.MainVerb?.TargetAoEProperties?.range
                        ?? def.MainVerb?.defaultProjectile?.projectile?.explosionRadius
                        ?? 0f;
                    result.Add(new PawnSkillEntry(
                        def.defName,
                        def.LabelCap.ToString(),
                        def.uiIcon,
                        isMagic,
                        cost,
                        warmup,
                        cd,
                        range,
                        radius));
                }
            }
            result.Sort((a, b) => string.Compare(a.Label, b.Label, System.StringComparison.OrdinalIgnoreCase));
            return result;
        }
    }
}
