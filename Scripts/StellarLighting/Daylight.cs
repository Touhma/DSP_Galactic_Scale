// Adapted from Orbis. See LICENSE_ECLIPSES.
using System;
using UnityEngine;

namespace GalacticScale.StellarLighting
{
    // Heights are sines of elevation in the planet's local coordinate system.
    // Represent all sources with one direction, as expected by DSP's shaders.
    internal struct Daylight
    {
        double power, best;
        internal double Reference, Exposure;
        internal int Source;
        internal Vector3 Bearing;
        internal void Add(int id, int previous, Vector3 direction, double height, double flux)
        {
            if (!(height > 0) || !(flux > 0) || double.IsInfinity(flux))
                return;
            height = Math.Min(1, height);
            // Cap each source separately so a very faint star at the zenith
            // cannot lift the brightness limit for a bright sun on the horizon.
            double gain = Math.Min(1, flux / (Reference > 0 ? Reference : 1) * Exposure * Exposure);
            double contribution = gain * height * height;
            power += contribution;
            // Hysteresis affects only the bearing, never the light level.
            double score = contribution * (id == previous ? 1.12 : 1);
            if (score > best)
            {
                best = score;
                Source = id;
                Bearing = direction;
            }
        }

        internal double Height(double native)
        {
            if (!(power > 0) || !(Exposure > 0))
                return native;
            // Relative L/r² with square-root exposure. A sole companion at
            // reference flux reproduces its elevation above the twilight band.
            double h = Math.Min(1, Math.Sqrt(power));
            if (h <= native)
                return native;
            // Fade very faint sources into night instead of jumping to twilight.
            double x = Math.Min(1, h / .08);
            return native + (h - native) * x * x * (3 - 2 * x);
        }

        static double Clamp(double x, double m) => Math.Min(m, Math.Max(-m, x));
        // A small linear component lets us catch a moving primary and release
        // the camera override entirely when companions set or lighting is off.
        static double Approach(double error, double t, double tau, double maxRate)
        {
            double step = Math.Abs(error) * (1 - Math.Exp(-t / tau)) + .18 * t;
            return Clamp(error, Math.Min(step, maxRate * t));
        }

        static Vector3 Unit(Vector3 v) => v / (float)Math.Sqrt(v.sqrMagnitude);
        static Vector3 Horizontal(Vector3 v, Vector3 up) => v - up * Vector3.Dot(v, up);
        // Interpolate elevation independently. A change between opposite suns
        // must never sweep the light through the zenith or collapse it to zero.
        internal static Vector3 Step(Vector3 from, Vector3 up, Vector3 toward, double height, double dt)
        {
            double t = Math.Max(0, Math.Min(.08, dt));
            double current = Math.Asin(Clamp(Vector3.Dot(from, up), 1));
            double target = Math.Asin(Clamp(height, 1));
            double el = current + Approach(target - current, t, .30, 1.55);
            var a = Horizontal(from, up);
            var b = Horizontal(toward, up);
            if (a.sqrMagnitude < 1e-10f)
                a = b;
            if (a.sqrMagnitude < 1e-10f)
                a = Vector3.Cross(up, Math.Abs(up.y) < .85f ? Vector3.up : Vector3.right);
            a = Unit(a);
            var side = Vector3.Cross(up, a);
            double turn = 0;
            if (b.sqrMagnitude > 1e-10f)
            {
                double angle = Math.Atan2(Vector3.Dot(side, b), Vector3.Dot(a, b));
                turn = Approach(angle, t, .25, 1.45 / Math.Max(.2, Math.Cos(el)));
            }

            var tangent = a * (float)Math.Cos(turn) + side * (float)Math.Sin(turn);
            return Unit(tangent * (float)Math.Cos(el) + up * (float)Math.Sin(el));
        }
    }
}
