using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using GalacticScale;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticScale.MultiStar
{
    internal static class PrivateUi
    {
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        internal static FieldInfo Field(Type owner,string name)=>owner.GetField(name,Flags);
        internal static MethodInfo Method(Type owner,string name)=>owner.GetMethod(name,Flags);
        internal static MethodInfo Getter(Type owner,string name)=>owner.GetProperty(name,Flags)?.GetGetMethod(true);
    }

    // Only the starmap's list builder sees the union. StarData.planets and planetCount
    // remain the physical owner's arrays for factories, saves, flights and simulation.
    [HarmonyPatch(typeof(UIStarmap),"SetViewStar")]
    internal static class SystemView
    {
        internal static PlanetData[] Planets(StarData star)
        {
            if(star==null)return null;
            var group=Systems.Read(star.galaxy)?.Find(star.index);
            if(group==null)return star.planets;
            if(group.Visible==null){
                var all=new List<PlanetData>();
                foreach(int i in group.Ids){
                    var owner=star.galaxy.stars[i];
                    if(owner?.planets==null)continue;
                    for(int j=0;j<owner.planetCount;j++)if(owner.planets[j]!=null)all.Add(owner.planets[j]);
                }
                group.Visible=all.ToArray();
            }
            return group.Visible;
        }
        internal static int Count(StarData star)=>Systems.Read(star?.galaxy)?.Find(star.index)==null?
            (star?.planetCount??0):(Planets(star)?.Length??0);

        static void Prefix(ref StarData __0){
            // Every member uses one list builder, including companions without
            // planets. The camera and navigation still target the clicked star.
            if(__0==null)return;
            var group=Systems.Read(__0.galaxy)?.Find(__0.index);
            if(group!=null)__0=__0.galaxy.stars[group.Ids[0]];
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var list=instructions.ToList();
            int arrays=0,counts=0;
            foreach(var instruction in list){
                if(instruction.opcode!=OpCodes.Ldfld || !(instruction.operand is FieldInfo f)||
                    f.DeclaringType!=typeof(StarData))continue;
                if(f.Name=="planets")arrays++;
                else if(f.Name=="planetCount")counts++;
            }
            if(arrays==0){
                MultiLog.Warn("MultiStar V: SetViewStar planet array access not found.");
                return list;
            }
            foreach(var instruction in list){
                if(instruction.opcode!=OpCodes.Ldfld||!(instruction.operand is FieldInfo f)||
                    f.DeclaringType!=typeof(StarData)||(f.Name!="planets"&&f.Name!="planetCount"))continue;
                instruction.opcode=OpCodes.Call;
                instruction.operand=AccessTools.Method(typeof(SystemView),f.Name=="planets"?nameof(Planets):nameof(Count));
            }
            MultiLog.Info("MultiStar V: SetViewStar planets="+arrays+" counters="+counts);
            return list;
        }
    }

    [HarmonyPatch(typeof(UIStarmap),"OnStarClick")]
    internal static class StarClick
    {
        static bool failed;
        static void Postfix(UIStarmap __instance,UIStarmapStar __0,int ___routeSelectMode,
            UIStarmapPlanet[] ___planetUIs,StarData ___viewStar,Camera ___screenCamera,
            StarmapCamera ___screenCameraController)
        {
            if(failed)return;
            try{Select(__instance,__0,___routeSelectMode,___planetUIs,___viewStar,___screenCamera,___screenCameraController);}
            catch(Exception e){failed=true;MultiLog.Warn("MultiStar V: camera framing disabled: "+e);}
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Select(UIStarmap map,UIStarmapStar clicked,int mode,UIStarmapPlanet[] planets,
            StarData viewStar,Camera cam,StarmapCamera control)
        {
            var star=clicked==null?null:PrivateUi.Field(typeof(UIStarmapStar),"star").GetValue(clicked) as StarData;
            if(star==null||mode!=0)return;
            var group=Systems.Read(star.galaxy)?.Find(star.index);
            if(group==null)return;
            var currentSystem=PrivateUi.Getter(typeof(UIStarmap),"viewStarSystem");
            if(!(currentSystem.Invoke(map,null) is StarData currentStar)||!group.Ids.Contains(currentStar.index)){
                PrivateUi.Method(typeof(UIStarmap),"SetViewStar").Invoke(map,new object[]{star,true});
                planets=PrivateUi.Field(typeof(UIStarmap),"planetUIs").GetValue(map) as UIStarmapPlanet[];
            }
            var expected=SystemView.Planets(star);
            var planetField=PrivateUi.Field(typeof(UIStarmapPlanet),"planet");
            int found=planets?.Count(ui=>ui!=null&&planetField.GetValue(ui) is PlanetData p&&p.star!=null&&group.Ids.Contains(p.star.index))??0;
            MultiLog.Info("MultiStar V: "+star.name+" "+group.Motion.Topology(group.Motion.Root)+" soles="+group.Ids.Length+" cuerpos="+found+"/"+expected.Length);
            // A one-shot framing request, measured in the active camera's own units.
            // Do not change the game's min/max zoom or take over manual scrolling.
            if(cam==null||control==null||viewStar==null||!group.Ids.Contains(viewStar.index))return;
            var distField=PrivateUi.Field(typeof(StarmapCamera),"dist");
            var wantedField=PrivateUi.Field(typeof(StarmapCamera),"distWanted");
            double dist=(double)distField.GetValue(control);
            if(dist<=0)return;
            double current=cam.transform.localPosition.magnitude;
            if(current<.001||cam.orthographic)return;
            double extent=(group.Motion.Extent+1)*40000.0+(group.NodeU(group.Motion.Root)-viewStar.uPosition).magnitude;
            double angular=Math.Max(.15,Math.Sin(cam.fieldOfView*Math.PI/360));
            double distance=1.1*(extent*.00025/angular)*(dist/current);
            if(distance>0&&distance<100000000)wantedField.SetValue(control,Math.Max((double)wantedField.GetValue(control),distance));
        }
    }

    // The distributed reference assembly exposes private members of DSP. The
    // real game does not. Never emit ldfld against starPool or its nested nodes.
    // Resolve the private list and element fields by reflection, once per type.
    internal static class PreviewNodes
    {
        static readonly FieldInfo pool=PrivateUi.Field(typeof(UIVirtualStarmap),"starPool");
        internal static IList Pool(UIVirtualStarmap map)=>pool?.GetValue(map) as IList;
        internal sealed class NodeFields
        {
            readonly FieldInfo active,starData,pointRenderer,nameText;
            internal NodeFields(Type t){
                active=PrivateUi.Field(t,"active");starData=PrivateUi.Field(t,"starData");
                pointRenderer=PrivateUi.Field(t,"pointRenderer");nameText=PrivateUi.Field(t,"nameText");
            }
            internal StarData Star(object node)=>active!=null&&(bool)active.GetValue(node)?starData?.GetValue(node) as StarData:null;
            internal Renderer Renderer(object node)=>pointRenderer?.GetValue(node) as Renderer;
            internal Text Label(object node)=>nameText?.GetValue(node) as Text;
        }
        static readonly Dictionary<Type,NodeFields> cache=new Dictionary<Type,NodeFields>();
        internal static NodeFields Fields(object node){
            var type=node.GetType();
            if(!cache.TryGetValue(type,out var fields))cache.Add(type,fields=new NodeFields(type));
            return fields;
        }
    }

}
