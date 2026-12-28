// Adapted from Orbis. See LICENSE_ECLIPSES.
using System;

namespace GalacticScale.StellarLighting
{
    internal static class ShadowGeometry
    {
        internal const double Total = .999999;
        internal static DVec Add(DVec a, DVec b)
        {
            return new DVec(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        }

        internal static DVec Scale(DVec a, double s)
        {
            return new DVec(a.X * s, a.Y * s, a.Z * s);
        }

        // Conservative penumbra bound for the complete target planet. Used before per-panel math.
        internal static bool MayShadow(DVec planet, double radius, DVec sun, double solarRadius, DVec body, double bodyRadius)
        {
            DVec fromSun = DVec.Minus(body, sun), delta = DVec.Minus(planet, body);
            double length = fromSun.Length;
            if (length <= solarRadius || bodyRadius <= 0)
                return false;
            DVec axis = Scale(fromSun, 1 / length);
            double behind = DVec.Dot(delta, axis);
            if (behind <= -radius || behind > DVec.Minus(planet, sun).Length)
                return false;
            DVec perpendicular = DVec.Minus(delta, Scale(axis, behind));
            double penumbra = bodyRadius + Math.Max(0, behind + radius) * (solarRadius + bodyRadius) / length;
            return perpendicular.Length <= radius + penumbra;
        }

        internal static double Transmission(double coverage)
        {
            return double.IsNaN(coverage) ? 1 : coverage >= Total ? 0 : 1 - EclipseGeometry.Clamp(coverage, 0, 1);
        }
    }
}
