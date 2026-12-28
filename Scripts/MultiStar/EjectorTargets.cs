using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
namespace GalacticScale.MultiStar {
    internal static class EjectorTargets {
        static UIEjectorWindow window;
        static PlanetFactory windowFactory;
        static bool failed;
        sealed class Observation {internal long key;internal int shots;}
        static volatile Observation watching;
        static void Fired(ref EjectorComponent e){
            var obs=watching;
            if(obs!=null&&obs.key==Key(ref e))System.Threading.Interlocked.Increment(ref obs.shots);
        }
        [HarmonyPatch(typeof(UIEjectorWindow),"_OnClose")]
        static class Close {
            static void Postfix(){watching=null;window=null;windowFactory=null;strip.Hide();}
        }
        static readonly DysonStrip strip=new DysonStrip(Choose);
        static void ResetTarget(ref EjectorComponent e,int orbit){
            e.SetOrbit(orbit);SetSearch(ref e,e.autoOrbit);
        }
        static bool Valid(DysonSwarm s,int id)=>id>0&&s?.orbits!=null&&id<s.orbitCursor&&id<s.orbits.Length&&s.orbits[id].id==id&&s.orbits[id].enabled;
        delegate void SearchSetter(ref EjectorComponent e,bool value);
        static readonly SearchSetter SetSearch=MakeSearchSetter();
        static SearchSetter MakeSearchSetter(){
            var f=typeof(EjectorComponent).GetField("needFindNextOrbit",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
            var dm=new DynamicMethod("MultiStarEjectorSearch",typeof(void),new[]{typeof(EjectorComponent).MakeByRefType(),typeof(bool)},typeof(EjectorComponent),true);
            var il=dm.GetILGenerator();il.Emit(OpCodes.Ldarg_0);il.Emit(OpCodes.Ldarg_1);il.Emit(OpCodes.Stfld,f);il.Emit(OpCodes.Ret);
            return (SearchSetter)dm.CreateDelegate(typeof(SearchSetter));
        }
        static long Key(ref EjectorComponent e)=>((long)e.planetId<<32)|(uint)e.entityId;
        static DysonSphere Sphere(GameData data,int idx)=>data?.dysonSpheres!=null&&idx>=0&&idx<data.dysonSpheres.Length?data.dysonSpheres[idx]:null;
        static int Selection(Systems m,ref EjectorComponent e)=>m.EjectorRoutes.TryGetValue(Key(ref e),out int id)?id:-1;
        static bool Orbits(DysonSwarm s){
            if(s?.orbits==null)return false;
            for(int i=1;i<Math.Min(s.orbitCursor,s.orbits.Length);i++)if(s.orbits[i].id==i&&s.orbits[i].enabled)return true;
            return false;
        }
        // Per-building choice. Automatic mode can evaluate all companion stars.
        // Keep the current target while it is a useful candidate.
        static DysonSwarm Pick(ref EjectorComponent e,GameData data,long tick){
            var p=data?.galaxy?.PlanetById(e.planetId);var m=Systems.Read(p?.galaxy);var g=p==null?null:m?.Find(p.star.index);
            if(g==null)return p==null?null:Sphere(data,p.star.index)?.swarm;
            int selected=Selection(m,ref e);
            if(selected>=0&&Array.IndexOf(g.Ids,selected)>=0)return Sphere(data,selected)?.swarm;
            var cache=Runtime.GetOrCreateValue(m);
            long key=Key(ref e);
            bool cached=cache.TryGetValue(key,out int previous);
            var prior=cached?Sphere(data,previous)?.swarm:null;
            if(!e.autoOrbit)return prior??Sphere(data,p.star.index)?.swarm;
            if(Orbits(prior)&&(tick==0||tick%30!=e.id%30))return prior;
            var rotation=p.runtimeRotation*e.localRot;
            var origin=p.uPosition+(VectorLF3)(p.runtimeRotation*(e.localPosN*(e.localAlt+e.pivotY)));
            float best=float.NegativeInfinity;DysonSwarm result=null;
            foreach(int i in g.Ids){
                var s=Sphere(data,i);var swarm=s?.swarm;if(!Orbits(swarm))continue;
                var d=s.starData.uPosition-origin;float score=float.NegativeInfinity;
                for(int o=1;o<Math.Min(swarm.orbitCursor,swarm.orbits.Length);o++){
                    var orbit=swarm.orbits[o];if(orbit.id!=o||!orbit.enabled)continue;
                    var aim=d+VectorLF3.Cross((VectorLF3)orbit.up,d).normalized*orbit.radius;
                    float h=(Quaternion.Inverse(rotation)*(Vector3)aim.normalized).y;
                    // Same 5–60 degree pitch range as the native launcher.
                    float candidate=h>=.08715574f&&h<=.8660254f?2-Math.Abs(h-.48f): -Math.Abs(h-.48f);
                    score=Math.Max(score,candidate);
                }
                // Rotate preference after a blocked interval, while a working
                // launcher stays on its current star instead of jittering.
                if(cached&&i==previous&&score>0&&(int)e.targetState==1&&Valid(swarm,e.runtimeOrbitId))return swarm;
                else if(cached&&i==previous&&(int)e.targetState==2)score-=1;
                else if(g.Ids[(int)((tick/120+e.id)%g.Ids.Length)]==i)score+=.1f;
                if(score>best){best=score;result=swarm;}
            }
            return result??Sphere(data,p.star.index)?.swarm;
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Systems,ConcurrentDictionary<long,int>> Runtime=new System.Runtime.CompilerServices.ConditionalWeakTable<Systems,ConcurrentDictionary<long,int>>();
        [HarmonyPatch(typeof(EjectorComponent),nameof(EjectorComponent.InternalUpdate))]
        static class Update {
            static bool Prefix(ref EjectorComponent __instance,long __1,ref DysonSwarm __2,ref uint __result){
                var data=GameMain.data;var p=data?.galaxy?.PlanetById(__instance.planetId);var m=Systems.Read(p?.galaxy);
                if(p==null||m?.Find(p.star.index)==null)return true;
                var s=Pick(ref __instance,data,__1);
                // Never fall back to the silo target: an absent selected sphere
                // has no valid orbit. The UI creates it on explicit selection.
                if(s?.orbits==null){__instance.runtimeOrbitId=0;__instance.targetState=0;__result=0;return false;}
                var cache=Runtime.GetOrCreateValue(m);long key=Key(ref __instance);int next=s.dysonSphere.starData.index;
                bool known=cache.TryGetValue(key,out int last);
                if(!known||last!=next){
                    if(known&&last!=next)ResetTarget(ref __instance,0);
                    cache[key]=next;
                }
                if(__instance.orbitId!=0&&!Valid(s,__instance.orbitId))__instance.orbitId=0;
                if(!Valid(s,__instance.runtimeOrbitId))__instance.runtimeOrbitId=0;
                if(!Valid(s,__instance.findingOrbitId))__instance.findingOrbitId=0;
                if(!__instance.autoOrbit||__instance.runtimeOrbitId==0&&!Orbits(s))SetSearch(ref __instance,false);
                __2=s;return true;
            }
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> input){
                var ops=input.ToList();var planet=AccessTools.Field(typeof(EjectorComponent),"planetId");
                // The first /100*100 is the target star astro; two collision
                // loops also use it, so retain source indices at those sites.
                int i=ops.FindIndex(x=>x.opcode==OpCodes.Ldfld&&Equals(x.operand,planet));
                if(i<0||ops[i+2].opcode!=OpCodes.Div||ops[i+4].opcode!=OpCodes.Mul)throw new InvalidOperationException("Ejector astro anchor");
                var start=new CodeInstruction(OpCodes.Ldarg_3);start.labels.AddRange(ops[i].labels);start.blocks.AddRange(ops[i].blocks);
                ops.RemoveRange(i,5);ops.InsertRange(i,new[]{start,new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(EjectorTargets),nameof(TargetAstro)))});
                // Replace loads of target-local V4 used to start the two source
                // collision scans (V4 + 1). Do not alter the star position load.
                int n=0;
                for(int j=0;j+2<ops.Count;j++)if(ops[j].opcode==OpCodes.Ldloc_S&&ops[j].operand is LocalBuilder lb&&lb.LocalIndex==4&&ops[j+1].opcode==OpCodes.Ldc_I4_1&&ops[j+2].opcode==OpCodes.Add){
                    var op=new CodeInstruction(OpCodes.Ldarg_0);op.labels.AddRange(ops[j].labels);op.blocks.AddRange(ops[j].blocks);ops[j]=op;ops.Insert(j+1,new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(EjectorTargets),nameof(SourceAstro))));n++;j++;
                }
                // Observe the native launch once, without touching its parameters,
                // return value, inventory or timing. Never infer shots from swarm size.
                int launch=ops.FindIndex(x=>x.Calls(AccessTools.Method(typeof(DysonSwarm),"AddBullet")));
                if(launch>=0&&launch+1<ops.Count&&ops[launch+1].opcode==OpCodes.Pop)
                    ops.InsertRange(launch+2,new[]{new CodeInstruction(OpCodes.Ldarg_0),new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(EjectorTargets),nameof(Fired)))});
                MultiLog.Info("Ejector target astro; source collision scans retained: "+n);
                return ops;
            }
        }
        static int TargetAstro(ref EjectorComponent e,DysonSwarm swarm)=>swarm?.dysonSphere?.starData?.astroId??SourceAstro(ref e);
        static int SourceAstro(ref EjectorComponent e)=>e.planetId/100*100;
        [HarmonyPatch]
        static class Window {
            static IEnumerable<MethodBase> TargetMethods(){
                foreach(string n in new[]{"_OnUpdate","OnSetOrbit","OnEjectorIdChange"})yield return AccessTools.Method(typeof(UIEjectorWindow),n);
            }
            static void Prefix(UIEjectorWindow __instance,PlanetFactory ___factory,ref DysonSwarm ___dysonSwarm){
                window=__instance;windowFactory=___factory;
                int id=__instance.ejectorId;var pool=___factory?.factorySystem?.ejectorPool;
                if(pool==null||id<=0||id>=pool.Length||pool[id].id!=id)return;
                if(Systems.Read(___factory.planet.galaxy)?.Find(___factory.planet.star.index)==null)return;
                ___dysonSwarm=Pick(ref pool[id],___factory.gameData,0);
            }
        }
        [HarmonyPatch(typeof(UIEjectorWindow),"OnApplyPlanetButtonClick")]
        static class Apply {
            static void Postfix(UIEjectorWindow __instance,PlanetFactory ___factory){
                var f=___factory?.factorySystem;var m=Systems.Read(___factory?.planet?.galaxy);
                int id=__instance.ejectorId;if(f==null||m?.Find(___factory.planet.star.index)==null||id<=0||id>=f.ejectorPool.Length||f.ejectorPool[id].id!=id)return;
                ref var e=ref f.ejectorPool[id];int target=Selection(m,ref e);if(target<0&&!e.autoOrbit)target=Pick(ref e,___factory.gameData,0)?.dysonSphere.starData.index??___factory.planet.star.index;
                for(int i=1;i<f.ejectorCursor;i++)if(i!=id&&f.ejectorPool[i].id==i){
                    ref var other=ref f.ejectorPool[i];m.EjectorRoutes[Key(ref other)]=target;other.autoOrbit=e.autoOrbit;
                    Runtime.GetOrCreateValue(m).TryRemove(Key(ref other),out _);
                    ResetTarget(ref other,e.orbitId);
                }
            }
        }
        [HarmonyPatch(typeof(UIEjectorWindow),"OnSetOrbit")]
        static class Manual {
            static void Postfix(UIEjectorWindow __instance,PlanetFactory ___factory,DysonSwarm ___dysonSwarm,int __0){
                var pool=___factory?.factorySystem?.ejectorPool;var m=Systems.Read(___factory?.planet?.galaxy);int id=__instance.ejectorId;
                if(m==null||pool==null||m.Find(___factory.planet.star.index)==null||id<=0||id>=pool.Length||pool[id].id!=id||___dysonSwarm==null||(__0>0&&!Valid(___dysonSwarm,__0)))return;
                ref var e=ref pool[id];e.autoOrbit=false;SetSearch(ref e,false);
                m.EjectorRoutes[Key(ref e)]=___dysonSwarm.dysonSphere.starData.index;
            }
        }
        // The entity and component pools reuse IDs. Forget both the stored
        // choice and the last automatic target while the original key is known.
        static void Forget(FactorySystem factory,int id){
            var pool=factory?.ejectorPool;
            if(pool==null||id<=0||id>=pool.Length||pool[id].id!=id)return;
            ref var e=ref pool[id];
            if(e.entityId<=0||e.planetId<=0)return;
            var model=Systems.Read(factory.planet?.galaxy);
            if(model==null)return;
            long key=Key(ref e);
            model.EjectorRoutes.TryRemove(key,out _);
            if(Runtime.TryGetValue(model,out var cache))cache.TryRemove(key,out _);
            if(watching?.key==key&&windowFactory?.factorySystem==factory)watching=null;
        }
        [HarmonyPatch(typeof(FactorySystem),nameof(FactorySystem.RemoveEjectorComponent))]
        static class Demolished {
            static void Prefix(FactorySystem __instance,int __0)=>Forget(__instance,__0);
        }
        // New construction can also reuse an ID released before this upgrade.
        // Factory imports restore the pool directly, leaving existing routes intact.
        [HarmonyPatch(typeof(FactorySystem),nameof(FactorySystem.NewEjectorComponent))]
        static class Built {
            static void Postfix(FactorySystem __instance,int __result)=>Forget(__instance,__result);
        }
        internal static void Install(){
            var h=new Harmony("galactic-scale.multistar.ejectorTarget");
            try{foreach(var t in new[]{typeof(Update),typeof(Window),typeof(Apply),typeof(Manual),typeof(Auto),typeof(Display),typeof(Close),typeof(Demolished),typeof(Built)})h.CreateClassProcessor(t).Patch();}
            catch(Exception e){h.UnpatchSelf();MultiLog.Warn("Ejector targets disabled: "+e);}
        }
        [HarmonyPatch(typeof(UIEjectorWindow),"OnClickAutoOrbitSwitchButton")]
        static class Auto {
            static void Postfix(UIEjectorWindow __instance,PlanetFactory ___factory,DysonSwarm ___dysonSwarm){
                var pool=___factory?.factorySystem?.ejectorPool;var m=Systems.Read(___factory?.planet?.galaxy);int id=__instance.ejectorId;
                if(pool==null||id<=0||id>=pool.Length||pool[id].id!=id||m?.Find(___factory.planet.star.index)==null)return;
                ref var e=ref pool[id];
                if(!e.autoOrbit){
                    int star=___dysonSwarm?.dysonSphere.starData.index??___factory.planet.star.index;
                    m.EjectorRoutes[Key(ref e)]=star;
                    ResetTarget(ref e,Valid(___dysonSwarm,e.runtimeOrbitId)?e.runtimeOrbitId:0);
                }else SetSearch(ref e,true);
            }
        }
        static void Choose(int slot){
            if(window==null||!window.active||windowFactory==null)return;
            var p=windowFactory.planet;var m=Systems.Read(p?.galaxy);var g=p==null?null:m?.Find(p.star.index);
            var pool=windowFactory.factorySystem.ejectorPool;int id=window.ejectorId;
            if(g==null||slot>=g.Ids.Length||id<=0||id>=pool.Length||pool[id].id!=id)return;
            ref var e=ref pool[id];var data=windowFactory.gameData;
            int star=slot<0?-1:g.Ids[slot];
            if(star>=0&&Sphere(data,star)==null)data.CreateDysonSphere(star);
            if(star>=0&&Sphere(data,star)?.swarm==null)return;
            if(star<0)e.autoOrbit=true;
            else if(star==Selection(m,ref e))return;
            m.EjectorRoutes[Key(ref e)]=star;
            Runtime.GetOrCreateValue(m).TryRemove(Key(ref e),out _);
            ResetTarget(ref e,0);
        }
        [HarmonyPatch(typeof(UIEjectorWindow),"_OnUpdate")]
        static class Display {
            static void Postfix(UIEjectorWindow __instance,PlanetFactory ___factory,DysonSwarm ___dysonSwarm,UISwitch ___autoOrbitSwitch){
                if(failed)return;
                try{
                    int id=__instance.ejectorId;var p=___factory?.planet;var m=Systems.Read(p?.galaxy);var g=p==null?null:m?.Find(p.star.index);
                    var pool=___factory?.factorySystem?.ejectorPool;
                    if(g==null||pool==null||id<=0||id>=pool.Length||pool[id].id!=id){strip.Hide();return;}
                    ref var e=ref pool[id];int selected=Selection(m,ref e);
                    if(___autoOrbitSwitch!=null&&___autoOrbitSwitch.isOn!=e.autoOrbit)___autoOrbitSwitch.SetToggleNoEvent(e.autoOrbit);
                    var star=___dysonSwarm?.dysonSphere?.starData;
                    int slot=selected<0&&e.autoOrbit?-1:g.Slot(selected>=0?selected:star?.index??p.star.index);
                    int orbit=e.autoOrbit?e.runtimeOrbitId:e.orbitId;
                    string state=Valid(___dysonSwarm,orbit)?"Orbit "+orbit:!Orbits(___dysonSwarm)?"No orbits":e.autoOrbit?"Finding orbit":"Select orbit";
                    if(watching==null||watching.key!=Key(ref e))watching=new Observation{key=Key(ref e)};
                    strip.Show(__instance,(star?.displayName??"No destination")+"  ·  "+state+"  ·  Ejector "+watching.shots+"  ·  In flight "+SailFlights.Count(___dysonSwarm),null,g.Ids.Length,slot);
                }catch(Exception ex){strip.Hide();failed=true;MultiLog.Warn("Ejector UI: "+ex);}
            }
        }
    }
}
