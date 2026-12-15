using HarmonyLib;

namespace GalacticScale
{
    public class PatchOnUIReferenceSpeedTip
    {
        // Vanilla allocates loadedSubTipDatas with a fixed 25700 entries (257 stars * 100) and
        // indexes it by astroId (starId * 100 + planetIndex). GS galaxies can have up to 1024 stars,
        // so hovering a production speed in the statistics panel threw IndexOutOfRangeException
        // for factories past star ~256. Grow the array to fit the loaded galaxy before it is filled.
        private static readonly AccessTools.FieldRef<UIReferenceSpeedTip, RefSpeedSubTipEntryData[]> SubTipDatas =
            AccessTools.FieldRefAccess<UIReferenceSpeedTip, RefSpeedSubTipEntryData[]>("loadedSubTipDatas");

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UIReferenceSpeedTip), nameof(UIReferenceSpeedTip.SetSubTip))]
        public static void SetSubTip(UIReferenceSpeedTip __instance)
        {
            var galaxy = GameMain.data?.galaxy;
            if (galaxy == null) return;

            var required = (galaxy.starCount + 1) * 100;
            ref var datas = ref SubTipDatas(__instance);
            if (datas == null || datas.Length < required) datas = new RefSpeedSubTipEntryData[required];
        }
    }
}
