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

        // Optional explicit roll weight override (<= 0 uses rarity tier default)
        public float rarityWeight = 0f;
        public int studyWorkTicks = 1800;

        [Unsaved(false)] private Color? cachedColor;
        [Unsaved(false)] private string cachedStatSummary;

        public float EffectiveRollWeight => rarityWeight > 0f ? rarityWeight : DefaultWeightForRarity(rarity);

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

        public string BuildStatSummary()
        {
            if (cachedStatSummary != null)
            {
                return cachedStatSummary;
            }

            var parts = new List<string>(5);
            if (bonusElementDamageDef != null && bonusElementDamageFraction > 0.001f)
            {
                parts.Add("TM_MM_Stat_BonusElem".Translate(
                    bonusElementDamageFraction.ToStringPercent(),
                    bonusElementDamageDef.label).ToString());
            }
            AddMult(parts, damageMult, "TM_MM_Stat_Damage");
            AddMult(parts, radiusMult, "TM_MM_Stat_Radius");
            AddMult(parts, rangeMult, "TM_MM_Stat_Range");
            AddMult(parts, warmupMult, "TM_MM_Stat_Warmup");
            AddMult(parts, cooldownMult, "TM_MM_Stat_Cooldown");

            float costMult = !Mathf.Approximately(manaCostMult, 1f) ? manaCostMult : staminaCostMult;
            AddMult(parts, costMult, "TM_MM_Stat_Cost");

            cachedStatSummary = string.Join("  ", parts);
            return cachedStatSummary;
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
            cachedStatSummary = null;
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
