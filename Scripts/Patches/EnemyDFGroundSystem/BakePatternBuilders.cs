using System;
using HarmonyLib;
using UnityEngine;

namespace GalacticScale
{
    public static partial class PatchOnEnemyDFGroundSystem
    {
        private const int GroundBaseCoreProtoId = 8120;
        private const double VanillaSurfaceRadius = 200.2;
        private const double CoreFloorRimRadius = 11.2;

        [HarmonyPostfix, HarmonyPatch(typeof(EnemyDFGroundSystem), nameof(EnemyDFGroundSystem.BakePatternBuilders))]
        private static void FitBaseCoreToSurface(EnemyDFGroundSystem __instance, GrowthPattern_DFGround.Builder[] __result)
        {
            if (GS2.Vanilla || __result == null || __result.Length < 2) return;

            ref var core = ref __result[1];
            if (core.protoId != GroundBaseCoreProtoId || core.pos.sqrMagnitude == 0) return;

            var planet = __instance.planet;
            var surfaceRadius = planet.realRadius + 0.2;
            if (surfaceRadius == VanillaSurfaceRadius || surfaceRadius <= CoreFloorRimRadius) return;

            var heightOffset = GetCoreRimDrop(VanillaSurfaceRadius) - GetCoreRimDrop(surfaceRadius);
            if (heightOffset < 0 && planet.waterItemId != 0)
            {
                var minimumCoreRadius = planet.realRadius + planet.waterHeight + 0.02;
                heightOffset = Math.Max(heightOffset, minimumCoreRadius - core.pos.magnitude);
            }
            var displacement = core.pos.normalized * (float)heightOffset;
            core.pos += displacement;
            foreach (var connectionIndex in core.connections)
                MoveCoreConnection(ref __result[connectionIndex], displacement);
        }

        private static double GetCoreRimDrop(double radius)
        {
            const double rimRadiusSquared = CoreFloorRimRadius * CoreFloorRimRadius;
            return rimRadiusSquared / (radius + Math.Sqrt(radius * radius - rimRadiusSquared));
        }

        private static void MoveCoreConnection(ref GrowthPattern_DFGround.Builder connection, Vector3 displacement)
        {
            var end = connection.pos + connection.rot * Vector3.forward * connection.length;
            if (connection.connections[0] == 1)
                connection.pos += displacement;
            else
                end += displacement;

            var span = end - connection.pos;
            connection.length = span.magnitude;
            connection.rot = Quaternion.LookRotation(span, connection.rot * Vector3.up);
        }
    }
}
