using HarmonyLib;

namespace GalacticScale
{
    public partial class PatchOnPlanetModelingManager
    {
        private static bool restartedFactoryLoad;

        internal static void ResetCurrentFactoryLoad()
        {
            var planet = PlanetModelingManager.currentFactingPlanet;
            PlanetModelingManager.currentFactingPlanet = null;
            PlanetModelingManager.currentFactingStage = 0;
            restartedFactoryLoad = false;
            if (planet == null) return;

            planet.factoryLoading = false;
            planet.factingCompletedStage = -1;
        }

        public sealed class Context
        {
            public GPUInstancingManager GpuManager;
            public PlanetData PreviousGpuPlanet;
            public BPGPUInstancingManager BuildPreviewManager;
            public PlanetData PreviousBuildPreviewPlanet;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PlanetModelingManager), "LoadingPlanetFactoryMain")]
        public static bool LoadingPlanetFactoryMain_Prefix(PlanetData planet, out Context __state)
        {
            __state = null;
            if (planet == null || planet != GameMain.localPlanet || planet.factoryLoaded ||
                !planet.loaded || planet.gameObject == null)
            {
                ResetCurrentFactoryLoad();
                return false;
            }

            var stage = PlanetModelingManager.currentFactingStage;
            if (stage == 0)
            {
                restartedFactoryLoad = false;
            }
            else if (!planet.factoryLoading || planet.factory == null || planet.physics == null ||
                     planet.factoryModel == null || planet.factoryModel.gpuiManager == null)
            {
                if (restartedFactoryLoad || planet.factory == null)
                {
                    ResetCurrentFactoryLoad();
                    GS2.Warn($"Stopped incomplete factory load for {planet.name} at stage {stage}.");
                    return false;
                }

                restartedFactoryLoad = true;
                GS2.Warn($"Restarting interrupted factory load for {planet.name} at stage {stage}.");
                if (planet.factoryLoading) planet.UnloadFactory();
                PlanetModelingManager.currentFactingStage = 0;
            }

            var gpuManager = GameMain.gpuiManager;
            var buildPreviewManager = GameMain.bpgpuiManager;
            __state = new Context
            {
                GpuManager = gpuManager,
                PreviousGpuPlanet = gpuManager?.specifyPlanet,
                BuildPreviewManager = buildPreviewManager,
                PreviousBuildPreviewPlanet = buildPreviewManager?.specifyPlanet
            };

            if (gpuManager != null) gpuManager.specifyPlanet = planet;
            if (buildPreviewManager != null) buildPreviewManager.specifyPlanet = planet;
            return true;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(PlanetModelingManager), "LoadingPlanetFactoryMain")]
        public static System.Exception LoadingPlanetFactoryMain_Finalizer(PlanetData planet, System.Exception __exception, Context __state)
        {
            if (__state?.GpuManager != null) __state.GpuManager.specifyPlanet = __state.PreviousGpuPlanet;
            if (__state?.BuildPreviewManager != null)
                __state.BuildPreviewManager.specifyPlanet = __state.PreviousBuildPreviewPlanet;

            if (__exception != null)
                GS2.Warn($"Factory load failed for {planet?.name} at stage {PlanetModelingManager.currentFactingStage}: {__exception}");
            return __exception;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(PlanetModelingManager), "LoadingPlanetFactoryCoroutine")]
        private static void FinishFactoryCoroutine(System.Exception __exception)
        {
            if (__exception != null) ResetCurrentFactoryLoad();
        }
    }
}
