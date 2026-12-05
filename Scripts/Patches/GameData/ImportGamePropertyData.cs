using System;
using HarmonyLib;

namespace GalacticScale
{
    public partial class PatchOnGameData
    {
        [ThreadStatic]
        internal static bool ReadingPropertyData;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameData), nameof(GameData.ImportGamePropertyData))]
        public static void BeginPropertyPreview(out bool __state)
        {
            __state = ReadingPropertyData;
            ReadingPropertyData = true;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(GameData), nameof(GameData.ImportGamePropertyData))]
        public static void EndPropertyPreview(bool __state)
        {
            ReadingPropertyData = __state;
        }
    }
}
