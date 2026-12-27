using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
namespace GalacticScale.MultiStar {
    internal static class GroupRayPower {
        sealed class Allocation {
            internal readonly DysonSphere[] spheres=new DysonSphere[6];
            internal readonly long[] demand=new long[6], shares=new long[6], weights=new long[6];
            internal int count;internal long sum;
            internal readonly double[] received=new double[6];
        }
        static readonly ConditionalWeakTable<PlanetFactory,ConcurrentDictionary<int,Allocation>> Receivers=new ConditionalWeakTable<PlanetFactory,ConcurrentDictionary<int,Allocation>>();
        internal static void Install(){
            var h=new Harmony("galactic-scale.multistar.groupRay");
            try{
                var request=new HarmonyMethod(typeof(GroupRayPower),nameof(RequestPatch));
                h.Patch(AccessTools.Method(typeof(PowerSystem),"RequestDysonSpherePower"),transpiler:request);
                h.Patch(AccessTools.Method(typeof(GameLogic),"_power_gen_gamma_parallel"),transpiler:request);
                h.Patch(AccessTools.Method(typeof(PowerSystem),"GameTick"),transpiler:new HarmonyMethod(typeof(GroupRayPower),nameof(ResponsePatch)));
            }catch(Exception e){h.UnpatchSelf();MultiLog.Warn("Multistar ray power disabled: "+e);return;}
            var ui=new Harmony("galactic-scale.multistar.groupRayUi");
            try{ui.Patch(AccessTools.Method(typeof(UIPowerGeneratorWindow),"_OnUpdate"),postfix:new HarmonyMethod(typeof(GroupRayPower),nameof(Panel)),transpiler:new HarmonyMethod(typeof(GroupRayPower),nameof(UiPatch)));}catch(Exception e){ui.UnpatchSelf();MultiLog.Warn("Group ray display: "+e);}
        }
        static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> input,MethodBase method,string original,string replacement){
            int n=0;var ops=input.ToList();
            foreach(var op in ops){
                if(op.Calls(AccessTools.Method(typeof(PowerGeneratorComponent),original))){
                    var load=method.DeclaringType==typeof(GameLogic)?new CodeInstruction(OpCodes.Ldloc_S,ops.First(x=>x.opcode==OpCodes.Ldloc_S&&x.operand is LocalBuilder l&&l.LocalIndex==7).operand):new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(op.labels);load.blocks.AddRange(op.blocks);yield return load;
                    if(method.DeclaringType==typeof(PowerSystem))yield return new CodeInstruction(OpCodes.Ldfld,AccessTools.Field(typeof(PowerSystem),"factory"));
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(GroupRayPower),replacement));n++;
                }else yield return op;
            }
            if(n!=1)throw new InvalidOperationException("Ray power anchor "+method.Name+" count "+n);
            MultiLog.Info("Group ray power: "+method.Name);
        }
        static IEnumerable<CodeInstruction> RequestPatch(IEnumerable<CodeInstruction> input,MethodBase __originalMethod)=>Replace(input,__originalMethod,"EnergyCap_Gamma_Req",nameof(Request));
        static IEnumerable<CodeInstruction> ResponsePatch(IEnumerable<CodeInstruction> input,MethodBase __originalMethod)=>Replace(input,__originalMethod,"EnergyCap_Gamma",nameof(Response));
        static long Request(ref PowerGeneratorComponent gen,float x,float y,float z,float increase,float eta,PlanetFactory factory){
            var p=factory?.planet;var g=p==null?null:Systems.Read(p.galaxy)?.Find(p.star.index);
            if(g==null)return gen.EnergyCap_Gamma_Req(x,y,z,increase,eta);
            var allocation=Receivers.GetOrCreateValue(factory).GetOrAdd(gen.id,_=>new Allocation());
            allocation.count=0;allocation.sum=0;
            var native=gen;long best=0;PowerGeneratorComponent bestState=gen;double total=0;
            var spheres=factory.gameData.dysonSpheres;
            // Each individual ray path uses the vanilla horizon / lens /
            // radius calculation, but only one receiver capacity is created.
            foreach(int idx in g.Ids){
                if(idx<0||idx>=spheres.Length||allocation.count>=allocation.spheres.Length)continue;
                var s=spheres[idx];if(s==null||s.energyGenCurrentTick<=0)continue;
                var d=s.starData.uPosition-p.uPosition;double distance=d.magnitude;if(distance<=1)continue;
                var dir=Quaternion.Inverse(p.runtimeRotation)*(Vector3)d.normalized;
                var probe=native;long demand=probe.EnergyCap_Gamma_Req(dir.x,dir.y,dir.z,s.grossRadius/(float)distance,eta);
                if(demand<=0)continue;
                int j=allocation.count++;allocation.spheres[j]=s;allocation.demand[j]=demand;allocation.shares[j]=0;total+=Math.Min(demand,s.energyGenCurrentTick);
                if(demand>best){best=demand;bestState=probe;}
            }
            if(best<=0||total<=0){
                gen.EnergyCap_Gamma_Req(0,0,0,0,eta);
                gen.capacityCurrentTick=0;gen.currentStrength=0;gen.warmupSpeed=-4f/72000f;return 0;
            }
            gen=bestState;
            // Sum generation only once, split requested power across visible
            // sources; never exceed one native receiver's maximum demand.
            for(int j=0;j<allocation.count;j++){allocation.weights[j]=Math.Max(0,allocation.spheres[j].energyGenCurrentTick);allocation.demand[j]=Math.Min(allocation.demand[j],allocation.weights[j]);}
            DysonTransferMath.Allocate(best,allocation.demand,allocation.shares,allocation.count,allocation.weights);
            for(int j=0;j<allocation.count;j++)if(allocation.shares[j]>0)Interlocked.Add(ref allocation.spheres[j].energyReqCurrentTick,allocation.shares[j]);
            // Store full demand as denominator so partial supply does not create energy.
            allocation.sum=best;
            return 0; // original aggregate owner-star request has already been apportioned
        }
        static IEnumerable<CodeInstruction> UiPatch(IEnumerable<CodeInstruction> input){
            var ops=input.ToList();
            var resp=AccessTools.PropertyGetter(typeof(DysonSphere),"energyRespCoef");
            var getter=AccessTools.PropertyGetter(typeof(PlanetFactory),"dysonSphere");
            foreach(var op in ops){
                string replacement=null;
                if(op.Calls(getter))replacement=nameof(UiSphere);
                else if(op.Calls(resp)){
                    var load=new CodeInstruction(OpCodes.Ldloc_0);load.labels.AddRange(op.labels);load.blocks.AddRange(op.blocks);yield return load;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldfld,AccessTools.Field(typeof(UIPowerGeneratorWindow),"factory"));
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(GroupRayPower),nameof(UiCoef)));continue;
                }else if(op.opcode==OpCodes.Ldfld&&Equals(op.operand,AccessTools.Field(typeof(DysonSphere),"energyReqCurrentTick")))replacement=nameof(UiDemand);
                else if(op.opcode==OpCodes.Ldfld&&Equals(op.operand,AccessTools.Field(typeof(DysonSphere),"energyGenCurrentTick")))replacement=nameof(UiGeneration);
                if(replacement!=null){op.opcode=OpCodes.Call;op.operand=AccessTools.Method(typeof(GroupRayPower),replacement);}
                yield return op;
            }
        }
        static DysonSphere UiSphere(PlanetFactory f){
            var own=f?.dysonSphere;if(own!=null)return own;
            var g=Systems.Read(f?.planet?.galaxy)?.Find(f.planet.star.index);
            if(g!=null)foreach(int id in g.Ids){var s=f.gameData.dysonSpheres[id];if(s!=null)return s;}return null;
        }
        static long UiTotal(DysonSphere sphere,bool demand){
            var g=Systems.Read(sphere.starData.galaxy)?.Find(sphere.starData.index);
            if(g==null)return demand?sphere.energyReqCurrentTick:sphere.energyGenCurrentTick;
            long total=0;foreach(int i in g.Ids){var s=sphere.gameData.dysonSpheres[i];if(s!=null)total+=demand?s.energyReqCurrentTick:s.energyGenCurrentTick;}return total;
        }
        static long UiDemand(DysonSphere s)=>UiTotal(s,true);
        static long UiGeneration(DysonSphere s)=>UiTotal(s,false);
        static float UiCoef(DysonSphere s,PowerGeneratorComponent gen,PlanetFactory f)=>Coefficient(gen.id,s.energyRespCoef,f);
        static float Coefficient(int id,float native,PlanetFactory factory){
            if(factory==null||!Receivers.TryGetValue(factory,out var map)||!map.TryGetValue(id,out var a))return native;
            double delivered=0;for(int j=0;j<a.count;j++)delivered+=a.shares[j]*Math.Max(0,Math.Min(1,a.spheres[j].energyRespCoef));
            return a.sum>0?(float)Math.Max(0,Math.Min(1,delivered/a.sum)):0;
        }
        static long Response(ref PowerGeneratorComponent gen,float native,PlanetFactory factory){
            if(factory==null||!Receivers.TryGetValue(factory,out var map)||!map.TryGetValue(gen.id,out var a))return gen.EnergyCap_Gamma(native);
            // Snapshot the contributions at the actual grant, before the next
            // tick resets the sphere counters. One native receiver, one limit.
            double gross=0;
            for(int j=0;j<a.count;j++){
                double share=a.shares[j]*(double)Math.Max(0,Math.Min(1,a.spheres[j].energyRespCoef));
                a.received[j]=share;gross+=share;
            }
            var ret=gen.EnergyCap_Gamma(a.sum>0?(float)Math.Min(1,gross/a.sum):0);
            double scale=gross>0?60.0*gen.capacityCurrentTick/gross:0;
            for(int j=0;j<a.count;j++)a.received[j]*=scale;
            return ret;
        }
        static readonly DysonStrip strip=new DysonStrip();
        static bool failed;
        static string MW(double watts)=>(watts/1e6).ToString("0.##")+" MW";
        static void Panel(UIPowerGeneratorWindow __instance,PlanetFactory ___factory,PowerSystem ___powerSystem){
            if(failed)return;
            try{
                int id=__instance.generatorId;var pool=___powerSystem?.genPool;
                var p=___factory?.planet;var g=p==null?null:Systems.Read(p.galaxy)?.Find(p.star.index);
                if(g==null||pool==null||id<=0||id>=pool.Length||pool[id].id!=id||!pool[id].gamma){
                    strip.Hide();return;
                }
                var detail=new System.Text.StringBuilder();double watts=0;
                if(Receivers.TryGetValue(___factory,out var map)&&map.TryGetValue(id,out var a)){
                    int count=a.count;
                    for(int j=0;j<count;j++){
                        double part=a.received[j];if(part<=0||a.spheres[j]==null)continue;
                        int slot=g.Slot(a.spheres[j].starData.index);if(slot<0)continue;
                        watts+=part;if(detail.Length!=0)detail.Append("    ·    ");
                        detail.Append((char)('A'+slot)).Append("  ").Append(MW(part));
                    }
                }
                strip.Show(__instance,"Received power   /   "+MW(watts),
                    detail.Length==0?"No contribution from Dyson spheres":detail.ToString());
            }catch(Exception e){strip.Hide();failed=true;MultiLog.Warn("Ray display: "+e.Message);}
        }
    }
}
