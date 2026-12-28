// Adapted from Orbis. See LICENSE_ECLIPSES.
using System;

namespace GalacticScale.StellarLighting
{
    internal static class PanelLightMath
    {
        internal static double Incidence(double dot) => Math.Max(0, Math.Min(1, 2.5 * dot + .8572445));
        internal static double VisibleIncidence(double dot) => dot <= 0 ? 0 : Incidence(dot) * Math.Min(1, dot / .1);
        internal static double Strength(double received, double total, double lumino) => total > 1e-12 ? Math.Max(0, lumino) * Math.Max(0, Math.Min(1, received / total)) : 0;
    }
}
