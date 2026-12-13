using HarmonyLib;

namespace GalacticScale
{
    //Adding Null Checks for System Display in Galaxy Select
    public class PatchOnUniverseSimulator
    {
        [HarmonyPostfix, HarmonyPatch(typeof(UniverseSimulator), "SetLocalStar")]
        private static void RestorePlanetSimulators(UniverseSimulator __instance, StarData star)
        {
            if (star?.planets == null) return;
            foreach (var planet in star.planets) ReattachPlanet(__instance, star, planet);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PlanetData), "NotifyLoaded")]
        private static void OnPlanetLoaded(PlanetData __instance)
        {
            ReattachPlanet(GameMain.universeSimulator, GameMain.localStar, __instance);
        }

        internal static bool ReattachPlanet(UniverseSimulator universe, StarData star, PlanetData planet)
        {
            var slots = universe?.planetSimulators;
            if (slots == null || star == null || planet?.star != star ||
                planet.index < 0 || planet.index >= slots.Length || slots[planet.index] != null) return false;

            var root = planet.gameObject;
            if (root == null && PlanetModelingManager.currentModelingPlanet == planet)
                root = PlanetModelingManager.tmpPlanetGameObject;
            var simulator = root == null ? null : root.GetComponent<PlanetSimulator>();
            if (simulator == null || simulator.planetData != planet) return false;
            slots[planet.index] = simulator;
            return true;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UniverseSimulator), "FindStarSimulator")]
        public static bool FindStarSimulator(UniverseSimulator __instance, StarData star, ref StarSimulator __result)
        {
            if (__instance.starSimulators != null && star != null)
            {
                if (star.index > __instance.starSimulators.Length - 1)
                {
                    __result = null;
                    return false;
                }

                __result = __instance.starSimulators[star.index];
                return false;
            }

            __result = null;
            return false;
        }
    }
}