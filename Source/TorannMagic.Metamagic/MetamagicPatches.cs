using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using AbilityUser;
using HarmonyLib;
using TorannMagic.Compatibility;
using TorannMagic.Visuals;
using UnityEngine;
using Verse;

namespace TorannMagic.Metamagic
{
    internal static class MetamagicCastContext
    {
        internal readonly struct Scope
        {
            public readonly Pawn Caster;
            public readonly string AbilityDefName;
            public readonly ActiveSkillAspects Aspects;

            public Scope(Pawn caster, string abilityDefName, ActiveSkillAspects aspects)
            {
                Caster = caster;
                AbilityDefName = abilityDefName;
                Aspects = aspects;
            }
        }

        [ThreadStatic] private static Scope current;
        [ThreadStatic] private static bool hasCurrent;
        [ThreadStatic] private static bool applyingBonusElement;

        // Track launched projectiles without modifying save schemas or leaking references.
        private static readonly ConditionalWeakTable<Projectile, ActiveSkillAspects> ProjectileAspects =
            new ConditionalWeakTable<Projectile, ActiveSkillAspects>();

        public static bool TryGetCurrent(out Scope scope)
        {
            scope = current;
            return hasCurrent && scope.Aspects != null;
        }

        public static bool IsApplyingBonusElement => applyingBonusElement;

        public static void Enter(Pawn caster, string abilityDefName, ActiveSkillAspects aspects, out Scope prev, out bool prevHas)
        {
            prev = current;
            prevHas = hasCurrent;
            if (aspects != null && aspects.HasAnyEffect)
            {
                current = new Scope(caster, abilityDefName, aspects);
                hasCurrent = true;
            }
            else
            {
                current = default;
                hasCurrent = false;
            }
        }

        public static void Exit(Scope prev, bool prevHas)
        {
            current = prev;
            hasCurrent = prevHas;
        }

        public static void TagProjectile(Projectile proj)
        {
            if (proj == null || !hasCurrent || current.Aspects == null) return;
            ProjectileAspects.Remove(proj);
            ProjectileAspects.Add(proj, current.Aspects);
        }

        public static ActiveSkillAspects GetProjectileAspects(Projectile proj)
        {
            if (proj == null) return null;
            return ProjectileAspects.TryGetValue(proj, out var a) ? a : null;
        }

        public static void ApplyBonusElement(Thing target, DamageInfo sourceInfo, ActiveSkillAspects aspects)
        {
            if (applyingBonusElement || target == null || target.Destroyed || aspects == null) return;
            if (aspects.BonusElementDamageDef == null || aspects.BonusElementDamageFraction <= 0.001f) return;

            float bonusAmt = sourceInfo.Amount * aspects.BonusElementDamageFraction;
            if (bonusAmt < 0.5f) return;

            applyingBonusElement = true;
            try
            {
                var bonus = new DamageInfo(
                    aspects.BonusElementDamageDef,
                    bonusAmt,
                    sourceInfo.ArmorPenetrationInt,
                    sourceInfo.Angle,
                    sourceInfo.Instigator,
                    sourceInfo.HitPart,
                    sourceInfo.Weapon,
                    sourceInfo.Category,
                    sourceInfo.IntendedTarget,
                    sourceInfo.InstigatorGuilty);
                target.TakeDamage(bonus);
            }
            finally
            {
                applyingBonusElement = false;
            }
        }
    }

    // 1. Aspect of Aether / Cost tradeoffs (Mana)
    [HarmonyPatch(typeof(CompAbilityUserMagic), nameof(CompAbilityUserMagic.ActualManaCost), new[] { typeof(TMAbilityDef) })]
    internal static class Patch_ActualManaCost
    {
        public static void Postfix(CompAbilityUserMagic __instance, TMAbilityDef magicDef, ref float __result)
        {
            if (__result <= 0f || magicDef == null) return;
            var active = GameComponent_MetamagicLibrary.Current?.GetActive(__instance.Pawn, magicDef.defName);
            if (active != null && !Mathf.Approximately(active.ManaCostMult, 1f))
            {
                __result = Mathf.Max(0.01f, __result * active.ManaCostMult);
            }
        }
    }

    // 2. Aspect of Aether / Cost tradeoffs (Stamina)
    [HarmonyPatch(typeof(CompAbilityUserMight), nameof(CompAbilityUserMight.ActualStaminaCost))]
    internal static class Patch_ActualStaminaCost
    {
        public static void Postfix(CompAbilityUserMight __instance, TMAbilityDef mightDef, ref float __result)
        {
            if (__result <= 0f || mightDef == null) return;
            var active = GameComponent_MetamagicLibrary.Current?.GetActive(__instance.Pawn, mightDef.defName);
            if (active != null && !Mathf.Approximately(active.StaminaCostMult, 1f))
            {
                __result = Mathf.Max(0.01f, __result * active.StaminaCostMult);
            }
        }
    }

