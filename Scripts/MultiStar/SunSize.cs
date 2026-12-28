// Adapted from Orbis companion-star visuals. See LICENSE_ECLIPSES.
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace GalacticScale.MultiStar
{
    // Per-renderer visual treatment; never mutate luminosity, stellar physics,
    // Dyson output, or shared material data. Restore before each native update.
    [HarmonyPatch(typeof(StarSimulator),"UpdateUniversalPosition")]
    internal static class SunSize
    {
        sealed class Disc {
            internal Vector3 BodyBase,BodyLast,HaloBase,HaloLast;
            internal float FlareBase,FlareLast;
            internal bool Body,Halo,Flare;
        }
        static readonly ConditionalWeakTable<StarSimulator,Disc> discs=new ConditionalWeakTable<StarSimulator,Disc>();
        static bool failed;
        static void Prefix(StarSimulator __instance,Renderer ___bodyRenderer,Renderer ___haloRenderer,LensFlare ___sunFlare){
            if(!discs.TryGetValue(__instance,out var state))return;
            if(state.Body&&___bodyRenderer!=null&&___bodyRenderer.transform.localScale==state.BodyLast)___bodyRenderer.transform.localScale=state.BodyBase;
            if(state.Halo&&___haloRenderer!=null&&___haloRenderer.transform.localScale==state.HaloLast)___haloRenderer.transform.localScale=state.HaloBase;
            if(state.Flare&&___sunFlare!=null&&Math.Abs(___sunFlare.brightness-state.FlareLast)<.00001f)___sunFlare.brightness=state.FlareBase;
            state.Body=state.Halo=state.Flare=false;
        }
        [HarmonyPriority(Priority.Last)]
        static void Postfix(StarSimulator __instance,StarData ___starData,Renderer ___bodyRenderer,Renderer ___haloRenderer,LensFlare ___sunFlare){
            if(failed)return;
            try{Apply(__instance,___starData,___bodyRenderer,___haloRenderer,___sunFlare);}
            catch(Exception e){failed=true;MultiLog.Warn("Companion sun visuals disabled: "+e);}
        }
        static void Apply(StarSimulator simulator,StarData s,Renderer body,Renderer halo,LensFlare flare){
            var local=GameMain.localStar;
            if(local==null||s==null||local==s||s.galaxy!=local.galaxy||s.type==EStarType.BlackHole)return;
            var model=Systems.Read(s.galaxy);if(model==null)return;
            var group=model.Find(local.index);bool companion=group!=null&&group.Ids.Contains(s.index);
            double distance=(s.uPosition-(GameMain.mainPlayer?.uPosition??local.uPosition)).magnitude;
            var state=discs.GetValue(simulator,_=>new Disc());
            float attenuation=1,bodyScale=1,haloScale=1;
            if(companion){
                // Keep compact remnants at native size.
                if(s.type!=EStarType.NeutronStar)
                {
                    // Restore Orbis-like readable discs for local companions.
                    // A small angular-size floor is limited to the local group
                    // and fades away beyond the intended system scale.
                    double au=distance/40000.0;
                    double boost=Math.Min(2.2,Math.Max(1,.003*distance/Math.Max(1,s.radius*800)));
                    double localWeight=Math.Max(0,Math.Min(1,(40-au)/20));
                    bodyScale=(float)(1+(boost-1)*localWeight);
                }
                // Limit the halo of close companions to make the two disks distinct.
                haloScale=.82f;attenuation=.90f;
            }else if(distance>240000){
                attenuation=.60f;
                haloScale=(float)Math.Sqrt(attenuation);
                // Leave the actual stellar disc at its native size.
            }
            if(body!=null&&Math.Abs(bodyScale-1)>.0001f){state.BodyBase=body.transform.localScale;state.BodyLast=state.BodyBase*bodyScale;body.transform.localScale=state.BodyLast;state.Body=true;}
            if(halo!=null&&(body==null||halo.transform!=body.transform)&&Math.Abs(haloScale-1)>.0001f){state.HaloBase=halo.transform.localScale;state.HaloLast=state.HaloBase*haloScale;halo.transform.localScale=state.HaloLast;state.Halo=true;}
            if(flare!=null&&Math.Abs(attenuation-1)>.0001f){state.FlareBase=flare.brightness;state.FlareLast=state.FlareBase*attenuation;flare.brightness=state.FlareLast;state.Flare=true;}
        }
    }
}
