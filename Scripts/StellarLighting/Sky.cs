using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using GalacticScale.Generators;
using HarmonyLib;
using UnityEngine;

namespace GalacticScale.StellarLighting
{
    internal static class Sky
    {
        private static readonly Harmony Patches = new("galactic-scale.stellar-lighting");
        private static readonly Dictionary<Material, Vector4> Saved = new();
        private static volatile int flags;
        private static bool installed;
        private static Camera drawing;
        private static Light turned;
        private static Quaternion rotation;
        private static Vector4 global;
        private static bool changed;
        private static PlanetData planet;
        private static Vector3 direction;
        private static int source = -1;

        internal static void Start()
        {
            // Avoid stacking panel or visual corrections with existing providers.
            if (Chainloader.PluginInfos.ContainsKey("com.jhosef.utilities") ||
                Chainloader.PluginInfos.ContainsKey("com.jhosef.realisticsun")) return;
            try
            {
                SolarPower.Install(Patches);
                Camera.onPreCull += Before;
                Camera.onPostRender += After;
                installed = true;
            }
            catch (Exception e)
            {
                Stop();
                GS2.Warn("Stellar lighting unavailable: " + e.Message);
            }
        }

        internal static void Stop()
        {
            installed = false;
            flags = 0;
            Camera.onPreCull -= Before;
            Camera.onPostRender -= After;
            Restore();
            planet = null;
            Patches.UnpatchSelf();
        }

        internal static void Refresh()
        {
            if (!installed) return;
            if (drawing != null || changed) Restore();
            if (!GameMain.isRunning || DSPGame.IsMenuDemo || !(GS2.ActiveGenerator is GS2Generator2 generator))
            {
                flags = 0;
                planet = null;
                return;
            }
            var options = generator.Export();
            flags = (options.GetBool("companionLighting", false) ? 1 : 0)
                | (options.GetBool("visualEclipses", false) ? 2 : 0)
                | (options.GetBool("solarEclipses", false) ? 4 : 0);
        }

        internal static bool TrySettings(PlanetData p, out (bool Multi, bool Visual, bool Solar) settings)
        {
            var f = flags;
            settings = ((f & 1) != 0, (f & 2) != 0, (f & 4) != 0);
            return f != 0 && p.galaxy != null && p.galaxy == GS2.galaxy;
        }

        internal static (StarData Secondary, double Share) Pair(StarData primary)
        {
            if (!GS2.gsStars.TryGetValue(primary.id, out var host) || host.CompanionLightShare <= 0 ||
                string.IsNullOrEmpty(host.BinaryCompanion)) return default;
            // GenerateBinaryStar appends the companion immediately after its host.
            var index = primary.index + 1;
            var stars = primary.galaxy.stars;
            if (index >= stars.Length || stars[index]?.name != host.BinaryCompanion ||
                stars[index].type == EStarType.BlackHole) return default;
            return (stars[index], Math.Min(1, host.CompanionLightShare));
        }

        internal static double Flux(double share, double distance)
        {
            var au = Math.Max(1, distance) / 40000d;
            return share / (au * au);
        }

        internal static PlanetData[] Bodies(StarData star)
        {
            var group = MultiStar.Systems.Read(star.galaxy)?.Find(star.index);
            if (group == null) return star.planets ?? Array.Empty<PlanetData>();
            return MultiStar.SystemView.Planets(star);
        }

        private static double Coverage(PlanetData p, StarData star)
        {
            if (p.star.planets == null) return 0;
            var eye = V(GameMain.mainPlayer.uPosition);
            double result = 0;
            foreach (var b in Bodies(p.star))
                if (b != null && b != p)
                    result = Math.Max(result, EclipseGeometry.Coverage(eye, V(star.uPosition),
                        star.viewRadius, V(b.uPosition), b.realRadius));
            return result;
        }

        private static DVec V(VectorLF3 v) => new(v.x, v.y, v.z);

        private static void Before(Camera camera)
        {
            if ((flags & 3) == 0 || camera != GameCamera.main || camera == null) return;
            var p = GameMain.localPlanet;
            if (p?.star == null || GameMain.mainPlayer == null || FactoryModel.whiteMode0 ||
                !TrySettings(p, out var options)) return;
            try
            {
                Restore();
                drawing = camera;
                var loss = options.Visual ? Coverage(p, p.star) : 0;
                var group = options.Multi ? MultiStar.Systems.Read(p.galaxy)?.Find(p.star.index) : null;
                var pair = options.Multi && group == null ? Pair(p.star) : default;
                if (group != null || pair.Secondary != null)
                    loss = Illuminate(p, group, pair.Secondary, pair.Share, loss, options.Visual);
                else planet = null;
                if (loss > 0) EclipseLighting.Apply(loss);
            }
            catch (Exception e)
            {
                Restore();
                Camera.onPreCull -= Before;
                GS2.Warn("Stellar visuals disabled for this session: " + e.Message);
            }
        }

