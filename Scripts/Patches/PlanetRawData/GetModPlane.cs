using HarmonyLib;

namespace GalacticScale
{
    public partial class PatchOnPlanetRawData
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(PlanetRawData), "GetModPlane")]
        public static bool GetModPlane(int index, ref PlanetRawData __instance, ref short __result)
        {
            __result = (short)__instance.GetModPlaneInt(index);
            return false;
        }
    }
}
