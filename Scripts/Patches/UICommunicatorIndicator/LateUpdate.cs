using HarmonyLib;

namespace GalacticScale
{
    public class PatchOnUICommunicatorIndicator
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(UICommunicatorIndicator), "_OnLateUpdate")]
        public static bool _OnLateUpdate(UICommunicatorIndicator __instance)
        {
            if (GameMain.gameScenario?.doodadManager?.dfCommunicatorSimulator is DD_DFCommunicatorSimulator)
                return true;

            __instance.hintRect.gameObject.SetActive(false);
            return false;
        }
    }
}