    // 3. Aspect of Aether (Warmup / Swiftcast)
    [HarmonyPatch(typeof(AbilityTiming), nameof(AbilityTiming.WarmupFor))]
    internal static class Patch_AbilityWarmup
    {
        public static void Postfix(Verb verb, ref float __result)
        {
            if (verb is not Verb_UseAbility ua || ua.Ability?.Def is not TMAbilityDef def) return;
            var active = GameComponent_MetamagicLibrary.Current?.GetActive(ua.Ability.Pawn, def.defName);
            if (active != null && !Mathf.Approximately(active.WarmupMult, 1f))
            {
                __result = Mathf.Max(0.05f, __result * active.WarmupMult);
            }
        }
    }

    // 4. Aspect of Aether / Impact (Cooldown)
    [HarmonyPatch(typeof(PawnAbility), nameof(PawnAbility.MaxCastingTicks), MethodType.Getter)]
    internal static class Patch_AbilityCooldown
    {
        public static void Postfix(PawnAbility __instance, ref int __result)
        {
            if (__result <= 0 || __instance?.Def is not TMAbilityDef def) return;
            var active = GameComponent_MetamagicLibrary.Current?.GetActive(__instance.Pawn, def.defName);
            if (active != null && !Mathf.Approximately(active.CooldownMult, 1f))
            {
                __result = Mathf.Max(15, Mathf.RoundToInt(__result * active.CooldownMult));
            }
        }
    }

    // 5. Aspect of Impact (Effective Range)
    [HarmonyPatch(typeof(Verb), nameof(Verb.EffectiveRange), MethodType.Getter)]
    internal static class Patch_VerbEffectiveRange
    {
        public static void Postfix(Verb __instance, ref float __result)
        {
            if (__result <= 0.1f || __instance is not Verb_UseAbility ua || ua.Ability?.Def is not TMAbilityDef def) return;
            var active = GameComponent_MetamagicLibrary.Current?.GetActive(ua.Ability.Pawn, def.defName);
            if (active != null && !Mathf.Approximately(active.RangeMult, 1f))
            {
                __result *= active.RangeMult;
            }
        }
    }

    // 6. Aspect of Impact (Visual targeting AoE preview)
    [HarmonyPatch(typeof(Verb_UseAbility), nameof(Verb_UseAbility.HighlightFieldRadiusAroundTarget))]
    internal static class Patch_HighlightRadius
    {
        public static void Postfix(Verb_UseAbility __instance, ref float __result)
        {
            if (__result <= 0.1f || __instance?.Ability?.Def is not TMAbilityDef def) return;
            var active = GameComponent_MetamagicLibrary.Current?.GetActive(__instance.Ability.Pawn, def.defName);
            if (active != null && !Mathf.Approximately(active.RadiusMult, 1f))
            {
                __result *= active.RadiusMult;
            }
        }
    }

    // 7. Cast Execution Context: Verb_UseAbility.TryCastShot
    [HarmonyPatch(typeof(Verb_UseAbility), "TryCastShot")]
    internal static class Patch_VerbTryCastShotContext
    {
        private struct State { public MetamagicCastContext.Scope Prev; public bool PrevHas; }

        static void Prefix(Verb_UseAbility __instance, out State __state)
        {
            var pawn = __instance?.Ability?.Pawn;
            var defName = __instance?.Ability?.Def?.defName;
            var active = GameComponent_MetamagicLibrary.Current?.GetActive(pawn, defName);
            MetamagicCastContext.Enter(pawn, defName, active, out __state.Prev, out __state.PrevHas);
        }

        static void Finalizer(State __state)
        {
            MetamagicCastContext.Exit(__state.Prev, __state.PrevHas);
        }
    }

    // 8. Propagate aspects onto spawned projectiles
    [HarmonyPatch(typeof(Projectile), nameof(Projectile.Launch),
        new[] { typeof(Thing), typeof(Vector3), typeof(LocalTargetInfo), typeof(LocalTargetInfo), typeof(ProjectileHitFlags), typeof(bool), typeof(Thing), typeof(ThingDef) })]
    internal static class Patch_ProjectileLaunchTag
    {
        static void Postfix(Projectile __instance)
        {
            MetamagicCastContext.TagProjectile(__instance);
        }
    }

    // 9. Restore cast context during Projectile_AbilityBase.Impact
    [HarmonyPatch(typeof(Projectile_AbilityBase), "Impact")]
    internal static class Patch_ProjectileImpactContext
    {
        private struct State { public MetamagicCastContext.Scope Prev; public bool PrevHas; }

        static void Prefix(Projectile_AbilityBase __instance, Thing ___launcher, out State __state)
        {
            var active = MetamagicCastContext.GetProjectileAspects(__instance);
            MetamagicCastContext.Enter(___launcher as Pawn, null, active, out __state.Prev, out __state.PrevHas);
        }

