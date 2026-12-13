using System.Collections.Generic;
using HarmonyLib;

namespace GalacticScale
{
    public static partial class PatchOnEnemyDFGroundSystem
    {
        const float HOVER_HEIGHT = 2f;
        private static Dictionary<EnemyDFGroundSystem, bool> ready = new ();
        private static Dictionary<EnemyDFGroundSystem, (float radius,double radius2)> data = new ();
        [HarmonyPostfix, HarmonyPatch(typeof(EnemyDFGroundSystem), nameof(EnemyDFGroundSystem.GameTickLogic_Prepare))]
        public static void GameTick(ref EnemyDFGroundSystem __instance)
        {
            RecoverStaleCombatStats(__instance);
            if (!ready.ContainsKey(__instance)) ready.Add(__instance, false);
            if (__instance.planet == null || __instance.planet != GameMain.localPlanet)
            {
                // Log($"Turning off EnemyDFGroundSystem patch for planet:{__instance.planet?.name} {__instance.planet == null} {GameMain.localPlanet?.name} {__instance.planet != GameMain.localPlanet}");
                ready[__instance] = false;
                return;
            }

            if (ready[__instance])
            {
                for (var i = 0; i < __instance.factory.enemyCursor; i++)
                {
                    var e = __instance.factory.enemyPool[i];
                    if (e.id == 0 || !e.dynamic)
                    {
                        continue;
                    }

                    // count++;
                    var pos = e.pos;
                    var mag = pos.sqrMagnitude;
                    if (mag == 0 || !(mag < data[__instance].radius2))
                    {
                        continue;
                    }

                    __instance.factory.enemyPool[i].pos = pos.normalized * (data[__instance].radius);

                    // Log($"Caught one at {mag}, now {pool[i].pos.magnitude} Unit id:{e.unitId} Id:{e.id} {__instance.units.cursor}/{pool.Length}:{i}");
                }

                return;
            }
            // Log("Turning ON EnemyDFGroundSystem patch for planet:" + __instance.planet?.name);

            if (!data.ContainsKey(__instance))
            {
                var radius = __instance.planet.realRadius;
                radius += HOVER_HEIGHT;
                data.Add(__instance, (radius, radius * radius));
            }

            if (__instance.factory?.enemySystem == null) return;
            if (__instance.units == null) return;
            if (__instance.factory.enemyPool == null) return;
            ready[__instance] = true;
        }

        private static void RecoverStaleCombatStats(EnemyDFGroundSystem groundSystem)
        {
            var units = groundSystem.units;
            var activeUnits = units?.buffer;
            if (activeUnits == null || units.count == 0) return;

            var factory = groundSystem.factory;
            var planet = factory?.planet;
            var enemies = factory?.enemyPool;
            var combatStats = factory?.skillSystem?.combatStats?.buffer;
            if (planet == null || enemies == null || combatStats == null) return;

            var planetId = planet.id;
            for (var i = 1; i < units.cursor; i++)
            {
                ref readonly var unit = ref activeUnits[i];
                var enemyId = unit.enemyId;
                if (unit.id != i || enemyId <= 0 || enemyId >= enemies.Length) continue;

                ref var enemy = ref enemies[enemyId];
                if (enemy.id == enemyId && enemy.unitId == i && enemy.combatStatId > 0)
                    ClearStaleCombatStat(ref enemy, combatStats, planetId);
            }
        }

        private static void ClearStaleCombatStat(ref EnemyData enemy, CombatStat[] combatStats, int planetId)
        {
            var statId = enemy.combatStatId;
            if (statId < combatStats.Length)
            {
                ref readonly var stat = ref combatStats[statId];
                if (stat.id == statId && stat.originAstroId == planetId &&
                    stat.objectType == (int)ETargetType.Enemy && stat.objectId == enemy.id)
                    return;
            }

            enemy.combatStatId = 0;
            GS2.Warn($"Cleared stale combat stat {statId} for ground enemy {enemy.id} on planet {planetId}.");
        }
    }
}
