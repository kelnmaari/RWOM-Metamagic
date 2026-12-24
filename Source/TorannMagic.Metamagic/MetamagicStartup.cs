using HarmonyLib;
using Verse;

namespace TorannMagic.Metamagic
{
    public sealed class MetamagicMod : Mod
    {
        public MetamagicMod(ModContentPack content) : base(content)
        {
        }
    }

    [StaticConstructorOnStartup]
    public static class MetamagicStartup
    {
        private static bool initialized;

        static MetamagicStartup()
        {
            EnsureInitialized();
        }

        public static void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            MetamagicDefOf.EnsureResolved();
            var harmony = new Harmony("huginn.rwom.metamagic");
            harmony.PatchAll(typeof(MetamagicStartup).Assembly);
        }
    }
}
