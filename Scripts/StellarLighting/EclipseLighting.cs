// Adapted from Orbis. See LICENSE_ECLIPSES.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GalacticScale.StellarLighting
{
    // Native DSP terrain has its own ambient banks and daylight whitening, in addition to the Unity directional light.
    // Apply after native camera LateUpdate (before culling), restore at the next Update. Never edit albedo/emission.
    internal static class EclipseLighting
    {
        private struct MaterialState
        {
            internal Material Material;
            internal int Id;
            internal Color Color;
            internal float Float;
            internal bool IsFloat;
        }

        private static readonly List<MaterialState> states = new List<MaterialState>();
        private static readonly HashSet<Material> seen = new HashSet<Material>();
        private static readonly int[] Ambient =
        {
            Shader.PropertyToID("_AmbientColor0"),
            Shader.PropertyToID("_AmbientColor1"),
            Shader.PropertyToID("_AmbientColor2")
        };
        private static readonly int[] GlobalAmbient =
        {
            Shader.PropertyToID("_Global_AmbientColor0"),
            Shader.PropertyToID("_Global_AmbientColor1"),
            Shader.PropertyToID("_Global_AmbientColor2")
        };
        private static readonly int[] WaterAmbient =
        {
            Shader.PropertyToID("_Planet_WaterAmbientColor0"),
            Shader.PropertyToID("_Planet_WaterAmbientColor1"),
            Shader.PropertyToID("_Planet_WaterAmbientColor2")
        };
        private static readonly int LightScreen = Shader.PropertyToID("_LightColorScreen"), AtmosphereIntensity = Shader.PropertyToID("_IntensityControl");
        private static readonly Color[] oldGlobals = new Color[3];
        private static Light sunlight;
        private static float lightIntensity, ambientIntensity, reflectionIntensity;
        private static SphericalHarmonicsL2 probe;
        private static bool applied;
        internal static int TerrainMaterials { get; private set; }
        internal static bool Active { get; private set; }

        internal static void Apply(double coverage)
        {
            Restore();
            TerrainMaterials = 0;
            Active = false;
            if (coverage <= .0001 || GameMain.localPlanet == null || FactoryModel.whiteMode0)
                return;
            var universe = GameMain.universeSimulator;
            var star = universe == null ? null : universe.LocalStarSimulator();
            if (star == null || star.sunLight == null)
                return;
            float amount = (float)EclipseGeometry.Clamp(coverage, 0, 1), direct = 1 - amount * .98f;
            sunlight = star.sunLight;
            lightIntensity = sunlight.intensity;
            ambientIntensity = RenderSettings.ambientIntensity;
            reflectionIntensity = RenderSettings.reflectionIntensity;
            probe = RenderSettings.ambientProbe;
            for (int i = 0; i < 3; i++)
                oldGlobals[i] = Shader.GetGlobalColor(GlobalAmbient[i]);
            applied = true;
            Active = true;
            sunlight.intensity = lightIntensity * direct;
            RenderSettings.ambientIntensity = ambientIntensity * (1 - amount * .85f);
            RenderSettings.reflectionIntensity = reflectionIntensity * (1 - amount * .85f);
            RenderSettings.ambientProbe = probe * (1 - amount * .85f);
            Shader.SetGlobalColor(GlobalAmbient[0], NightBlend(oldGlobals[0], oldGlobals[2], amount));
            Shader.SetGlobalColor(GlobalAmbient[1], NightBlend(oldGlobals[1], oldGlobals[2], amount));
            PlanetSimulator sim = universe.FindPlanetSimulator(GameMain.localPlanet);
            if (sim != null)
            {
                if (sim.surfaceRenderer != null)
                    foreach (Renderer r in sim.surfaceRenderer)
                        if (r != null)
                            foreach (Material m in r.sharedMaterials)
                                TerrainMaterials += DimSurface(m, amount, direct) ? 1 : 0;
                DimSurface(sim.reformMat0, amount, direct);
                DimSurface(sim.reformMat1, amount, direct);
                DimSurface(sim.oceanMat, amount, direct);
                DimAtmosphere(sim.atmoMat, direct);
                DimAtmosphere(sim.atmoMatLate, direct);
            }
        }

        private static Color NightBlend(Color day, Color night, float coverage)
        {
            Color result = Color.Lerp(day, night, coverage);
            result.a = day.a;
            return result;
        }

        private static bool DimSurface(Material material, float amount, float direct)
        {
            if (material == null || !seen.Add(material))
                return false;
            bool supported = material.HasProperty(Ambient[0]) || material.HasProperty(LightScreen);
            if (material.HasProperty(Ambient[0]))
            {
                Color night = material.HasProperty(Ambient[2]) ? material.GetColor(Ambient[2]) : Color.black;
                SetColor(material, Ambient[0], NightBlend(material.GetColor(Ambient[0]), night, amount));
                if (material.HasProperty(Ambient[1]))
                    SetColor(material, Ambient[1], NightBlend(material.GetColor(Ambient[1]), night, amount));
            }

            if (material.HasProperty(LightScreen))
            {
                Color original = material.GetColor(LightScreen), dark = original * direct;
                dark.a = original.a;
                SetColor(material, LightScreen, dark);
            }

            if (material.HasProperty(WaterAmbient[0]))
            {
                Color night = material.HasProperty(WaterAmbient[2]) ? material.GetColor(WaterAmbient[2]) : Color.black;
                SetColor(material, WaterAmbient[0], NightBlend(material.GetColor(WaterAmbient[0]), night, amount));
                if (material.HasProperty(WaterAmbient[1]))
                    SetColor(material, WaterAmbient[1], NightBlend(material.GetColor(WaterAmbient[1]), night, amount));
            }

            return supported;
        }

        private static void SetColor(Material material, int id, Color value)
        {
            states.Add(new MaterialState { Material = material, Id = id, Color = material.GetColor(id) });
            material.SetColor(id, value);
        }

        private static void DimAtmosphere(Material material, float direct)
        {
            if (material == null || !material.HasProperty(AtmosphereIntensity) || !seen.Add(material))
                return;
            float original = material.GetFloat(AtmosphereIntensity);
            states.Add(new MaterialState { Material = material, Id = AtmosphereIntensity, Float = original, IsFloat = true });
            material.SetFloat(AtmosphereIntensity, original * direct);
        }

        internal static void Restore()
        {
            if (!applied)
                return;
            if (sunlight != null)
                sunlight.intensity = lightIntensity;
            RenderSettings.ambientIntensity = ambientIntensity;
            RenderSettings.reflectionIntensity = reflectionIntensity;
            RenderSettings.ambientProbe = probe;
            for (int i = 0; i < 3; i++)
                Shader.SetGlobalColor(GlobalAmbient[i], oldGlobals[i]);
            for (int i = states.Count - 1; i >= 0; i--)
            {
                MaterialState state = states[i];
                if (state.Material == null)
                    continue;
                if (state.IsFloat)
                    state.Material.SetFloat(state.Id, state.Float);
                else
                    state.Material.SetColor(state.Id, state.Color);
            }

            states.Clear();
            seen.Clear();
            sunlight = null;
            applied = false;
            Active = false;
        }
    }
}
