using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using GalacticScale;
using HarmonyLib;

namespace GalacticScale.MultiStar {
    // All substitutions happen in UI methods only. Never assign StarData.planets,
    // modify resource amounts, or redirect the simulation to a different owner.
    internal static class GroupResourceUi {
        static IEnumerable<StarData> Owners(StarData star){
            var group=Systems.Read(star?.galaxy)?.Find(star.index);
            if(group==null){if(star!=null)yield return star;yield break;}
            foreach(int i in group.Ids){var s=star.galaxy.stars[i];if(s!=null&&s.planetCount>0)yield return s;}
        }
        internal static bool Scanned(StarData star){
            if(Systems.Read(star?.galaxy)?.Find(star.index)==null)return star!=null&&star.scanned;
            return Owners(star).All(s=>s.scanned);
        }
        internal static void ScanNative(StarData star){
            if(Systems.Read(star?.galaxy)?.Find(star.index)==null){PlanetModelingManager.RequestScanStar(star);return;}
            Scan(star);
        }
        internal static void Scan(StarData star){
            foreach(var s in Owners(star))if(!s.scanned)Modeler.RequestScanStarPriority(s);
        }
        internal static bool Amounts(StarData star,ref long[] values,HashSet<int> hashes,int filter){
            if(Systems.Read(star?.galaxy)?.Find(star.index)==null)return star.CalcVeinAmounts(ref values,hashes,filter);
            if(values==null)values=new long[64];Array.Clear(values,0,values.Length);
            bool ok=true;long[] local=new long[values.Length];
            foreach(var s in Owners(star)){
                Array.Clear(local,0,local.Length);
                hashes?.Clear();ok=s.CalcVeinAmounts(ref local,hashes,filter)&&ok;
                if(local==null)continue;
                if(local.Length>values.Length)Array.Resize(ref values,local.Length);
                for(int i=0;i<local.Length;i++)values[i]+=local[i];
            }
            return ok;
        }
        internal static bool Counts(StarData star,ref int[] values,HashSet<int> hashes,int filter){
            if(Systems.Read(star?.galaxy)?.Find(star.index)==null)return star.CalcVeinCounts(ref values,hashes,filter);
            if(values==null)values=new int[64];Array.Clear(values,0,values.Length);
            bool ok=true;int[] local=new int[values.Length];
            foreach(var s in Owners(star)){
                Array.Clear(local,0,local.Length);
                hashes?.Clear();ok=s.CalcVeinCounts(ref local,hashes,filter)&&ok;
                if(local==null)continue;
                if(local.Length>values.Length)Array.Resize(ref values,local.Length);
                for(int i=0;i<local.Length;i++)values[i]+=local[i];
            }
            return ok;
        }
        internal static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> input,MethodBase __originalMethod){
            int count=0;
            foreach(var ins in input){
                MethodInfo replacement=null;
                if(ins.opcode==OpCodes.Ldfld&&ins.operand is FieldInfo f&&f.DeclaringType==typeof(StarData)){
                    if(f.Name=="planets")replacement=AccessTools.Method(typeof(SystemView),"Planets");
                    else if(f.Name=="planetCount")replacement=AccessTools.Method(typeof(SystemView),"Count");
                }
                else if((ins.opcode==OpCodes.Call||ins.opcode==OpCodes.Callvirt)&&ins.operand is MethodInfo m){
                    if(m.DeclaringType==typeof(StarData)){
                        if(m.Name=="CalcVeinAmounts")replacement=AccessTools.Method(typeof(GroupResourceUi),"Amounts");
                        if(m.Name=="CalcVeinCounts")replacement=AccessTools.Method(typeof(GroupResourceUi),"Counts");
                        if(m.Name=="get_scanned")replacement=AccessTools.Method(typeof(GroupResourceUi),"Scanned");
                    }
                    else if(m.DeclaringType==typeof(Modeler)&&m.Name=="RequestScanStarPriority")replacement=AccessTools.Method(typeof(GroupResourceUi),"Scan");
                    else if(m.DeclaringType==typeof(PlanetModelingManager)&&m.Name=="RequestScanStar")replacement=AccessTools.Method(typeof(GroupResourceUi),"ScanNative");
                }
                if(replacement!=null){ins.opcode=OpCodes.Call;ins.operand=replacement;count++;}
                yield return ins;
            }
            MultiLog.Info("MultiStar recursos V: "+__originalMethod.Name+" "+count+" consultas compartidas");
        }
        internal static void Install(Harmony h){
            var trans=new HarmonyMethod(typeof(GroupResourceUi),nameof(Transpile));
            foreach(var method in new[]{AccessTools.Method(typeof(UIStarDetail),"OnStarDataSet"),AccessTools.Method(typeof(UIStarDetail),"RefreshDynamicProperties"),
                AccessTools.Method(typeof(GS2).Assembly.GetType("GalacticScale.PatchOnUIStarDetail"),"OnStarDataSet2")}){
                if(method==null)continue;
                try{h.Patch(method,transpiler:trans);}catch(Exception e){MultiLog.Warn("MultiStar recursos V: "+method.Name+" "+e);}
            }
        }
    }
}
