using System;
namespace GalacticScale.MultiStar {
    internal static class DysonTransferMath {
        internal static double ClosingStep(double radius,double movement){
            return Math.Max(2800.0*Math.Max(1,Math.Pow(Math.Max(0,radius)/10000,.4))/60,movement*1.15);
        }
        internal static double Fill(double flux,double exposure,double primaryHeight){
            double x=Math.Sqrt(Math.Max(0,flux))*Math.Max(0,exposure);
            return .34*x/(.44+x)*(1-.7*Math.Max(0,Math.Min(1,primaryHeight)));
        }
        internal static double Blend(double dt)=>1-Math.Exp(-Math.Min(.1,Math.Max(0,dt))/.72);
        internal static double Follow(double distance,double radius){
            double x=Math.Min(1,Math.Max(0,distance/Math.Max(1000,2*radius)));
            return 1-x*x*(3-2*x);
        }
        // Distribute no more than one receiver's request, and cap each
        // source by its own visibility-limited and generation-limited amount.
        internal static void Allocate(long request,long[] limits,long[] result,int count,long[] weights=null){
            double total=0;for(int i=0;i<count;i++)total+=Math.Max(0,weights==null?limits[i]:weights[i]);
            long left=Math.Max(0,request);
            for(int i=0;i<count;i++){
                result[i]=total>0?Math.Min(left,Math.Min(limits[i],(long)(request*((weights==null?limits[i]:weights[i])/total)))):0;
                left-=result[i];
            }
            for(int i=0;i<count&&left>0;i++){long n=Math.Min(left,Math.Max(0,limits[i]-result[i]));result[i]+=n;left-=n;}
        }
    }
}
