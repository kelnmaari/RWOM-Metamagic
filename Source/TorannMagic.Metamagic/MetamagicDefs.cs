using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TorannMagic.Metamagic
{
    public enum AspectClass
    {
        Element = 0,
        Impact = 1,
        Aether = 2
    }

    public enum AspectRarity
    {
        Common = 0,
        Uncommon = 1,
        Rare = 2,
        Epic = 3,
        Legendary = 4
    }

    public class MetamagicAspectDef : Def
    {
        public AspectClass aspectClass = AspectClass.Aether;
        public AspectRarity rarity = AspectRarity.Common;
        public string colorHex = "#60a5fa";

        // Stat multipliers (1f = unchanged)
        public float manaCostMult = 1f;
        public float staminaCostMult = 1f;
        public float warmupMult = 1f;
        public float cooldownMult = 1f;
        public float damageMult = 1f;
        public float radiusMult = 1f;
        public float rangeMult = 1f;

        // Elemental infusion (Element class)
        public DamageDef bonusElementDamageDef;
        public float bonusElementDamageFraction = 0f;

        // Optional explicit roll weight override for which aspect def drops (<= 0 = equal chance)
        public float rarityWeight = 0f;
        public int studyWorkTicks = 1800;

        [Unsaved(false)] private Color? cachedColor;
        [Unsaved(false)] private string[] cachedStatSummaries;

        public float EffectiveRollWeight => rarityWeight > 0f ? rarityWeight : 1f;

        public Color AccentColor
        {
            get
            {
                if (!cachedColor.HasValue)
                {
                    if (!ColorUtility.TryParseHtmlString(colorHex, out Color parsed))
                    {
                        parsed = DefaultColorForClass(aspectClass);
                    }
                    cachedColor = parsed;
                }
                return cachedColor.Value;
            }
        }

        public Color RarityColor => ColorForRarity(rarity);

        public static float DefaultWeightForRarity(AspectRarity r)
        {
            return r switch
            {
                AspectRarity.Common => 55f,
                AspectRarity.Uncommon => 28f,
                AspectRarity.Rare => 11f,
                AspectRarity.Epic => 4.5f,
                AspectRarity.Legendary => 1.5f,
                _ => 10f
            };
        }

        public static float PositiveScaleForRarity(AspectRarity r)
        {
            return r switch
            {
                AspectRarity.Common => 1.00f,
                AspectRarity.Uncommon => 1.15f,
                AspectRarity.Rare => 1.30f,
                AspectRarity.Epic => 1.50f,
                AspectRarity.Legendary => 1.75f,
                _ => 1.00f
            };
        }

        public static AspectRarity RollRandomRarity()
        {
            float w0 = DefaultWeightForRarity(AspectRarity.Common);
            float w1 = DefaultWeightForRarity(AspectRarity.Uncommon);
            float w2 = DefaultWeightForRarity(AspectRarity.Rare);
            float w3 = DefaultWeightForRarity(AspectRarity.Epic);
            float w4 = DefaultWeightForRarity(AspectRarity.Legendary);
            float total = w0 + w1 + w2 + w3 + w4;
            float roll = Rand.Range(0f, total);
            if (roll < w0) return AspectRarity.Common;
            roll -= w0;
            if (roll < w1) return AspectRarity.Uncommon;
            roll -= w1;
            if (roll < w2) return AspectRarity.Rare;
            roll -= w2;
            if (roll < w3) return AspectRarity.Epic;
            return AspectRarity.Legendary;
        }

        public float EffectiveBonusElementFraction(AspectRarity r)
        {
            if (bonusElementDamageDef == null || bonusElementDamageFraction <= 0.001f) return 0f;
            return bonusElementDamageFraction * PositiveScaleForRarity(r);
        }

        public float EffectiveDamageMult(AspectRarity r) => ScaleIncreaseMult(damageMult, r);
        public float EffectiveRadiusMult(AspectRarity r) => ScaleIncreaseMult(radiusMult, r);
        public float EffectiveRangeMult(AspectRarity r) => ScaleIncreaseMult(rangeMult, r);
        public float EffectiveWarmupMult(AspectRarity r) => ScaleReductionMult(warmupMult, r, 0.10f);
        public float EffectiveCooldownMult(AspectRarity r) => ScaleReductionMult(cooldownMult, r, 0.20f);
        public float EffectiveManaCostMult(AspectRarity r) => ScaleReductionMult(manaCostMult, r, 0.20f);
        public float EffectiveStaminaCostMult(AspectRarity r) => ScaleReductionMult(staminaCostMult, r, 0.20f);

        private static float ScaleIncreaseMult(float baseMult, AspectRarity r)
        {
            if (float.IsNaN(baseMult) || float.IsInfinity(baseMult) || baseMult <= 0f) return 1f;
            if (baseMult > 1f)
            {
                return 1f + (baseMult - 1f) * PositiveScaleForRarity(r);
            }
            return baseMult;
        }

        private static float ScaleReductionMult(float baseMult, AspectRarity r, float minFloor)
        {
            if (float.IsNaN(baseMult) || float.IsInfinity(baseMult) || baseMult <= 0f) return 1f;
            if (baseMult < 1f)
            {
                return Mathf.Max(minFloor, Mathf.Pow(baseMult, PositiveScaleForRarity(r)));
            }
            return baseMult;
        }

        public static Color ColorForRarity(AspectRarity r)
        {
            return r switch
            {
                AspectRarity.Common => new Color(0.72f, 0.75f, 0.80f),
                AspectRarity.Uncommon => new Color(0.29f, 0.87f, 0.50f),
                AspectRarity.Rare => new Color(0.22f, 0.74f, 0.97f),
                AspectRarity.Epic => new Color(0.75f, 0.52f, 0.99f),
                AspectRarity.Legendary => new Color(0.98f, 0.75f, 0.14f),
                _ => Color.white
            };
        }

        public static string RarityLabel(AspectRarity r)
        {
            return r switch
            {
                AspectRarity.Common => "TM_MM_Rarity_Common".Translate(),
                AspectRarity.Uncommon => "TM_MM_Rarity_Uncommon".Translate(),
                AspectRarity.Rare => "TM_MM_Rarity_Rare".Translate(),
                AspectRarity.Epic => "TM_MM_Rarity_Epic".Translate(),
                AspectRarity.Legendary => "TM_MM_Rarity_Legendary".Translate(),
                _ => r.ToString()
            };
        }

        public static Color DefaultColorForClass(AspectClass cls)
        {
            return cls switch
            {
                AspectClass.Element => new Color(0.98f, 0.45f, 0.09f),
                AspectClass.Impact => new Color(0.96f, 0.62f, 0.04f),
                AspectClass.Aether => new Color(0.13f, 0.83f, 0.93f),
                _ => Color.white
            };
        }

        public static string ClassLabel(AspectClass cls)
        {
            return cls switch
            {
                AspectClass.Element => "TM_MM_Class_Element".Translate(),
                AspectClass.Impact => "TM_MM_Class_Impact".Translate(),
                AspectClass.Aether => "TM_MM_Class_Aether".Translate(),
                _ => cls.ToString()
            };
        }

        public static string ClassShortLabel(AspectClass cls)
        {
            return cls switch
            {
                AspectClass.Element => "TM_MM_ClassShort_Element".Translate(),
                AspectClass.Impact => "TM_MM_ClassShort_Impact".Translate(),
                AspectClass.Aether => "TM_MM_ClassShort_Aether".Translate(),
                _ => "?"
            };
        }

        public string BuildStatSummary() => BuildStatSummary(rarity);

        public string BuildStatSummary(AspectRarity r)
        {
            int idx = Mathf.Clamp((int)r, 0, 4);
            cachedStatSummaries ??= new string[5];
            if (cachedStatSummaries[idx] != null)
            {
                return cachedStatSummaries[idx];
            }

            var parts = new List<string>(5);
            float elemFrac = EffectiveBonusElementFraction(r);
            if (bonusElementDamageDef != null && elemFrac > 0.001f)
            {
                parts.Add("TM_MM_Stat_BonusElem".Translate(
                    elemFrac.ToStringPercent(),
                    bonusElementDamageDef.label).ToString());
            }
            AddMult(parts, EffectiveDamageMult(r), "TM_MM_Stat_Damage");
            AddMult(parts, EffectiveRadiusMult(r), "TM_MM_Stat_Radius");
            AddMult(parts, EffectiveRangeMult(r), "TM_MM_Stat_Range");
            AddMult(parts, EffectiveWarmupMult(r), "TM_MM_Stat_Warmup");
            AddMult(parts, EffectiveCooldownMult(r), "TM_MM_Stat_Cooldown");

            float costMult = !Mathf.Approximately(manaCostMult, 1f)
                ? EffectiveManaCostMult(r)
                : EffectiveStaminaCostMult(r);
            AddMult(parts, costMult, "TM_MM_Stat_Cost");

            cachedStatSummaries[idx] = string.Join("  ", parts);
            return cachedStatSummaries[idx];
        }

        private static void AddMult(List<string> parts, float mult, string key)
        {
            float delta = mult - 1f;
            if (Mathf.Abs(delta) < 0.001f) return;
            string sign = delta > 0f ? "+" : "";
            parts.Add(key.Translate(sign + delta.ToStringPercent()).ToString());
        }

        public void InvalidateCachedStrings()
        {
            cachedStatSummaries = null;
        }
    }

    public static class MetamagicDefOf
    {
        public static ThingDef TM_MM_UnknownAspect;
        public static ThingDef TM_MM_AltarOfAspects;
        public static JobDef TM_MM_UseAltar;
        public static JobDef TM_MM_DecipherAspect;

        public static void EnsureResolved()
        {
            TM_MM_UnknownAspect ??= DefDatabase<ThingDef>.GetNamedSilentFail("TM_MM_UnknownAspect");
            TM_MM_AltarOfAspects ??= DefDatabase<ThingDef>.GetNamedSilentFail("TM_MM_AltarOfAspects");
            TM_MM_UseAltar ??= DefDatabase<JobDef>.GetNamedSilentFail("TM_MM_UseAltar");
            TM_MM_DecipherAspect ??= DefDatabase<JobDef>.GetNamedSilentFail("TM_MM_DecipherAspect");
        }
    }
}
