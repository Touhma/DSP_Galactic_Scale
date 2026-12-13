using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace GalacticScale
{
    public static partial class PatchOnEnemyDFGroundSystem
    {
        private const int GroundBasePitModelIndex = 406;
        private const double FoundationFadeWidth = 2.0;
        private static readonly ConditionalWeakTable<PlanetRawData, FoundationHeights> BaseFoundations = new();

        private sealed class FoundationHeights
        {
            public bool NeedsRefresh = true;
            public volatile Dictionary<int, int> Heights;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(EnemyDFGroundSystem), nameof(EnemyDFGroundSystem.NewDFGBaseComponent))]
        [HarmonyPatch(typeof(EnemyDFGroundSystem), nameof(EnemyDFGroundSystem.RemoveDFGBaseComponent))]
        private static void BaseFoundationChanged(EnemyDFGroundSystem __instance) => InvalidateBaseFoundations(__instance.planet);

        [HarmonyPostfix, HarmonyPatch(typeof(PlanetFactory), nameof(PlanetFactory.AddRuinDataWithComponent))]
        private static void BasePitAdded(PlanetFactory __instance, RuinData ruin)
        {
            if (ruin.modelIndex == GroundBasePitModelIndex) InvalidateBaseFoundations(__instance.planet);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(PlanetFactory), nameof(PlanetFactory.RemoveRuinWithComponet))]
        private static void BasePitRemoving(PlanetFactory __instance, int id)
        {
            if (IsBasePit(__instance.ruinPool, id)) InvalidateBaseFoundations(__instance.planet);
        }

        private static void InvalidateBaseFoundations(PlanetData planet)
        {
            var data = planet?.data;
            if (data != null && BaseFoundations.TryGetValue(data, out var foundation))
                foundation.NeedsRefresh = true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(BuildTool_Click), nameof(BuildTool_Click.CheckBuildConditions))]
        private static void SeatGeothermalStationOnBasePit(BuildTool_Click __instance, bool __result)
        {
            if (!__result || __instance.buildPreviews.Count != 1) return;

            var preview = __instance.buildPreviews[0];
            if (!preview.desc.geothermal || preview.paramCount == 0 || preview.parameters is not { Length: > 0 }) return;

            var factory = __instance.factory;
            var pitId = preview.parameters[0];
            var ruins = factory.ruinPool;
            if (!IsBasePit(ruins, pitId) || !UsesCurvedBaseFoundation(factory.planet.realRadius + 0.2)) return;

            var pitRadius = ruins[pitId].pos.magnitude;
            if (pitRadius > 0f) preview.lpos2 = preview.lpos = preview.lpos.normalized * pitRadius;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(PlanetFactory), nameof(PlanetFactory.LocalizeEnemies))]
        private static void PrepareBaseFoundations(PlanetFactory __instance, out bool __state)
        {
            __state = false;
            var planet = __instance.planet;
            var data = planet?.data;
            var bases = __instance.enemySystem?.bases;
            var ruins = __instance.ruinPool;
            if (data?.vertices == null || data.modData == null || bases?.buffer == null || ruins == null || planet.meshes == null ||
                planet.dirtyFlags == null || planet != GameMain.localPlanet) return;

            var surfaceRadius = planet.realRadius + 0.2;
            if (!UsesCurvedBaseFoundation(surfaceRadius)) return;

            var foundation = BaseFoundations.GetValue(data, _ => new FoundationHeights());
            if (!foundation.NeedsRefresh) return;

            var heights = new Dictionary<int, int>();
            for (var i = 1; i < bases.cursor; i++)
            {
                var groundBase = bases.buffer[i];
                var builders = groundBase?.pbuilders;
                if (groundBase?.id != i || builders == null || builders.Length < 2 ||
                    builders[1].protoId != GroundBaseCoreProtoId || IsBasePit(ruins, groundBase.ruinId)) continue;

                AddBaseFoundation(heights, data.vertices, builders[1].pos, surfaceRadius);
            }

            for (var i = 1; i < __instance.ruinCursor; i++)
                if (IsBasePit(ruins, i)) AddBaseFoundation(heights, data.vertices, ruins[i].pos, surfaceRadius);

            __state = heights.Count != 0 || foundation.Heights?.Count > 0;
            foundation.Heights = heights;
            foundation.NeedsRefresh = false;

            if (__state)
                for (var i = 0; i < planet.dirtyFlags.Length; i++) planet.dirtyFlags[i] = true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PlanetFactory), nameof(PlanetFactory.LocalizeEnemies))]
        private static void RefreshBaseFoundations(PlanetFactory __instance, bool __state)
        {
            if (!__state || !__instance.planet.UpdateDirtyMeshes()) return;
            if (GameMain.isRunning) __instance.RenderLocalPlanetHeightmap();
            PlanetAlgorithm.CalcLandPercent(__instance.planet);
        }

        private static bool IsBasePit(RuinData[] ruins, int id) =>
            ruins != null && id > 0 && id < ruins.Length && ruins[id].id == id && ruins[id].modelIndex == GroundBasePitModelIndex;

        private static bool UsesCurvedBaseFoundation(double surfaceRadius) =>
            surfaceRadius > CoreFloorRimRadius && surfaceRadius < VanillaSurfaceRadius && !GS2.Vanilla;

        private static void AddBaseFoundation(Dictionary<int, int> heights, Vector3[] vertices, Vector3 origin, double surfaceRadius)
        {
            if (origin.sqrMagnitude == 0) return;

            var normal = origin.normalized;
            var centerOffset = origin.magnitude - VanillaSurfaceRadius;
            var foundationRadius = CoreFloorRimRadius + FoundationFadeWidth;
            var maxSin = Math.Min(1, foundationRadius / surfaceRadius);
            var minCos = Math.Sqrt(1 - maxSin * maxSin);
            var nominalHeight = (int)Math.Round(surfaceRadius * 100);

            for (var i = 0; i < vertices.Length; i++)
            {
                var cos = Math.Min(1, Vector3.Dot(normal, vertices[i]));
                if (cos < minCos) continue;

                var distance = surfaceRadius * Math.Sqrt(1 - cos * cos);
                var offsetAlongRay = centerOffset * cos;
                var height = offsetAlongRay + Math.Sqrt(VanillaSurfaceRadius * VanillaSurfaceRadius -
                                                       centerOffset * centerOffset + offsetAlongRay * offsetAlongRay);
                var blend = Mathf.SmoothStep(1f, 0f, (float)((distance - CoreFloorRimRadius) / FoundationFadeWidth));
                var foundationHeight = (int)Math.Round((surfaceRadius + (height - surfaceRadius) * blend) * 100);
                if (foundationHeight == nominalHeight) continue;

                if (!heights.TryGetValue(i, out var existingHeight) || foundationHeight < existingHeight)
                    heights[i] = foundationHeight;
            }
        }

        internal static bool TryGetBaseFoundationHeight(PlanetRawData data, int index, out int height)
        {
            height = 0;
            return BaseFoundations.TryGetValue(data, out var foundation) &&
                   foundation.Heights?.TryGetValue(index, out height) == true;
        }
    }
}
