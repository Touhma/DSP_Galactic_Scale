using System;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticScale
{
    public static partial class GS2
    {
        private const double BinaryOrbitClearanceAU = 0.01;

        private static void AdjustBinaryCompanionPositions()
        {
            foreach (var primary in GSSettings.Stars)
            {
                if (primary.Decorative || primary.PlanetCount == 0 || string.IsNullOrEmpty(primary.BinaryCompanion))
                    continue;

                var companion = GetGSStar(primary.BinaryCompanion);
                if (companion == null || !companion.Decorative || companion.PlanetCount != 0 ||
                    !string.IsNullOrEmpty(companion.BinaryCompanion)) continue;

                var primaryData = galaxy.stars[primary.assignedIndex];
                var companionData = galaxy.stars[companion.assignedIndex];
                var offset = (companionData.uPosition - primaryData.uPosition) / 40000.0;
                var separation = offset.magnitude;
                var direction = separation > 0 ? offset / separation : new VectorLF3(1, 0, 0);
                var clearance = companionData.physicsRadius / 40000.0 + BinaryOrbitClearanceAU;
                var minimum = primaryData.physicsRadius / 40000.0 + clearance;
                var safeSeparation = FindClearBinarySeparation(primary.Planets, direction, separation, minimum, clearance);
                if (safeSeparation == separation) continue;

                companionData.uPosition = primaryData.uPosition + direction * (safeSeparation * 40000.0);
                companion.position = companionData.position = companionData.uPosition / 2400000.0;
                Log($"Moved binary companion {companion.Name} from {separation:F3} to {safeSeparation:F3} AU from {primary.Name}.");
            }
        }

        private static double FindClearBinarySeparation(GSPlanets planets, VectorLF3 direction, double separation,
            double minimum, double clearance)
        {
            var blocked = new List<(double inner, double outer)>(planets.Count);
            foreach (var planet in planets)
            {
                var padding = clearance + GetBinaryOrbitExtent(planet);
                var orbit = planet.planetData;
                var inner = orbit.orbitRadius * (1.0 - planet.OrbitEccentricity) - padding;
                var outer = orbit.orbitRadius * (1.0 + planet.OrbitEccentricity) + padding;

                var normal = orbit.runtimeOrbitRotation * Vector3.up;
                var heightPerAU = Math.Abs(direction.x * normal.x + direction.y * normal.y + direction.z * normal.z);
                if (heightPerAU > 0) outer = Math.Min(outer, padding / heightPerAU);
                if (outer > inner) blocked.Add((inner, outer));
            }

            blocked.Sort((left, right) => left.inner.CompareTo(right.inner));
            var inward = separation;
            var outward = Math.Max(separation, minimum);
            foreach (var (inner, outer) in blocked)
                if (outward > inner && outward < outer) outward = outer;

            for (var i = blocked.Count - 1; i >= 0; i--)
            {
                var (inner, outer) = blocked[i];
                if (inward > inner && inward < outer) inward = inner;
            }

            return inward >= minimum && separation - inward <= outward - separation ? inward : outward;
        }

        private static double GetBinaryOrbitExtent(GSPlanet planet)
        {
            var extent = planet.planetData.realRadius / 40000.0;
            if (planet.Moons == null) return extent;
            foreach (var moon in planet.Moons)
            {
                var apoapsis = moon.planetData.orbitRadius * (1.0 + moon.OrbitEccentricity);
                extent = Math.Max(extent, apoapsis + GetBinaryOrbitExtent(moon));
            }

            return extent;
        }
    }
}
