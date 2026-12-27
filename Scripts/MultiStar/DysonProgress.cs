using System;
using System.Runtime.CompilerServices;
using UnityEngine;
namespace GalacticScale.MultiStar {
    internal static class DysonProgress {
        sealed class Record { internal int rockets,points,bullets,sails,idle; internal long tick=-1; }
        static readonly ConditionalWeakTable<DysonSphere,Record> records=new ConditionalWeakTable<DysonSphere,Record>();
        static float due;
        static bool failed;
        // totalStructurePoint is the plan size. Only actual node/frame
        // deliveries count as progress. Paused frames do not count as samples.
        internal static string Sample(DysonSphere s,long tick){
            var last=records.GetOrCreateValue(s);
            if(tick==last.tick)return null;
            int rockets=s.rocketCount,points=s.totalConstructedStructurePoint;
            int bullets=SailFlights.Count(s.swarm),sails=s.swarm.sailCount;
            last.idle=last.tick>=0&&tick>last.tick&&rockets>0&&last.rockets>0&&points==last.points?last.idle+1:0;
            bool report=last.rockets!=rockets||last.bullets!=bullets||last.points!=points||last.sails!=sails||last.idle%6==5;
            last.tick=tick;last.rockets=rockets;last.points=points;last.bullets=bullets;last.sails=sails;
            return report?"Dyson progress "+s.starData.name+" rockets="+rockets+" built="+points+" sailFlights="+bullets+" swarm="+sails+" idleSamples="+last.idle:null;
        }
        internal static void Update(){
            if(failed||Time.unscaledTime<due)return;
            due=Time.unscaledTime+10;
            try{
                var d=GameMain.data;var star=d?.localPlanet?.star??d?.localStar;
                var g=star==null?null:Systems.Read(star.galaxy)?.Find(star.index);
                if(g==null||d?.dysonSpheres==null)return;
                foreach(var k in g.Ids){
                    if(k<0||k>=d.dysonSpheres.Length)continue;
                    var s=d.dysonSpheres[k];if(s?.swarm==null)continue;
                    var message=Sample(s,GameMain.gameTick);
                    if(message!=null)MultiLog.Info(message);
                }
            }catch(Exception e){failed=true;MultiLog.Warn("Dyson sampling disabled: "+e.Message);}
        }
    }
}
