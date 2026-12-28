using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace GalacticScale
{
    public partial class PatchOnUIStarmap
    {
        private const double NativeZoomLimit = 45000d;
        private static readonly ConditionalWeakTable<GalaxyData, ZoomRange> ZoomRanges = new();
        private static readonly ConditionalWeakTable<Camera, ClipState> ExtendedClips = new();

        private sealed class ZoomRange
        {
            public double Limit = NativeZoomLimit;

            public ZoomRange(GalaxyData galaxy)
            {
                // Stellar centres are fixed after generation. Convert universal metres
                // to map units and allow room for a viewpoint near the cluster edge.
                foreach (var star in galaxy.stars)
                {
                    if (star == null) continue;
                    var radius = Math.Max(star.uPosition.magnitude, star.position.magnitude * 2400000d);
                    if (double.IsNaN(radius) || double.IsInfinity(radius)) continue;
                    Limit = Math.Max(Limit, Math.Min(20000000d, radius * 0.00025d * 4.5d));
                }
            }
        }

        private sealed class ClipState
        {
            public float Original;
            public float Applied;
        }

        private static double GetZoomLimit()
        {
            var galaxy = GameMain.data?.galaxy;
            if (galaxy?.stars == null || galaxy.stars.Length == 0 ||
                GS2.ActiveGenerator == null || GS2.Vanilla)
                return NativeZoomLimit;

            return ZoomRanges.GetValue(galaxy, g => new ZoomRange(g)).Limit;
        }

        [HarmonyTranspiler]
        [HarmonyPatch(typeof(StarmapCamera), "CameraControl")]
        public static IEnumerable<CodeInstruction> AdaptiveZoomLimit(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var anchors = code.Where(i => i.opcode == OpCodes.Ldc_R8 &&
                                           i.operand is double value && value == NativeZoomLimit).ToArray();
            // The comparison and assignment must change together. Keep labels and blocks.
            if (anchors.Length != 2)
            {
                GS2.Warn("Unexpected starmap distance clamp. Keeping the current zoom behavior.");
                return code;
            }

            var getter = AccessTools.Method(typeof(PatchOnUIStarmap), nameof(GetZoomLimit));
            foreach (var anchor in anchors)
            {
                anchor.opcode = OpCodes.Call;
                anchor.operand = getter;
            }
            return code;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(StarmapCamera), "RefreshCameraPose")]
        public static void AdaptiveZoomClip(Camera ___tarCam, double ___dist)
        {
            var camera = ___tarCam;
            if (camera == null) return;

            var limit = ___dist > NativeZoomLimit ? GetZoomLimit() : NativeZoomLimit;
            if (limit > NativeZoomLimit)
            {
                var clip = ExtendedClips.GetValue(camera, c => new ClipState
                {
                    Original = c.farClipPlane,
                    Applied = c.farClipPlane
                });
                if (Math.Abs(camera.farClipPlane - clip.Applied) > 1f)
                    clip.Original = camera.farClipPlane;
                camera.farClipPlane = Math.Max(clip.Original, (float)(___dist + limit));
                clip.Applied = camera.farClipPlane;
            }
            else if (ExtendedClips.TryGetValue(camera, out var previous))
            {
                // Leave a newer clip setting from another mod intact.
                if (Math.Abs(camera.farClipPlane - previous.Applied) <= 1f)
                    camera.farClipPlane = previous.Original;
                ExtendedClips.Remove(camera);
            }
        }
    }
}