        private static double Illuminate(PlanetData p, MultiStar.Group group, StarData other, double share, double loss, bool eclipses)
        {
            var up = GameMain.mainPlayer.position.normalized;
            var a = p.star.uPosition - p.uPosition;
            var inverse = Quaternion.Inverse(p.runtimeRotation);
            var primary = inverse * (Vector3)a.normalized;
            var h = Vector3.Dot(up, primary);
            var primaryLight = group == null ? 1 - share : p.star.type == EStarType.BlackHole ? 0 : p.star.luminosity;
            var f = Flux(primaryLight, a.magnitude);
            double total = Math.Max(0, h) * f;
            double blocked = total * loss;
            if (planet != p) { planet = p; direction = primary; source = -1; }
            // Keep the host's normal daylight. Relative intensity uses a
            // reference floor so a distant companion cannot become a full sun
            // just because the host is also distant or very faint.
            var daylight = new Daylight { Reference = group == null ? f : Math.Max(.025, f), Exposure = 1 };
            for (int i = 0; i < (group?.Ids.Length ?? 1); i++)
            {
                var companion = group == null ? other : p.galaxy.stars[group.Ids[i]];
                if (companion == null || companion == p.star || companion.type == EStarType.BlackHole) continue;
                var b = companion.uPosition - p.uPosition;
                var secondary = inverse * (Vector3)b.normalized;
                var k = Vector3.Dot(up, secondary);
                if (k <= 0) continue;
                var g = Flux(group == null ? share : companion.luminosity, b.magnitude);
                var otherLoss = eclipses ? Coverage(p, companion) : 0;
                total += k * g;
                blocked += k * g * otherLoss;
                daylight.Add(companion.id, source, secondary, k, g * (1 - otherLoss));
            }
            var dim = total > 0 ? blocked / total : loss;
            var effective = h > 0 ? h * (1 - loss) : h;
            var target = daylight.Height(effective);
            bool useOther = target > effective + 1e-5;
            source = useOther ? daylight.Source : -1;
            if (!useOther && (direction - primary).sqrMagnitude < 0.00001f) { planet = null; return dim; }
            direction = Daylight.Step(direction, up, useOther ? daylight.Bearing : primary,
                useOther ? target : h, Time.unscaledDeltaTime);
            var universe = GameMain.universeSimulator;
            if (universe == null) return dim;
            global = Shader.GetGlobalVector("_Global_SunDir");
            changed = true;
            Shader.SetGlobalVector("_Global_SunDir", direction);
            var sim = universe.FindPlanetSimulator(p);
            if (sim != null)
            {
                if (sim.surfaceRenderer != null)
                    foreach (var renderer in sim.surfaceRenderer)
                        if (renderer != null) Set(renderer.sharedMaterial, primary);
                Set(sim.oceanMat, primary);
                Set(sim.reformMat0, primary);
                Set(sim.reformMat1, primary);
                Set(sim.atmoMat, primary);
                Set(sim.atmoMatLate, primary);
            }
            var sun = universe.LocalStarSimulator();
            if (sun != null && sun.sunLight != null && sun.sunLight.type == LightType.Directional &&
                sun.sunLight.transform != sun.transform && sun.sunLight.transform.IsChildOf(sun.transform))
            {
                turned = sun.sunLight;
                rotation = turned.transform.rotation;
                turned.transform.rotation = Quaternion.FromToRotation(turned.transform.forward, -direction) * rotation;
            }
            return dim;
        }

        private static void Set(Material material, Vector3 primary)
        {
            if (material == null || Saved.ContainsKey(material)) return;
            Saved.Add(material, material.HasProperty("_SunDir") ? material.GetVector("_SunDir") : (Vector4)primary);
            material.SetVector("_SunDir", direction);
        }

        private static void After(Camera camera)
        {
            if (drawing == camera) Restore();
        }

        private static void Restore()
        {
            EclipseLighting.Restore();
            if (changed) Shader.SetGlobalVector("_Global_SunDir", global);
            if (turned != null) turned.transform.rotation = rotation;
            foreach (var entry in Saved)
                if (entry.Key != null) entry.Key.SetVector("_SunDir", entry.Value);
            Saved.Clear();
            changed = false;
            turned = null;
            drawing = null;
        }
    }
}
