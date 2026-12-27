using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace GalacticScale.MultiStar
{
    // Native model/rocket/swarm rendering. Only the map camera's centre needs
    // adapting in Y: native V already uses each destination's universe position.
    internal static class DysonNativeViews
    {
        static readonly MethodInfo MapStar=PrivateUi.Getter(typeof(UIStarmap),"viewStarSystem");
        static bool mapFailed,worldFailed,loggedMap,loggedWorld;
        static DysonSphere drawing;
        static bool scoped;
        static Vector3 sunPos, mapPos;
        static Group Of(StarData star)=>star==null?null:Systems.Read(star.galaxy)?.Find(star.index);
        static DysonSphere Sphere(GameData d,int i)=>d?.dysonSpheres!=null&&i>=0&&i<d.dysonSpheres.Length?d.dysonSpheres[i]:null;
        static IEnumerable<DysonSphere> Others(StarData star){
            var g=Of(star);var d=GameMain.data;
            if(g==null||d==null||star.galaxy!=d.galaxy)yield break;
            foreach(int id in g.Ids){if(id==star.index)continue;var s=Sphere(d,id);if(s!=null)yield return s;}
        }
        static StarData CurrentMap()=>UIRoot.instance?.uiGame?.starmap is UIStarmap m&&m.active?MapStar?.Invoke(m,null) as StarData:null;
        static bool HasSomething(DysonSphere s)=>s!=null&&(!s.isEmpty||s.rocketCount>0||SailFlights.Count(s.swarm)>0);
        internal static void Install(){
            foreach(var t in new[]{typeof(Models),typeof(MapPost),typeof(MapLate),typeof(WorldModels),typeof(WorldPost)}){
                var h=new Harmony("galactic-scale.multistar.dyson.native."+t.Name);
                try{h.CreateClassProcessor(t).Patch();}catch(Exception e){h.UnpatchSelf();MultiLog.Warn("Dyson native "+t.Name+" disabled: "+e.Message);}
            }
        }
        // Native V uses star.uPosition - UIStarmap.viewTargetStatic for each
        // model, rocket and swarm. No temporary modification of star positions.
        [HarmonyPatch(typeof(UIStarmap),"_OnLateUpdate")]
        static class MapLate {
            [HarmonyPriority(Priority.Last)]
            static void Postfix(UIStarmap __instance){
                if(mapFailed||!__instance.active||DysonSphere.renderPlace!=ERenderPlace.Starmap)return;
                try{var star=MapStar?.Invoke(__instance,null) as StarData;if(star==null)return;int n=0;
                    foreach(var s in Others(star))if(HasSomething(s)){s.DrawModel();n++;}
                    if(n>0&&!loggedMap){loggedMap=true;MultiLog.Info("Dyson V native companion models/rockets: "+n);}
                }catch(Exception ex){mapFailed=true;MultiLog.Warn("Dyson V companion model draw: "+ex);}
            }
        }
        [HarmonyPatch(typeof(StarmapCamera),"OnPostRender")]
        static class MapPost {
            static void Postfix(){if(mapFailed||DysonSphere.renderPlace!=ERenderPlace.Starmap)return;
                try{foreach(var s in Others(CurrentMap()))if(HasSomething(s))SailFlights.Draw(s);}
                catch(Exception ex){mapFailed=true;MultiLog.Warn("Dyson V companion swarm draw: "+ex);}
            }
        }
        [HarmonyPatch(typeof(GameLogic),nameof(GameLogic.Draw))]
        static class WorldModels {
            static void Postfix(){if(worldFailed||DysonSphere.renderPlace!=ERenderPlace.Universe)return;
                try{int n=0;foreach(var s in Others(GameMain.data?.localStar))if(HasSomething(s)){s.DrawModel();n++;}
                    if(n>0&&!loggedWorld){loggedWorld=true;MultiLog.Info("Dyson universe native companion models/rockets: "+n);}
                }catch(Exception ex){worldFailed=true;MultiLog.Warn("Dyson universe companion model draw: "+ex);}
            }
        }
        [HarmonyPatch(typeof(GameLogic),nameof(GameLogic.DrawPost))]
        static class WorldPost {
            static void Postfix(){if(worldFailed||DysonSphere.renderPlace!=ERenderPlace.Universe)return;
                try{foreach(var s in Others(GameMain.data?.localStar))if(HasSomething(s))SailFlights.Draw(s);}
                catch(Exception ex){worldFailed=true;MultiLog.Warn("Dyson universe companion swarm draw: "+ex);}
            }
        }
        // Unity queues the draw commands. Carry each sphere's mask and center
        // in a material property block instead of relying on the last global.
        static MaterialPropertyBlock Props(MaterialPropertyBlock p){
            if(!scoped||drawing==null)return p;
            p=p??new MaterialPropertyBlock();
            p.SetInt("_Global_DS_RenderPlace",(int)DysonSphere.renderPlace);
            p.SetInt("_Global_DS_EditorMaskL",drawing.inEditorRenderMaskL);
            p.SetInt("_Global_DS_GameMaskL",drawing.inGameRenderMaskL);
            p.SetInt("_Global_DS_HideFarSide",Shader.GetGlobalInt("_Global_DS_HideFarSide"));
            p.SetVector("_Global_DS_SunPosition",sunPos);
            p.SetVector("_Global_DS_SunPosition_Map",mapPos);
            return p;
        }
        static void Shell(Mesh mesh,Matrix4x4 matrix,Material material,int layer,Camera camera,int submesh,MaterialPropertyBlock props,bool cast,bool receive)
            =>Graphics.DrawMesh(mesh,matrix,material,layer,camera,submesh,Props(props),cast,receive);
        static void Segments(Mesh mesh,int submesh,Material material,Bounds bounds,ComputeBuffer buffer,int start,MaterialPropertyBlock props,ShadowCastingMode cast,bool receive,int layer,Camera cam,LightProbeUsage lights)
            =>Graphics.DrawMeshInstancedIndirect(mesh,submesh,material,bounds,buffer,start,Props(props),cast,receive,layer,cam,lights);

        [HarmonyPatch(typeof(DysonSphereSegmentRenderer),nameof(DysonSphereSegmentRenderer.DrawModels))]
        static class Models {
            static void Prefix(DysonSphere ___dysonSphere,out DysonSphere __state){
                __state=drawing;SetScope(___dysonSphere);
            }
            static Exception Finalizer(DysonSphere __state,Exception __exception){SetScope(__state);return __exception;}
            static void SetScope(DysonSphere sphere){
                drawing=sphere;scoped=drawing!=null&&Of(drawing.starData)!=null&&DysonSphere.renderPlace!=ERenderPlace.Dysonmap;
                if(!scoped)return;
                sunPos=mapPos=Vector3.zero;var d=GameMain.data;var star=sphere.starData;
                if(d?.localPlanet!=null)sunPos=(Vector3)Maths.QInvRotateLF(d.localPlanet.runtimeRotation,star.uPosition-d.localPlanet.uPosition);
                else if(d?.mainPlayer!=null)sunPos=(Vector3)(star.uPosition-d.mainPlayer.uPosition);
                if(DysonSphere.renderPlace==ERenderPlace.Starmap)mapPos=(Vector3)((star.uPosition-UIStarmap.viewTargetStatic)*.00025);
            }
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
                var list=instructions.ToList();
                var shell=AccessTools.Method(typeof(DysonNativeViews),nameof(Shell));var segments=AccessTools.Method(typeof(DysonNativeViews),nameof(Segments));
                int changed=0;
                for(int i=1;i<list.Count;i++){
                    var op=list[i];
                    if(op.operand is MethodInfo m&&m.DeclaringType==typeof(Graphics)){
                        if(m.Name=="DrawMesh"&&m.GetParameters().Length==9&&m.GetParameters()[7].ParameterType==typeof(bool)){op.operand=shell;changed++;}
                        if(m.Name=="DrawMeshInstancedIndirect"&&m.GetParameters().Length==12&&m.GetParameters()[4].ParameterType==typeof(ComputeBuffer)){op.operand=segments;changed++;}
                    }
                }
                MultiLog.Info("Dyson native segment draw: scoped V/universe draw commands "+changed);
                return list;
            }
        }
    }
}
