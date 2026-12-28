// Adapted from Orbis. See LICENSE_ECLIPSES.
using System;

namespace GalacticScale.StellarLighting
{
    internal struct DVec
    {
        internal double X, Y, Z;
        internal DVec(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        internal double Length
        {
            get
            {
                return Math.Sqrt(X * X + Y * Y + Z * Z);
            }
        }

        internal static DVec Minus(DVec a, DVec b)
        {
            return new DVec(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        }

        internal static double Dot(DVec a, DVec b)
        {
            return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }
    }

    internal static class EclipseGeometry
    {
        internal static DVec SurfacePointToward(DVec direction, double radius)
        {
            double length = direction.Length;
            if (length < 1e-12)
                return new DVec(0, radius, 0);
            return new DVec(direction.X / length * radius, direction.Y / length * radius, direction.Z / length * radius);
        }

        internal static double Clamp(double x, double min, double max)
        {
            return Math.Max(min, Math.Min(max, x));
        }

        // Area of overlap of apparent circular disks, divided by the solar disk area.
        internal static double DiskCoverage(double sunRadius, double bodyRadius, double separation)
        {
            if (sunRadius <= 0 || bodyRadius <= 0 || separation >= sunRadius + bodyRadius)
                return 0;
            if (separation <= Math.Abs(bodyRadius - sunRadius))
                return bodyRadius >= sunRadius ? 1 : bodyRadius * bodyRadius / (sunRadius * sunRadius);
            double r = sunRadius, b = bodyRadius, d = separation;
            double a = Math.Acos(Clamp((d * d + r * r - b * b) / (2 * d * r), -1, 1));
            double c = Math.Acos(Clamp((d * d + b * b - r * r) / (2 * d * b), -1, 1));
            double root = Math.Max(0, (-d + r + b) * (d + r - b) * (d - r + b) * (d + r + b));
            return Clamp((r * r * a + b * b * c - .5 * Math.Sqrt(root)) / (Math.PI * r * r), 0, 1);
        }

        internal static double Coverage(DVec observer, DVec sun, double solarRadius, DVec body, double radius)
        {
            DVec s = DVec.Minus(sun, observer), b = DVec.Minus(body, observer);
            double ds = s.Length, db = b.Length;
            if (ds <= solarRadius || db <= radius || db >= ds || radius <= 0)
                return 0;
            double cosine = Clamp(DVec.Dot(s, b) / (ds * db), -1, 1);
            if (cosine <= 0)
                return 0;
            return DiskCoverage(Math.Asin(Clamp(solarRadius / ds, 0, 1)), Math.Asin(Clamp(radius / db, 0, 1)), Math.Acos(cosine));
        }
    }
}