        static void Finalizer(State __state)
        {
            MetamagicCastContext.Exit(__state.Prev, __state.PrevHas);
        }
    }

    // 10. Aspect of Impact (Explosion AoE radius scaling)
    [HarmonyPatch(typeof(GenExplosion), nameof(GenExplosion.DoExplosion))]
    internal static class Patch_ExplosionRadius
    {
        static void Prefix(ref float radius)
        {
            if (radius > 0.1f && MetamagicCastContext.TryGetCurrent(out var scope) && !Mathf.Approximately(scope.Aspects.RadiusMult, 1f))
            {
                radius *= scope.Aspects.RadiusMult;
            }
        }
    }

    // 11. Aspect of Impact (Damage scaling) & Aspect of Element (Bonus elemental damage)
    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    internal static class Patch_ThingTakeDamage
    {
        static void Prefix(ref DamageInfo dinfo, out ActiveSkillAspects __state)
        {
            __state = null;
            if (MetamagicCastContext.IsApplyingBonusElement) return;
            if (!MetamagicCastContext.TryGetCurrent(out var scope)) return;
            var aspects = scope.Aspects;
            if (!Mathf.Approximately(aspects.DamageMult, 1f))
            {
                dinfo.SetAmount(dinfo.Amount * aspects.DamageMult);
            }
            if (aspects.BonusElementDamageDef != null && aspects.BonusElementDamageFraction > 0.001f)
            {
                __state = aspects;
            }
        }

        static void Postfix(Thing __instance, DamageInfo dinfo, ActiveSkillAspects __state)
        {
            if (__state != null)
            {
                MetamagicCastContext.ApplyBonusElement(__instance, dinfo, __state);
            }
        }
    }

    // 12. VFX Color Tinting: Aspect of Element tints school palette (Waylith GPU shaders, beams, sigils, projectiles)
    [HarmonyPatch(typeof(TM_SchoolVisualProfile), nameof(TM_SchoolVisualProfile.ResolvePalette))]
    internal static class Patch_VisualPaletteElementTint
    {
        static void Postfix(Pawn caster, TMAbilityDef ability, ref TM_VisualPalette __result)
        {
            if (caster == null || ability == null) return;
            var active = GameComponent_MetamagicLibrary.Current?.GetActive(caster, ability.defName);
            if (active == null || !active.HasElementTint) return;
            Color primary = Color.Lerp(__result.Primary, active.ElementTintColor, 0.72f);
            Color glow = Color.Lerp(__result.Glow, Color.Lerp(active.ElementTintColor, Color.white, 0.25f), 0.72f);
            __result = new TM_VisualPalette(__result.School, primary, glow, __result.FlightVfxDefName, __result.ImpactVfxDefName, __result.AspectDefName);
        }
    }

    // 13. Cast-time GPU VFX context (so RadiusFactor & Element tint apply on activation plumes too)
    [HarmonyPatch(typeof(TM_GpuSkillVfxDirector), nameof(TM_GpuSkillVfxDirector.NotifyAbilityActivated))]
    internal static class Patch_GpuVfxActivatedContext
    {
        private struct State { public MetamagicCastContext.Scope Prev; public bool PrevHas; }

        static void Prefix(Pawn caster, TMAbilityDef abilityDef, out State __state)
        {
            var active = (caster != null && abilityDef != null)
                ? GameComponent_MetamagicLibrary.Current?.GetActive(caster, abilityDef.defName)
                : null;
            MetamagicCastContext.Enter(caster, abilityDef?.defName, active, out __state.Prev, out __state.PrevHas);
        }

        static void Finalizer(State __state)
        {
            MetamagicCastContext.Exit(__state.Prev, __state.PrevHas);
        }
    }

    // 14. GPU VFX Radius Scaling & Impact Element Tinting
    [HarmonyPatch(typeof(TM_GpuSkillVfxDirector), nameof(TM_GpuSkillVfxDirector.ResolveSpellSignature))]
    internal static class Patch_GpuVfxSignatureScaling
    {
        static void Postfix(ref TM_SpellVisualSignature __result)
        {
            if (!MetamagicCastContext.TryGetCurrent(out var scope)) return;
            var aspects = scope.Aspects;
            if (!Mathf.Approximately(aspects.RadiusMult, 1f))
            {
                __result.RadiusFactor *= Mathf.Clamp(aspects.RadiusMult, 0.5f, 2.2f);
            }
            if (aspects.HasElementTint)
            {
                __result.Primary = Color.Lerp(__result.Primary, aspects.ElementTintColor, 0.72f);
                __result.Glow = Color.Lerp(__result.Glow, Color.Lerp(aspects.ElementTintColor, Color.white, 0.25f), 0.72f);
            }
        }
    }

