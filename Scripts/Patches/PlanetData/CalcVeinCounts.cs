using HarmonyLib;

namespace GalacticScale
{
    public partial class PatchOnPlanetData
    {
        [HarmonyPrefix, HarmonyPatch(typeof(PlanetData), nameof(PlanetData.SummarizeVeinCountsByFilter))]
        public static bool SummarizeVeinCountsByFilter(PlanetData __instance)
        {
            if (__instance.runtimeVeinGroups == null) __instance.SummarizeVeinGroups();
            return true;
        }
    }
}