using System;

namespace GalacticScale.Generators
{
    internal static class CometOrbits
    {
        internal static void Assign(GSStar star, GSPlanet comet, int profile, float minimumOrbit, float spacing)
        {
            var rng = new System.Random(GS2.Random.Mix(GSSettings.Seed, star.Seed, 0x636f6d));
            var clearance = comet.RadiusAU + Math.Max(0.03, spacing);
            var floor = Math.Max(star.RadiusAU, minimumOrbit) + clearance;
            var inner = double.PositiveInfinity;
            foreach (var planet in star.Planets)
                inner = Math.Min(inner, planet.OrbitRadius * (1 - planet.OrbitEccentricity) - planet.SystemRadius);

            var edge = Math.Max(floor, star.OutermostOrbitRadius + clearance);
            var (axis, eccentricity) = Create(rng, profile, floor, inner, edge);
            comet.OrbitRadius = (float)axis;
            comet.OrbitEccentricity = (float)eccentricity;
            comet.OrbitArgumentOfPeriapsis = (float)(360 * rng.NextDouble());
        }

        internal static (double axis, double eccentricity) Create(System.Random rng, int profile,
            double floor, double inner, double edge)
        {
            // Mixed, exterior, inner crossing and long period follow the dropdown order.
            if (profile == 1)
            {
                var pick = rng.NextDouble();
                profile = pick < 0.3 ? 2 : pick < 0.7 ? 3 : 4;
            }

            if (profile != 2 && inner > floor && !double.IsInfinity(inner))
            {
                // Choose a periapsis from the feasible interval first, then an
                // eccentricity that actually reaches the selected orbital region.
                // Keep a small margin for conversion to the game's float elements.
                var target = profile == 3 ? inner + 0.08 : edge + 0.48;
                var minE = profile == 3 ? 0.30 : 0.70;
                var maxE = profile == 3 ? 0.65 : 0.95;
                var maximumRatio = (1 + maxE) / (1 - maxE);
                var margin = Math.Max(1e-6, inner * 1e-5);
                var lower = Math.Max(floor + margin, target / maximumRatio);
                var upper = inner - margin;
                if (lower < upper)
                {
                    var q = lower + (upper - lower) * (0.12 + 0.76 * rng.NextDouble());
                    var minRequired = Math.Max(minE, (target - q) / (target + q));
                    // An inner orbit close to the system edge may need a larger
                    // apoapsis to satisfy the minimum eccentricity of long paths.
                    var cap = Math.Max(edge * 3 + 1, upper * (1 + minE) / (1 - minE) + margin);
                    var maxAllowed = Math.Min(maxE, (cap - q) / (cap + q));
                    if (minRequired <= maxAllowed)
                    {
                        var e = minRequired + (maxAllowed - minRequired) * rng.NextDouble();
                        return (q / (1 - e), e);
                    }
                }
                // Exterior fallback only when the requested crossing is
                // geometrically infeasible within the eccentricity limits.
            }

            var exterior = 0.04 + 0.16 * rng.NextDouble();
            return ((edge + 0.48) / (1 - exterior), exterior);
        }
    }
}
