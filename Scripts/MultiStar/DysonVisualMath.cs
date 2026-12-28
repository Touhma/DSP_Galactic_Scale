using System;

namespace GalacticScale.MultiStar
{
    internal static class DysonVisualMath
    {
        internal const double Scale=.00025;
        internal static double Offset(double body,double origin)=> (body-origin)*Scale;
        internal static bool OwnsRocket(int sphereIndex,int selectedIndex)=>sphereIndex==selectedIndex;
        // An evenly spaced sample of at most budget pool slots, including the
        // final slot. Rendering never changes the pool or launches.
        internal static int Stride(int activeSlots,int budget)=>Math.Max(1,(activeSlots+Math.Max(1,budget)-1)/Math.Max(1,budget));
        internal static double Fit(double radius,double verticalHalfAngle,double aspect)
        {
            var angle=aspect<1?Math.Atan(Math.Tan(verticalHalfAngle)*Math.Max(.05,aspect)):verticalHalfAngle;
            return radius/Math.Max(.08,Math.Sin(angle))*1.12;
        }
    }
}
