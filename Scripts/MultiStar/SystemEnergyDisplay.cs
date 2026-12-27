using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace GalacticScale.MultiStar {
    // Replace only read-side UI metrics in existing editor power displays.
    // Never write to sphere fields or modify allocation or launch destinations.
    internal static class SystemEnergyDisplay {
        internal static void Install(){
            var h=new Harmony("galactic-scale.multistar.dyson.systemenergy");
            try {
                var methods=new[]{AccessTools.Method(typeof(UIDEOverview),"_OnUpdate"),AccessTools.Method(typeof(UIDESphereInfo),"_OnUpdate"),AccessTools.Method(typeof(UIDEPowerDesc),"UpdateUI")};
                if(methods.Any(m=>m==null))throw new MissingMethodException("Dyson energy UI");
                foreach(var m in methods)h.Patch(m,transpiler:new HarmonyMethod(typeof(SystemEnergyDisplay),nameof(Reads)));
            }catch(Exception e){h.UnpatchSelf();MultiLog.Warn("System energy display unavailable: "+e.Message);}
        }
        static long Sum(DysonSphere s,Func<DysonSphere,long> read){
            if(s==null)return 0;
            if(!MultiDyson.SystemEnergyActive(s))return read(s);
            var g=Systems.Read(s.starData.galaxy)?.Find(s.starData.index);
            var items=s.gameData?.dysonSpheres;
            if(g==null||items==null)return read(s);
            long count=0;
            foreach(int i in g.Ids.Distinct()){
                if(i<0||i>=items.Length||items[i]==null)continue;
                long val=Math.Max(0,read(items[i]));
                count=val>long.MaxValue/60-count?long.MaxValue/60:count+val;
            }
            return count;
        }
        static long Gen(DysonSphere s)=>Sum(s,x=>x.energyGenCurrentTick);
        static long Req(DysonSphere s)=>Sum(s,x=>x.energyReqCurrentTick);
        static long Original(DysonSphere s)=>Sum(s,x=>x.energyGenOriginalCurrentTick);
        static long Swarm(DysonSphere s)=>Sum(s,x=>x.energyGenCurrentTick_Swarm);
        static long Layers(DysonSphere s)=>Sum(s,x=>x.energyGenCurrentTick_Layers);
        static IEnumerable<CodeInstruction> Reads(IEnumerable<CodeInstruction> code,MethodBase __originalMethod){
            int count=0;
            foreach(var op in code){
                string method=null;
                if(op.opcode==OpCodes.Ldfld&&op.operand is FieldInfo f&&f.DeclaringType==typeof(DysonSphere)){
                    switch(f.Name){case "energyGenCurrentTick":method=nameof(Gen);break;case "energyReqCurrentTick":method=nameof(Req);break;case "energyGenOriginalCurrentTick":method=nameof(Original);break;}
                }else if(op.operand is MethodInfo m&&m.DeclaringType==typeof(DysonSphere)){
                    if(m.Name=="get_energyGenCurrentTick_Swarm")method=nameof(Swarm);
                    if(m.Name=="get_energyGenCurrentTick_Layers")method=nameof(Layers);
                }
                if(method!=null){op.opcode=OpCodes.Call;op.operand=AccessTools.Method(typeof(SystemEnergyDisplay),method);count++;}
                yield return op;
            }
            MultiLog.Info("System energy "+__originalMethod.DeclaringType.Name+": "+count+" UI reads.");
        }
    }
}
