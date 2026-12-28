using System;
using HarmonyLib;

namespace GalacticScale.MultiStar
{
    internal static class MultiLog
    {
        internal static void Info(string text) => GS2.Log(text);
        internal static void Warn(string text) => GS2.Warn(text);
    }

    internal static class Runtime
    {
        private static bool installed;
        internal static void Install()
        {
            if (installed) return;
            installed = true;
            var harmony = new Harmony("galactic-scale.multistar");
            foreach (var type in new[] {typeof(MotionPatch), typeof(PredictOrbit), typeof(SystemRadiusPatch),
                typeof(LocalityPatch), typeof(EmptyStarHost), typeof(SystemView), typeof(StarClick),
                typeof(PlanetMapOrbit), typeof(StellarMapOrbits), typeof(HideStellarPaths),
                typeof(FreeStellarPaths), typeof(GroupLabels), typeof(PlanetPathCleanup),
                typeof(PlanetPathFree), typeof(StarDetails), typeof(SunSize)})
            {
                try { harmony.CreateClassProcessor(type).Patch(); }
                catch (Exception e) { MultiLog.Warn(type.Name + " unavailable: " + e.Message); }
            }
            try { GroupResourceUi.Install(harmony); }
            catch (Exception e) { MultiLog.Warn("System resources unavailable: " + e.Message); }
            MultiDyson.Install();
            PreviewStarPicker.Install();
        }

        internal static void Tick()
        {
            if (!installed) return;
            if (UIRoot.instance != null && UIRoot.instance.galaxySelect != null && UIRoot.instance.galaxySelect.active)
                PreviewStarPicker.Tick();
            else DysonProgress.Update();
        }

        internal static void Draw()
        {
            if (!installed) return;
            MultiDyson.GUIWindow();
            PreviewStarPicker.Draw();
        }
    }
}
