using System.Collections;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticScale
{
    public partial class PatchOnUIGalaxySelect
    {
        public static Delayer delayer;
        private static bool PreviewInputHeld => Input.GetMouseButton(0) || VFInput.rtsConfirm.pressing;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UIGalaxySelect), "OnStarCountSliderValueChange")]
        public static bool OnStarCountSliderValueChange(UIGalaxySelect __instance, ref Slider ___starCountSlider, ref GameDesc ___gameDesc, float val)
        {
            var num = (int)(val + 0.1f);
            if (num == ___gameDesc.starCount) return false;
            DeferPreview(__instance);
            __instance.starCountText.text = num.ToString();
            num = Mathf.Clamp(num, GS2.ActiveGenerator.Config.MinStarCount, GS2.ActiveGenerator.Config.MaxStarCount);
            ___gameDesc.starCount = num;
            GS2.gameDesc = ___gameDesc;
            return false;
        }

        private static Delayer GetDelayer(UIGalaxySelect screen)
        {
            if (delayer == null || delayer.gameObject != screen.gameObject)
                delayer = screen.gameObject.GetComponent<Delayer>() ?? screen.gameObject.AddComponent<Delayer>();
            return delayer;
        }

        private static void DeferPreview(UIGalaxySelect screen) => GetDelayer(screen).Wait();

        internal static void RetiredPreview(UIGalaxySelect screen)
        {
            if (screen != null && screen.active) GetDelayer(screen).ScheduleAssetCleanup();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(UIGalaxySelect), "_OnClose")]
        public static void CancelPreview(UIGalaxySelect __instance)
        {
            if (delayer != null) delayer.active = false;
            lock (PlanetModelingManager.planetProcessingLock) Modeler.CancelPendingScans();
            SystemDisplay.ShowStarCount();
            SystemDisplay.inGalaxySelect = false;
            SystemDisplay.inSystemDisplay = false;
            SystemDisplay.viewStar = null;
        }

        public class Delayer : MonoBehaviour
        {
            public bool active;
            public bool mouseDown;
            public void Update() => mouseDown = PreviewInputHeld;

            // Preserve the original coroutine entry points for UI extensions.
            public IEnumerator WaitAWhile() => WaitUntilMouseUp();

            public IEnumerator WaitUntilMouseUp()
            {
                while (active) yield return null;
            }

            private bool cleanupPending;
            private float idleUntil;
            private float nextCleanup;
            private AsyncOperation unloading;

            internal void ScheduleAssetCleanup()
            {
                cleanupPending = true;
                idleUntil = Time.realtimeSinceStartup + 3f;
            }

            public void Wait() => active = true;

            private void OnDisable() => active = false;

            private void LateUpdate()
            {
                if (PreviewInputHeld || (!active && !cleanupPending)) return;
                var screen = GetComponentInParent<UIGalaxySelect>();
                if (screen == null || !screen.active) return;
                if (active)
                {
                    active = false;
                    screen.SetStarmapGalaxy();
                }
                // Unity's reachability check includes loaded materials, scene objects and static
                // mod catalogues. Only request it after the player pauses between preview builds.
                var now = Time.realtimeSinceStartup;
                if (cleanupPending && now >= idleUntil && now >= nextCleanup && (unloading == null || unloading.isDone))
                {
                    cleanupPending = false;
                    nextCleanup = now + 30f;
                    unloading = Resources.UnloadUnusedAssets();
                }
            }
        }
    }
}