    // 15. Grimoire Display: draw compact equipped Aspect badges directly below Magic/Might skill cards
    internal static class GrimoireAspectOverlay
    {
        private const float StripHeight = 22f;
        private const float StripGap = 4f;

        internal static void DrawBelowCard(Pawn pawn, string abilityDefName, Rect view, ref float nextY)
        {
            if (pawn == null || string.IsNullOrEmpty(abilityDefName)) return;
            var lib = GameComponent_MetamagicLibrary.Current;
            if (lib == null) return;
            var active = lib.GetActive(pawn, abilityDefName);
            if (active == null) return;
            if (active.ElementSlot == null && active.ImpactSlot == null && active.AetherSlot == null) return;

            // Window_TMGrimoire returns y + cardHeight + 10f. Place a sleek strip neatly inside the gap and push the next card down.
            float stripY = nextY - 8f;
            Rect stripRect = new Rect(0f, stripY, view.width, StripHeight);
            Widgets.DrawBoxSolid(stripRect, new Color(0.08f, 0.10f, 0.15f, 0.88f));
            Widgets.DrawBoxSolidWithOutline(stripRect, Color.clear, new Color(0.28f, 0.36f, 0.48f, 0.75f));

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = new Color(0.75f, 0.84f, 0.96f);
            float labelW = 68f;
            Widgets.Label(new Rect(stripRect.x + 8f, stripRect.y, labelW, StripHeight), "TM_MM_Grimoire_Label".Translate());
            GUI.color = Color.white;

            float x = stripRect.x + labelW + 10f;
            bool prevWrap = Text.WordWrap;
            Text.WordWrap = false;
            x = DrawBadge(x, stripRect.y + 2f, StripHeight - 4f, active.ElementSlot);
            x = DrawBadge(x, stripRect.y + 2f, StripHeight - 4f, active.ImpactSlot);
            DrawBadge(x, stripRect.y + 2f, StripHeight - 4f, active.AetherSlot);
            Text.WordWrap = prevWrap;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;

            nextY += StripHeight + StripGap;
        }

        private static float DrawBadge(float x, float y, float h, AspectInstance inst)
        {
            if (inst == null) return x;
            var def = inst.Def;
            if (def == null) return x;

            string clsShort = MetamagicAspectDef.ClassShortLabel(def.aspectClass);
            string rarityTag = MetamagicAspectDef.RarityLabel(inst.Rarity);
            string text = $"{clsShort}: {def.LabelCap}";
            float w = Mathf.Max(82f, Text.CalcSize(text).x + 18f);
            Rect pill = new Rect(x, y, w, h);

            Color accent = def.AccentColor;
            Color rarityCol = inst.RarityColor;
            Widgets.DrawBoxSolid(pill, new Color(accent.r * 0.24f, accent.g * 0.24f, accent.b * 0.24f, 0.95f));
            Widgets.DrawBoxSolidWithOutline(pill, Color.clear, rarityCol);

            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = accent;
            Widgets.Label(pill, text);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.MiddleLeft;

            string scaleTag = MetamagicAspectDef.PositiveScaleForRarity(inst.Rarity).ToString("0.00") + "×";
            string tip = $"{def.LabelCap} [{rarityTag} • {scaleTag}]\n{MetamagicAspectDef.ClassLabel(def.aspectClass)}\n{inst.BuildStatSummary()}";
            TooltipHandler.TipRegion(pill, tip);
            return pill.xMax + 6f;
        }
    }

    [HarmonyPatch(typeof(Window_TMGrimoire), "DrawMagicPowerCard")]
    internal static class Patch_GrimoireMagicCardAspects
    {
        static void Postfix(Pawn ___pawn, Rect view, MagicPower power, ref float __result)
        {
            if (power?.abilityDef == null) return;
            GrimoireAspectOverlay.DrawBelowCard(___pawn, power.abilityDef.defName, view, ref __result);
        }
    }

    [HarmonyPatch(typeof(Window_TMGrimoire), "DrawMightPowerCard")]
    internal static class Patch_GrimoireMightCardAspects
    {
        static void Postfix(Pawn ___pawn, Rect view, MightPower power, ref float __result)
        {
            if (power?.abilityDef == null) return;
            GrimoireAspectOverlay.DrawBelowCard(___pawn, power.abilityDef.defName, view, ref __result);
        }
    }

    [HarmonyPatch(typeof(Window_TMGrimoire), "MeasureViewHeightCached")]
    internal static class Patch_GrimoireMeasureAspects
    {
        static void Postfix(Pawn ___pawn, ref float __result)
        {
            int count = GameComponent_MetamagicLibrary.Current?.CountAbilitiesWithAspects(___pawn) ?? 0;
            if (count > 0)
            {
                __result += count * 26f;
            }
        }
    }
}
