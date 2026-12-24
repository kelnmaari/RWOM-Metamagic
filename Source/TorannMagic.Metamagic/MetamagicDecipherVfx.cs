using RimWorld;
using TorannMagic.Visuals;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace TorannMagic.Metamagic
{
    /// <summary>
    /// Subtle, rarity-tinted glow around the pawn when an Unknown Aspect is deciphered.
    /// Uses RWoM's Waylith GLSL GPU shaders at restrained scale/alpha, with soft fleck fallback.
    /// </summary>
    public static class MetamagicDecipherVfx
    {
        public static void Play(Pawn pawn, Thing altar, AspectInstance instance)
        {
            if (instance?.Def == null) return;
            Map map = pawn?.Map ?? altar?.Map;
            if (map == null || Current.ProgramState != ProgramState.Playing) return;

            Vector3 center = pawn != null && pawn.Spawned ? pawn.DrawPos : altar.DrawPos;
            AspectRarity rarity = instance.Rarity;
            Color primary = MetamagicAspectDef.ColorForRarity(rarity);
            Color glow = Color.Lerp(primary, Color.white, 0.35f);
            TM_VisualSchool school = rarity switch
            {
                AspectRarity.Common => TM_VisualSchool.Arcane,
                AspectRarity.Uncommon => TM_VisualSchool.Nature,
                AspectRarity.Rare => TM_VisualSchool.Ice,
                AspectRarity.Epic => TM_VisualSchool.Shadow,
                AspectRarity.Legendary => TM_VisualSchool.Holy,
                _ => TM_VisualSchool.Arcane
            };

            // Restrained pawn-sized soft glow scaled gently by rarity.
            float radius = rarity switch
            {
                AspectRarity.Common => 0.72f,
                AspectRarity.Uncommon => 0.85f,
                AspectRarity.Rare => 1.00f,
                AspectRarity.Epic => 1.15f,
                AspectRarity.Legendary => 1.32f,
                _ => 0.80f
            };
            float duration = rarity switch
            {
                AspectRarity.Common => 0.70f,
                AspectRarity.Uncommon => 0.82f,
                AspectRarity.Rare => 0.95f,
                AspectRarity.Epic => 1.10f,
                AspectRarity.Legendary => 1.28f,
                _ => 0.80f
            };
            float alpha = rarity switch
            {
                AspectRarity.Common => 0.24f,
                AspectRarity.Uncommon => 0.30f,
                AspectRarity.Rare => 0.36f,
                AspectRarity.Epic => 0.42f,
                AspectRarity.Legendary => 0.48f,
                _ => 0.28f
            };
            float symmetry = rarity switch
            {
                AspectRarity.Common => 4f,
                AspectRarity.Uncommon => 5f,
                AspectRarity.Rare => 6f,
                AspectRarity.Epic => 6f,
                AspectRarity.Legendary => 8f,
                _ => 6f
            };

            try
            {
                if (TM_WaylithShaderEngine.UseGpuShaders)
                {
                    TM_GpuSkillVfxDirector.SpawnPlume(
                        map, center, radius, duration, school, primary, glow,
                        alphaScale: alpha,
                        useLosOcclusion: false,
                        impactMode: TM_GpuImpactMode.ExplosivePlume,
                        dirDeg: 0f,
                        symmetry: symmetry,
                        twist: 0.45f);
                }
                else
                {
                    // Gentle Classic-mode fallback (small dust puff / single soft glow).
                    FleckMaker.ThrowDustPuff(center, map, 0.45f + (int)rarity * 0.08f);
                    if (rarity >= AspectRarity.Rare)
                    {
                        FleckMaker.ThrowLightningGlow(center, map, 0.55f + (int)rarity * 0.10f);
                    }
                }

                // Clear floating rarity callout raised cleanly above the pawn and glow
                string callout = $"[{MetamagicAspectDef.RarityLabel(rarity)}] {instance.DisplayLabel}";
                MoteMaker.ThrowText(center + new Vector3(0f, 0f, 1.35f), map, callout, primary, 2.4f + (int)rarity * 0.35f);

                SoundDef snd = DefDatabase<SoundDef>.GetNamedSilentFail("ResearchComplete")
                    ?? DefDatabase<SoundDef>.GetNamedSilentFail("Tick_High");
                (snd ?? SoundDefOf.Click).PlayOneShot(new TargetInfo(center.ToIntVec3(), map));
            }
            catch
            {
                // VFX must never fail a completed decipher transaction.
            }
        }
    }
}
