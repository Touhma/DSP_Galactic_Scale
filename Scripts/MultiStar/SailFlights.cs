using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
namespace GalacticScale.MultiStar {
    [HarmonyPatch(typeof(DysonSwarm), nameof(DysonSwarm.AddBullet))]
    internal static class SailFlights {
        internal static void Install(){
            var h=new Harmony("galactic-scale.multistar.sailFlight");
            try{h.CreateClassProcessor(typeof(SailFlights)).Patch();}
            catch(Exception e){h.UnpatchSelf();MultiLog.Warn("Sail lead disabled: "+e);}
        }
        // Galactic Scale scales flight time in its own prefix. Lead by that
        // final flight time, preserving native spread, velocity and orbit ID.
        [HarmonyPriority(Priority.Last)]
        internal static void Prefix(DysonSwarm __instance,ref SailBullet __0,int __1){
            var star=__instance.dysonSphere?.starData;
            if(star==null||__1<=0||!(__0.maxt>0)||float.IsInfinity(__0.maxt))return;
            var g=Systems.Read(star.galaxy)?.Find(star.index);if(g==null)return;
            int slot=g.Slot(star.index);
            var position=g.Motion.PositionAt(slot,g.Time+__0.maxt);
            var future=g.Centre*2400000.0+new VectorLF3(position.X,position.Y,position.Z)*40000.0;
            __0.uEnd+=future-star.uPosition;
        }

        sealed class Upload { internal int frame=-1;internal bool dirty;internal ERenderPlace place; }
        static readonly ConditionalWeakTable<DysonSwarm,Upload> uploads=new ConditionalWeakTable<DysonSwarm,Upload>();
        internal static int Count(DysonSwarm s)=>s==null?0:Math.Max(0,s.bulletCursor-s.bulletRecycleCursor-1);
        // Only the native camera's own swarm has its render coordinates and
        // GPU buffer refreshed by DSP. Reproject other swarms without ticking.
        internal static void Draw(DysonSphere sphere){
            var swarm=sphere.swarm;var data=sphere.gameData;
            if(swarm==null||data==null||swarm.bulletPool==null)return;
            var u=uploads.GetOrCreateValue(swarm);var place=DysonSphere.renderPlace;
            bool live=Count(swarm)>0;
            if((live||u.dirty||u.frame<0)&&(u.frame!=Time.frameCount||u.place!=place)){
                var origin=place==ERenderPlace.Starmap?UIStarmap.viewTargetStatic:data.relativePos;
                var rotation=data.relativeRot;
                int end=Math.Min(swarm.bulletCursor,swarm.bulletPool.Length);
                for(int i=1;i<end;i++){
                    ref var b=ref swarm.bulletPool[i];if(b.id!=i)continue;
                    var a=b.uBegin-origin;var z=b.uEnd-origin;
                    if(place==ERenderPlace.Starmap){b.rBegin=(Vector3)(a*.00025);b.rEnd=(Vector3)(z*.00025);}
                    else {b.rBegin=(Vector3)Maths.QInvRotateLF(rotation,a);b.rEnd=(Vector3)Maths.QInvRotateLF(rotation,z);}
                }
                swarm.RendererBullet();u.frame=Time.frameCount;u.place=place;u.dirty=live;
            }
            sphere.DrawPost();
        }
    }
}
