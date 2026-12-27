using System;
using System.Linq;
using System.Reflection;
using GalacticScale;
using HarmonyLib;
using UnityEngine;

namespace GalacticScale.MultiStar {
    internal static class PreviewStarPicker {
        static readonly Type display=typeof(GS2).Assembly.GetType("GalacticScale.SystemDisplay");
        static readonly FieldInfo view=display==null?null:AccessTools.Field(display,"viewStar");
        static readonly FieldInfo active=display==null?null:AccessTools.Field(display,"inSystemDisplay");
        static readonly MethodInfo show=display==null?null:AccessTools.Method(display,"ShowSolarSystem");
        static Group group;
        static UIGalaxySelect menu;
        static Rect area;
        static bool failed;
        static StarData pending;
        static bool Available()=>!failed&&menu!=null&&menu.active&&group!=null&&active!=null&&(bool)active.GetValue(null);
        internal static void Install(){
            try{var m=display==null?null:AccessTools.Method(display,"PressOnControl");if(m!=null)new Harmony("galactic-scale.multistar.previewpicker").Patch(m,postfix:new HarmonyMethod(typeof(PreviewStarPicker),nameof(PressGuard)));}catch(Exception e){MultiLog.Warn("Preview control guard: "+e.Message);}
        }
        static void PressGuard(ref bool __result){if(!Available())return;var p=Input.mousePosition;if(area.Contains(new Vector2(p.x,Screen.height-p.y)))__result=true;}
        internal static void Draw(){
            if(failed||view==null||active==null||show==null)return;
            try{
                menu=UIRoot.instance?.galaxySelect;
                var star=view.GetValue(null) as StarData;
                group=star==null?null:Systems.Read(star.galaxy)?.Find(star.index);
                if(!Available()||group.Ids.Length<2)return;
                float w=group.Ids.Length*46+84;
                area=new Rect((Screen.width-w)*.5f,54,w,34);
                GUILayout.BeginArea(area,GUI.skin.box);
                try {
                    GUILayout.BeginHorizontal();GUILayout.Label("Star",GUILayout.Width(42));
                    for(int i=0;i<group.Ids.Length;i++){
                        var s=star.galaxy.stars[group.Ids[i]];
                        if(s!=null&&GUILayout.Button(new GUIContent((s==star?"● ":"")+((char)('A'+i)),s.displayName),GUILayout.Width(43)))pending=s;
                    }
                    GUILayout.EndHorizontal();
                }finally{GUILayout.EndArea();}
                Vector3 p=Input.mousePosition;
                if(area.Contains(new Vector2(p.x,Screen.height-p.y)))VFInput.onGUI=true;
            }catch(Exception e){failed=true;MultiLog.Warn("Preview star selector unavailable: "+e.Message);}
        }
        internal static void Tick(){
            var s=pending;pending=null;if(s==null||!Available())return;
            try {
                var starmap=PrivateUi.Field(typeof(UIGalaxySelect),"starmap")?.GetValue(menu) as UIVirtualStarmap;
                if(starmap==null||s.galaxy!=starmap.galaxyData)return;
                if(s.planets==null&&s.planetCount>0)return;
                AccessTools.Method(display,"HidePlanetDetail")?.Invoke(null,null);
                AccessTools.Method(display,"HideStarDetail")?.Invoke(null,null);
                view.SetValue(null,s);
                show.Invoke(null,new object[]{starmap,s.index});
            }catch(Exception e){failed=true;MultiLog.Warn("Preview selection failed: "+e);}
        }
    }
}
