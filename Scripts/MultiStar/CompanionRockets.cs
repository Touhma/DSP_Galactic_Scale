using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
namespace GalacticScale.MultiStar {
    internal static class CompanionRockets {
        internal static void Install(){
            var h=new Harmony("galactic-scale.multistar.remoteRocket");
            try{
                var patch=new HarmonyMethod(typeof(CompanionRockets),nameof(Route));
                // Galactic Scale can replace the entire serial routine with its own prefix.
                // Redirect the dispatch site instead, leaving ungrouped spheres untouched.
                h.Patch(AccessTools.Method(typeof(GameLogic),"DysonSphereRocketGameTick"),transpiler:new HarmonyMethod(typeof(CompanionRockets),nameof(SerialRoute)));
                h.Patch(AccessTools.Method(typeof(GameLogic),"_dyson_sphere_rocket_parallel"),transpiler:patch);
            }catch(Exception e){h.UnpatchSelf();MultiLog.Warn("Remote rocket disabled: "+e);}
        }
        static IEnumerable<CodeInstruction> SerialRoute(IEnumerable<CodeInstruction> instructions){
            var original=AccessTools.Method(typeof(DysonSphere),"RocketGameTick");
            int count=0;
            foreach(var op in instructions){
                if(op.Calls(original)){op.opcode=OpCodes.Call;op.operand=AccessTools.Method(typeof(CompanionRockets),nameof(TickSphere));count++;}
                yield return op;
            }
            if(count!=1)throw new InvalidOperationException("Unexpected serial rocket dispatch");
        }
        static Group Of(DysonSphere s)=>s?.starData==null?null:Systems.Read(s.starData.galaxy)?.Find(s.starData.index);
        internal static void TickSphere(DysonSphere sphere){
            if(Of(sphere)==null){sphere.RocketGameTick();return;}
            for(int i=1;i<sphere.rocketCursor;i++){
                ref var r=ref sphere.rocketPool[i];
                if(r.id==i)Advance(ref r,sphere);
            }
        }
        // Replace the identity check at the start of the actual rocket record loop.
        // Return zero for records handled here so the native loop does not advance twice.
        static IEnumerable<CodeInstruction> Route(IEnumerable<CodeInstruction> source,MethodBase __originalMethod){
            var ops=source.ToList();var id=AccessTools.Field(typeof(DysonRocket),"id");
            int i=ops.FindIndex(x=>x.opcode==OpCodes.Ldfld&&Equals(x.operand,id));
            if(i<0||i+2>=ops.Count||(ops[i+2].opcode!=OpCodes.Bne_Un&&ops[i+2].opcode!=OpCodes.Bne_Un_S))throw new InvalidOperationException("Unexpected rocket identity loop");
            var load=new CodeInstruction(OpCodes.Ldloc_S,ops.First(x=>x.opcode==OpCodes.Ldloc_S&&x.operand is LocalBuilder l&&l.LocalIndex==6).operand);
            load.labels.AddRange(ops[i].labels);load.blocks.AddRange(ops[i].blocks);
            ops[i]=load;ops.Insert(i+1,new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(CompanionRockets),nameof(Advance))));
            MultiLog.Info("Remote rocket route: "+__originalMethod.Name);
            return ops;
        }
        internal static int Advance(ref DysonRocket r,DysonSphere sphere){
            int id=r.id;if(id<=0||Of(sphere)==null)return id;
            var star=sphere.starData;
            var astros=star.galaxy.astrosData;
            if(astros==null||r.planetId<=0||r.planetId>=astros.Length||star.astroId<0||star.astroId>=astros.Length){sphere.RemoveDysonRocket(id);return 0;}
            var node=r.node;
            if(node==null){sphere.RemoveDysonRocket(id);return 0;}
            int l=node.layerId;
            var layer=l>0&&l<sphere.layersIdBased.Length?sphere.layersIdBased[l]:null;
            if(layer==null||node.id<=0||node.id>=layer.nodePool.Length||layer.nodePool[node.id]!=node){sphere.RemoveDysonRocket(id);return 0;}
            layer.NodeSlotUPos(node,out VectorLF3 goal);
            // Keep the native launch direction until the rocket has cleared the source.
            ref var src=ref astros[r.planetId];
            var away=r.uPos-src.uPos;double altitude=away.magnitude-src.uRadius;
            if(altitude<220&&r.t<0){
                var dir=away.magnitude>.01?away.normalized:(VectorLF3)(src.uRot*r.launch);
                r.uPos+=dir*5+(src.uPosNext-src.uPos);r.uVel=(Vector3)dir;r.uRot=Quaternion.LookRotation(r.uVel);r.uSpeed=300;return 0;
            }
            r.t=0;
            // Work in the destination frame. The slot moves both with the star
            // and with its layer. Orders already in the pool always use their own sphere.
            var delta=goal-r.uPos;double dist=delta.magnitude;
            ref var target=ref astros[star.astroId];
            var offset=goal-star.uPosition;
            var turn=layer.nextRotation*Quaternion.Inverse(layer.currentRotation);
            var motion=target.uPosNext-target.uPos+((VectorLF3)(turn*(Vector3)offset)-offset);
            double move=motion.magnitude;
            double step=DysonTransferMath.ClosingStep(sphere.defOrbitRadius,move);
            if(dist<=step){
                sphere.ConstructSp(node);sphere.RemoveDysonRocket(id);return 0;
            }
            // Tangent around the destination sun when the slot is on its far side.
            // Never route via a fixed waypoint that can orbit away from the rocket.
            var direction=delta/dist;
            var radial=r.uPos-star.uPosition;
            double radius=radial.magnitude,clearance=Math.Min(offset.magnitude*.82,star.physicsRadius*1.1+100);
            if(radius>1&&clearance>0){
                var normal=radial/radius;
                double dot=VectorLF3.Dot(direction,normal);
                if(dot<0&&-dot*radius<dist&&radius*radius*(1-dot*dot)<clearance*clearance){
                    var tangent=direction-normal*dot;
                    if(tangent.magnitude<1e-6)tangent=VectorLF3.Cross(normal,Math.Abs(normal.y)<.9?(VectorLF3)Vector3.up:(VectorLF3)Vector3.right);
                    double sin=Math.Min(1,clearance/radius);
                    direction=tangent.normalized*sin-normal*Math.Sqrt(Math.Max(0,1-sin*sin));
                }
            }
            var displacement=direction*step+motion*DysonTransferMath.Follow(dist,layer.orbitRadius);
            r.uPos+=displacement;
            r.uVel=(Vector3)displacement.normalized;r.uRot=Quaternion.LookRotation(r.uVel);r.uSpeed=(float)(displacement.magnitude*60);return 0;
        }
    }
    internal static class DysonEfficiency {
        internal static void Install(){
            var h=new Harmony("galactic-scale.multistar.efficiency");
            try{h.Patch(AccessTools.PropertyGetter(typeof(StarData),"dysonLumino"),postfix:new HarmonyMethod(typeof(DysonEfficiency),nameof(Scale)));}catch(Exception e){MultiLog.Warn("Dyson multiplier: "+e.Message);}
        }
        static void Scale(StarData __instance,ref float __result){
            var model=Systems.Read(__instance.galaxy)??Systems.Read(GalacticScale.GSSettings.Instance);
            if(model!=null)__result*=model.DysonTenths*.1f;
        }
    }
}
