using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace TorannMagic.Metamagic
{
    public sealed class AspectInstance : IExposable
    {
        public string instanceId;
        public string aspectDefName;
        public AspectRarity rarity = AspectRarity.Common;
        public bool hasRolledRarity;
        public Pawn assignedPawn;
        public string assignedAbilityDefName;
        public int slotIndex = -1;

        public MetamagicAspectDef Def => string.IsNullOrEmpty(aspectDefName)
            ? null
            : DefDatabase<MetamagicAspectDef>.GetNamedSilentFail(aspectDefName);

        public bool IsEquipped => assignedPawn != null && !assignedPawn.Destroyed && !string.IsNullOrEmpty(assignedAbilityDefName) && slotIndex >= 0;

        public string DisplayLabel => Def?.LabelCap.ToString() ?? "TM_MM_Dialog_UnknownDef".Translate(aspectDefName ?? "?").ToString();
        public Color AccentColor => Def?.AccentColor ?? Color.gray;
        public AspectRarity Rarity => hasRolledRarity ? rarity : (Def?.rarity ?? rarity);
        public Color RarityColor => MetamagicAspectDef.ColorForRarity(Rarity);

        public string BuildStatSummary() => Def?.BuildStatSummary(Rarity) ?? string.Empty;

        public string OwnerSkillLabel()
        {
            if (!IsEquipped) return string.Empty;
            string skillLabel = assignedAbilityDefName;
            var abilityDef = DefDatabase<AbilityDef>.GetNamedSilentFail(assignedAbilityDefName)
                ?? DefDatabase<TMAbilityDef>.GetNamedSilentFail(assignedAbilityDefName) as Def;
            if (abilityDef != null && !string.IsNullOrEmpty(abilityDef.label))
            {
                skillLabel = abilityDef.LabelCap.ToString();
            }
            return "TM_MM_Dialog_EquippedBy".Translate(assignedPawn.LabelShortCap, skillLabel).ToString();
        }

        public void ClearAssignment()
        {
            assignedPawn = null;
            assignedAbilityDefName = null;
            slotIndex = -1;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref instanceId, "instanceId");
            Scribe_Values.Look(ref aspectDefName, "aspectDefName");
            Scribe_Values.Look(ref rarity, "rarity", AspectRarity.Common);
            Scribe_Values.Look(ref hasRolledRarity, "hasRolledRarity", false);
            Scribe_References.Look(ref assignedPawn, "assignedPawn");
            Scribe_Values.Look(ref assignedAbilityDefName, "assignedAbilityDefName");
            Scribe_Values.Look(ref slotIndex, "slotIndex", -1);
        }
    }

    /// <summary>
    /// Immutable aggregated stat modifiers for one (pawn, abilityDefName) pair.
    /// Zero allocations on hot-path combat/cost/timing lookups.
    /// </summary>
    public sealed class ActiveSkillAspects
    {
        public float ManaCostMult = 1f;
        public float StaminaCostMult = 1f;
        public float WarmupMult = 1f;
        public float CooldownMult = 1f;
        public float DamageMult = 1f;
        public float RadiusMult = 1f;
        public float RangeMult = 1f;
        public DamageDef BonusElementDamageDef;
        public float BonusElementDamageFraction = 0f;
        public bool HasElementTint;
        public Color ElementTintColor;
        public AspectInstance ElementSlot;
        public AspectInstance ImpactSlot;
        public AspectInstance AetherSlot;

        public bool HasAnyEffect =>
            !ApproximatelyOne(ManaCostMult) ||
            !ApproximatelyOne(StaminaCostMult) ||
            !ApproximatelyOne(WarmupMult) ||
            !ApproximatelyOne(CooldownMult) ||
            !ApproximatelyOne(DamageMult) ||
            !ApproximatelyOne(RadiusMult) ||
            !ApproximatelyOne(RangeMult) ||
            (BonusElementDamageDef != null && BonusElementDamageFraction > 0.001f);

        private static bool ApproximatelyOne(float v) => v > 0.9999f && v < 1.0001f;

        internal void Accumulate(AspectInstance inst)
        {
            var def = inst?.Def;
            if (def == null) return;
            AspectRarity r = inst.Rarity;
            ManaCostMult *= SafeMult(def.EffectiveManaCostMult(r));
            StaminaCostMult *= SafeMult(def.EffectiveStaminaCostMult(r));
            WarmupMult *= SafeMult(def.EffectiveWarmupMult(r));
            CooldownMult *= SafeMult(def.EffectiveCooldownMult(r));
            DamageMult *= SafeMult(def.EffectiveDamageMult(r));
            RadiusMult *= SafeMult(def.EffectiveRadiusMult(r));
            RangeMult *= SafeMult(def.EffectiveRangeMult(r));
            float elemFrac = def.EffectiveBonusElementFraction(r);
            if (def.bonusElementDamageDef != null && elemFrac > 0.001f)
            {
                BonusElementDamageDef = def.bonusElementDamageDef;
                BonusElementDamageFraction += elemFrac;
            }
            if (def.aspectClass == AspectClass.Element)
            {
                HasElementTint = true;
                ElementTintColor = def.AccentColor;
            }
        }

        private static float SafeMult(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f) return 1f;
            return value;
        }
    }

    public sealed class GameComponent_MetamagicLibrary : GameComponent
    {
        public const int SlotsPerSkill = 3; // 0 = Element, 1 = Impact, 2 = Aether

        private List<AspectInstance> instances = new List<AspectInstance>();
        private int nextInstanceId = 1;

        // Fast zero-alloc runtime cache: pawn.thingIDNumber -> abilityDefName -> ActiveSkillAspects
        private Dictionary<int, Dictionary<string, ActiveSkillAspects>> activeCache =
            new Dictionary<int, Dictionary<string, ActiveSkillAspects>>();
        private bool cacheDirty = true;

        public GameComponent_MetamagicLibrary(Game game) : base()
        {
        }

        public static GameComponent_MetamagicLibrary Current => Verse.Current.Game?.GetComponent<GameComponent_MetamagicLibrary>();

        public IReadOnlyList<AspectInstance> Instances => instances;

        public int TotalCount => instances.Count;

        public int EquippedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < instances.Count; i++)
                {
                    if (instances[i] != null && instances[i].IsEquipped) count++;
                }
                return count;
            }
        }

        public int FreeCount => TotalCount - EquippedCount;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref instances, "instances", LookMode.Deep);
            Scribe_Values.Look(ref nextInstanceId, "nextInstanceId", 1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                instances ??= new List<AspectInstance>();
                SanitizeLoadedInstances();
                cacheDirty = true;
            }
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            SanitizeLoadedInstances();
            cacheDirty = true;
        }

        public AspectInstance UnlockAspect(MetamagicAspectDef def, AspectRarity? rarityOverride = null)
        {
            if (def == null) return null;
            AspectRarity rolledRarity = rarityOverride ?? RollRandomRarity();
            var instance = new AspectInstance
            {
                instanceId = $"MM-{nextInstanceId:D4}",
                aspectDefName = def.defName,
                rarity = rolledRarity,
                hasRolledRarity = true
            };
            nextInstanceId++;
            instances.Add(instance);
            cacheDirty = true;
            return instance;
        }

        public AspectRarity RollRandomRarity() => MetamagicAspectDef.RollRandomRarity();

        public MetamagicAspectDef RollRandomAspect()
        {
            var all = DefDatabase<MetamagicAspectDef>.AllDefsListForReading;
            if (all == null || all.Count == 0) return null;

            float totalWeight = 0f;
            for (int i = 0; i < all.Count; i++)
            {
                float w = all[i].EffectiveRollWeight;
                if (w > 0f) totalWeight += w;
            }
            if (totalWeight <= 0f) return all[Rand.Range(0, all.Count)];

            float roll = Rand.Range(0f, totalWeight);
            float acc = 0f;
            for (int i = 0; i < all.Count; i++)
            {
                float w = all[i].EffectiveRollWeight;
                if (w <= 0f) continue;
                acc += w;
                if (roll <= acc) return all[i];
            }
            return all[all.Count - 1];
        }

        public static bool SlotAcceptsClass(int slotIndex, AspectClass cls) => slotIndex == (int)cls;

        public bool Assign(AspectInstance instance, Pawn pawn, string abilityDefName, int slotIndex)
        {
            if (instance == null || pawn == null || string.IsNullOrEmpty(abilityDefName)) return false;
            if (slotIndex < 0 || slotIndex >= SlotsPerSkill) return false;
            var def = instance.Def;
            if (def == null || !SlotAcceptsClass(slotIndex, def.aspectClass)) return false;

            // Unassign whatever currently occupies the target slot.
            for (int i = 0; i < instances.Count; i++)
            {
                var other = instances[i];
                if (other == null || ReferenceEquals(other, instance)) continue;
                if (other.assignedPawn == pawn && other.assignedAbilityDefName == abilityDefName && other.slotIndex == slotIndex)
                {
                    other.ClearAssignment();
                }
            }

            // Moving this unique instance automatically detaches it from any previous pawn/skill.
            instance.assignedPawn = pawn;
            instance.assignedAbilityDefName = abilityDefName;
            instance.slotIndex = slotIndex;
            cacheDirty = true;
            return true;
        }

        public void Unassign(AspectInstance instance)
        {
            if (instance == null || !instance.IsEquipped) return;
            instance.ClearAssignment();
            cacheDirty = true;
        }

        public void UnassignSlot(Pawn pawn, string abilityDefName, int slotIndex)
        {
            if (pawn == null || string.IsNullOrEmpty(abilityDefName)) return;
            bool changed = false;
            for (int i = 0; i < instances.Count; i++)
            {
                var inst = instances[i];
                if (inst != null && inst.assignedPawn == pawn && inst.assignedAbilityDefName == abilityDefName && inst.slotIndex == slotIndex)
                {
                    inst.ClearAssignment();
                    changed = true;
                }
            }
            if (changed) cacheDirty = true;
        }

        public void ClearPawnAssignments(Pawn pawn)
        {
            if (pawn == null) return;
            bool changed = false;
            for (int i = 0; i < instances.Count; i++)
            {
                if (instances[i] != null && instances[i].assignedPawn == pawn)
                {
                    instances[i].ClearAssignment();
                    changed = true;
                }
            }
            if (changed) cacheDirty = true;
        }

        public AspectInstance GetSlotted(Pawn pawn, string abilityDefName, int slotIndex)
        {
            if (pawn == null || string.IsNullOrEmpty(abilityDefName)) return null;
            for (int i = 0; i < instances.Count; i++)
            {
                var inst = instances[i];
                if (inst != null && inst.assignedPawn == pawn && inst.assignedAbilityDefName == abilityDefName && inst.slotIndex == slotIndex)
                {
                    return inst;
                }
            }
            return null;
        }

        public ActiveSkillAspects GetActive(Pawn pawn, string abilityDefName)
        {
            if (pawn == null || string.IsNullOrEmpty(abilityDefName) || instances.Count == 0) return null;
            if (cacheDirty) RebuildCache();
            if (activeCache.TryGetValue(pawn.thingIDNumber, out var byAbility) &&
                byAbility.TryGetValue(abilityDefName, out var active))
            {
                return active;
            }
            return null;
        }

        public void MarkDirty()
        {
            cacheDirty = true;
        }

        public int CountAbilitiesWithAspects(Pawn pawn)
        {
            if (pawn == null || instances.Count == 0) return 0;
            if (cacheDirty) RebuildCache();
            return activeCache.TryGetValue(pawn.thingIDNumber, out var byAbility) ? byAbility.Count : 0;
        }

        private void SanitizeLoadedInstances()
        {
            instances.RemoveAll(i => i == null || string.IsNullOrEmpty(i.aspectDefName));
            var occupied = new HashSet<(int, string, int)>();
            for (int i = 0; i < instances.Count; i++)
            {
                var inst = instances[i];
                if (string.IsNullOrEmpty(inst.instanceId))
                {
                    inst.instanceId = $"MM-{nextInstanceId:D4}";
                    nextInstanceId++;
                }
                if (!inst.hasRolledRarity)
                {
                    inst.rarity = inst.Def?.rarity ?? AspectRarity.Common;
                    inst.hasRolledRarity = true;
                }
                if (!inst.IsEquipped || inst.assignedPawn.Dead || inst.slotIndex < 0 || inst.slotIndex >= SlotsPerSkill)
                {
                    inst.ClearAssignment();
                    continue;
                }
                var key = (inst.assignedPawn.thingIDNumber, inst.assignedAbilityDefName, inst.slotIndex);
                if (!occupied.Add(key))
                {
                    inst.ClearAssignment();
                }
            }
        }

        private void RebuildCache()
        {
            activeCache.Clear();
            cacheDirty = false;

            for (int i = 0; i < instances.Count; i++)
            {
                var inst = instances[i];
                if (inst == null || !inst.IsEquipped) continue;
                var pawn = inst.assignedPawn;
                if (pawn == null || pawn.Destroyed || pawn.Dead)
                {
                    inst.ClearAssignment();
                    continue;
                }
                var def = inst.Def;
                if (def == null) continue; // Keep dormant if its defining addon was removed.

                if (!activeCache.TryGetValue(pawn.thingIDNumber, out var byAbility))
                {
                    byAbility = new Dictionary<string, ActiveSkillAspects>(StringComparer.Ordinal);
                    activeCache[pawn.thingIDNumber] = byAbility;
                }
                if (!byAbility.TryGetValue(inst.assignedAbilityDefName, out var active))
                {
                    active = new ActiveSkillAspects();
                    byAbility[inst.assignedAbilityDefName] = active;
                }

                active.Accumulate(inst);
                switch (inst.slotIndex)
                {
                    case 0: active.ElementSlot = inst; break;
                    case 1: active.ImpactSlot = inst; break;
                    case 2: active.AetherSlot = inst; break;
                }
            }
        }
    }
}
