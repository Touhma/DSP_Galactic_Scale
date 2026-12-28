// Adapted from Orbis. See LICENSE_ECLIPSES.
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace GalacticScale.StellarLighting
{
    internal static class SolarPower
    {
        internal sealed class Frame
        {
            internal PlanetData Planet;
            internal PlanetFactory Factory;
            internal long Bucket;
            internal DVec Center;
            internal Quaternion Rotation;
            internal bool Multi, Occlusion;
            internal readonly List<Source> Sources = new List<Source>(6);
            internal readonly Dictionary<int, double> Factors = new Dictionary<int, double>();
        }

        internal sealed class Source
        {
            internal DVec Center, Direction;
            internal double Radius, Weight;
            internal readonly List<Body> Bodies = new List<Body>();
        }

        internal struct Body
        {
            internal DVec Center;
            internal double Radius;
        }

        [ThreadStatic]
        static Frame current;
        [ThreadStatic]
        static Dictionary<int, Frame> cache;
        [ThreadStatic]
        static object world;
        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PowerSystem), "GameTick", new[] { typeof(long), typeof(bool), typeof(bool), typeof(int) }), prefix: new HarmonyMethod(typeof(SolarPower), nameof(Begin)), finalizer: new HarmonyMethod(typeof(SolarPower), nameof(End)));
            harmony.Patch(AccessTools.Method(typeof(PowerGeneratorComponent), "EnergyCap_PV", new[] { typeof(float), typeof(float), typeof(float), typeof(float) }), postfix: new HarmonyMethod(typeof(SolarPower), nameof(PanelOutput)) { priority = Priority.Last });
        }

        static void Begin(PlanetData ___planet, PlanetFactory ___factory, long time, out Frame __state)
        {
            __state = current;
            current = null;
            if (___planet?.star == null || !Sky.TrySettings(___planet, out var settings))
                return;
            bool eclipse = settings.Solar;
            var group = settings.Multi ? MultiStar.Systems.Read(___planet.galaxy)?.Find(___planet.star.index) : null;
            var pair = settings.Multi && group == null ? Sky.Pair(___planet.star) : default;
            bool multi = group != null || pair.Secondary != null;
            if (!multi && !eclipse)
                return;
            if (world != GameMain.data)
            {
                world = GameMain.data;
                cache = new Dictionary<int, Frame>();
            }

            if (cache == null)
                cache = new Dictionary<int, Frame>();
            if (!cache.TryGetValue(___planet.id, out var frame))
            {
                if (cache.Count >= 128)
                    cache.Clear();
                frame = new Frame
                {
                    Bucket = long.MinValue
                };
                cache[___planet.id] = frame;
            }

            long bucket = time / 6;
            if (frame.Bucket != bucket || frame.Factory != ___factory || frame.Multi != multi || frame.Occlusion != eclipse)
            {
                frame.Planet = ___planet;
                frame.Factory = ___factory;
                frame.Bucket = bucket;
                frame.Rotation = ___planet.runtimeRotation;
                frame.Center = V(___planet.uPosition);
                frame.Multi = multi;
                frame.Occlusion = eclipse;
                frame.Sources.Clear();
                frame.Factors.Clear();
                var bodies = eclipse ? Sky.Bodies(___planet.star) : Array.Empty<PlanetData>();
                for (int i = 0; i < (group?.Ids.Length ?? (multi ? 2 : 1)); i++)
                {
                    var star = group != null ? ___planet.galaxy.stars[group.Ids[i]] : i == 0 ? ___planet.star : pair.Secondary;
                    if (star == null || (multi && star.type == EStarType.BlackHole))
                        continue;
                    var center = V(star.uPosition);
                    var delta = DVec.Minus(center, frame.Center);
                    double dist = delta.Length;
                    if (dist < 1)
                        continue;
                    var source = new Source
                    {
                        Center = center,
                        Direction = ShadowGeometry.Scale(delta, 1 / dist),
                        Radius = star.viewRadius,
                        Weight = multi ? Sky.Flux(group != null ? star.luminosity : i == 0 ? 1 - pair.Share : pair.Share, dist) : 1
                    };
                    if (source.Weight <= 0 || double.IsNaN(source.Weight) || double.IsInfinity(source.Weight))
                        continue;
                    foreach (var b in bodies)
                        if (b != null && b != ___planet && ShadowGeometry.MayShadow(frame.Center, ___planet.realRadius + 10, center, source.Radius, V(b.uPosition), b.realRadius))
                            source.Bodies.Add(new Body { Center = V(b.uPosition), Radius = b.realRadius });
                    frame.Sources.Add(source);
                }
            }

            if (frame.Sources.Count > 0)
                current = frame;
        }

        static Exception End(Exception __exception, Frame __state)
        {
            current = __state;
            return __exception;
        }

        static void PanelOutput(ref PowerGeneratorComponent __instance, float lumino, ref long __result)
        {
            var f = current;
            if (f == null)
                return;
            if (!f.Multi && (f.Sources.Count == 0 || f.Sources[0].Bodies.Count == 0 || __result <= 0))
                return;
            int id = __instance.entityId;
            if (!f.Factors.TryGetValue(id, out double factor))
            {
                Vector3 local;
                var pool = f.Factory?.entityPool;
                if (pool != null && id > 0 && id < pool.Length && pool[id].id == id)
                    local = pool[id].pos;
                else
                    local = new Vector3(__instance.x, __instance.y, __instance.z).normalized * (f.Planet.realRadius + 1);
                var offset = Maths.QRotateLF(f.Rotation, new VectorLF3(local.x, local.y, local.z));
                var normal = Maths.QRotateLF(f.Rotation, new VectorLF3(__instance.x, __instance.y, __instance.z));
                DVec pos = ShadowGeometry.Add(f.Center, V(offset)), n = V(normal);
                double total = 0, received = 0;
                foreach (var source in f.Sources)
                {
                    double obscured = 0;
                    foreach (var b in source.Bodies)
                        obscured = Math.Max(obscured, EclipseGeometry.Coverage(pos, source.Center, source.Radius, b.Center, b.Radius));
                    double trans = ShadowGeometry.Transmission(obscured);
                    if (!f.Multi)
                    {
                        received = trans;
                        total = 1;
                        break;
                    }

                    total += source.Weight;
                    received += source.Weight * PanelLightMath.VisibleIncidence(DVec.Dot(n, source.Direction)) * trans;
                }

                factor = PanelLightMath.Strength(received, total, 1);
                f.Factors[id] = factor;
            }

            if (f.Multi)
            {
                // Planet's generated solar ratio already includes its stellar flux budget.
                // Distribute that budget by relative flux; do not multiply it twice.
                __instance.currentStrength = (float)(factor * Math.Max(0, lumino));
                __result = (long)Math.Floor(__instance.genEnergyPerTick * (double)__instance.currentStrength);
            }
            else
            {
                __result = (long)Math.Floor(__result * factor);
                __instance.currentStrength *= (float)factor;
            }

            __instance.capacityCurrentTick = __result;
        }

        static DVec V(VectorLF3 v) => new DVec(v.x, v.y, v.z);
    }
}
