using System;
using System.Collections.Generic;

namespace GalacticScale.MultiStar
{
    internal struct Point
    {
        public readonly double X,Y,Z;
        public Point(double x,double y,double z){X=x;Y=y;Z=z;}
        public double D2(Point p) => (X-p.X)*(X-p.X)+(Y-p.Y)*(Y-p.Y)+(Z-p.Z)*(Z-p.Z);
        public double R2 => X*X+Y*Y+Z*Z;
    }

    // Only pure calculations. No game state, frame time or platform-specific random seed.
    internal static class Cosmos
    {
        const double Tau=2*Math.PI;
        public static int Mix(int a,int b)
        {
            unchecked {
                uint x=(uint)a ^ ((uint)b * 0x9e3779b9u);
                x=(x^(x>>16))*0x7feb352du;
                x=(x^(x>>15))*0x846ca68bu;
                return (int)((x^(x>>16))&0x7fffffff);
            }
        }
        public static double Flux(double lum,double au) =>
            Math.Max(0,lum)/Math.Max(1e-8,au*au);
    }
    internal static class Hierarchy
    {
        internal static int Count(Random r,int left,int chance,int forced)
        {
            if(left<2)return left;
            if(forced>0)return Math.Min(left,forced);
            if(r.Next(100)>=chance)return 1;
            int roll=r.Next(100);
            int size=roll<62?2:roll<85?3:roll<94?4:roll<98?5:6;
            if(chance==100&&left==size+1&&size<6)size++;
            return Math.Min(left,size);
        }
    }
    internal static class Dynamics
    {
        internal static double Period(double a,double mass)=>Math.Max(90,Math.Min(2e7,3600*a*Math.Sqrt(a/Math.Max(.00000001,mass))));
    }
}
