using HarmonyLib;

namespace GalacticScale
{
    public partial class PatchOnPlanetData
    {
        [HarmonyPrefix, HarmonyPatch(typeof(PlanetData), nameof(PlanetData.SummarizeVeinGroups))]
        public static bool CalculateVeinGroups(PlanetData __instance)
        {
            // The game summarizes an existing raw vein pool directly, including during scans.
            if (__instance.data == null && __instance.runtimeVeinGroups == null)
            {
                var previousAux = __instance.aux;
                try
                {
                    PlanetModelingManager.Algorithm(__instance).GenerateVeins();
                    if (__instance.data != null && __instance.veinGroups == null)
                        __instance.SummarizeVeinGroups();
                }
                finally
                {
                    if (__instance != GameMain.localPlanet)
                    {
                        __instance.data?.Free();
                        __instance.data = null;
                        if (__instance.aux != previousAux) __instance.aux?.Free();
                        __instance.aux = previousAux;
                    }
                }
            }
            return true;
        }
    }
}