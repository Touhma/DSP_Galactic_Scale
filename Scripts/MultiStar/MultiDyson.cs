using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace GalacticScale.MultiStar
{
    // One destination per group per loaded game. Spheres and their construction remain native.
    internal static class MultiDyson
    {
        static readonly ConditionalWeakTable<GameData,ConcurrentDictionary<Group,int>> Targets =
            new ConditionalWeakTable<GameData,ConcurrentDictionary<Group,int>>();
        static UIDysonEditor editor;
        static bool syncingCombo, uiBroken;
        static StarData pinnedStar;
        static GameData pinnedGame;
        static int deniedCount;
        static string status;
        static bool show = true,systemTotal;
        static bool comboDirty=true;
        static int comboValue=int.MinValue;
        static StarData pendingFrame;
        static int framesPending;
        static Rect EnergyButtonRect()=>new Rect(Math.Max(10,Screen.width-465),12,150,26);
        internal static bool SystemEnergyActive(DysonSphere sphere)=>systemTotal&&editor!=null&&editor.active&&ReferenceEquals(editor.selection?.viewDysonSphere,sphere)&&GroupOf(sphere?.starData)!=null;

        internal static void Install()
        {
            foreach(var t in new[]{typeof(EditorOpen),typeof(EditorClose),typeof(EditorSelection),typeof(TopViewGuard),typeof(ComboFilterGuard),typeof(EditorInput),typeof(EditorPreview),typeof(RocketEditorFilter),
                typeof(SiloRoute),typeof(FactoryTickRoute),typeof(LauncherWindowRoute)})
            {
                var h=new Harmony("galactic-scale.multistar.dyson."+t.Name);
                try { h.CreateClassProcessor(t).Patch(); }
                catch(Exception e){h.UnpatchSelf(); MultiLog.Warn("Multi Dyson "+t.Name+" disabled: "+e.Message);}
            }
            DysonNativeViews.Install();
            CompanionRockets.Install();
            SailFlights.Install();
            EjectorTargets.Install();
            GroupRayPower.Install();
            DysonEfficiency.Install();
            SystemEnergyDisplay.Install();
        }
        static Group GroupOf(StarData star)=>star==null?null:Systems.Read(star.galaxy)?.Find(star.index);
        static DysonSphere Sphere(GameData data,int index)
        {
            var a=data?.dysonSpheres;
            return a!=null&&index>=0&&index<a.Length?a[index]:null;
        }
        static int Target(GameData data,Group group,int fallback)
        {
            if(data!=null&&group!=null&&Targets.TryGetValue(data,out var d)&&d.TryGetValue(group,out var id)&&Array.IndexOf(group.Ids,id)>=0)
                return id;
            return fallback;
        }
        static DysonSphere Resolve(GameData data,StarData source)
        {
            var group=GroupOf(source);
            if(group==null||data==null||!Targets.TryGetValue(data,out var d)||!d.TryGetValue(group,out var id)) return null;
            if(Array.IndexOf(group.Ids,id)<0)return null;
            return Sphere(data,id);
        }
        static DysonSphere Resolve(int planetId)
        {
            var data=GameMain.data;
            // Do not create spheres or load planets on factory workers.
            if(planetId<=0||data==null||!Targets.TryGetValue(data,out var d)||d.IsEmpty)return null;
            return Resolve(data,data.galaxy?.PlanetById(planetId)?.star);
        }
        static bool Choose(GameData data, StarData star,bool activate=true)
        {
            var group=GroupOf(star);
            if(data==null||group==null||data.galaxy!=star.galaxy||data.dysonSpheres==null||star.index<0||star.index>=data.dysonSpheres.Length)return false;
            if(Sphere(data,star.index)==null)data.CreateDysonSphere(star.index);
            var sphere=Sphere(data,star.index);
            if(sphere==null||sphere.starData!=star||sphere.swarm==null||sphere.layersIdBased==null)
            {status="Could not initialize "+star.name;return false;}
            if(!activate)return true;
            var dest=Targets.GetOrCreateValue(data);
            bool changed=!dest.TryGetValue(group,out var before)||before!=star.index;
            dest[group]=star.index;
            status=null;
            if(changed)MultiLog.Info("Dyson destination: "+star.name+" (star "+star.index+")");
            return true;
        }

        static bool PinActive(DESelection selection)
        {
            return pinnedStar!=null&&pinnedGame==GameMain.data&&editor!=null&&
                editor.active&&editor.selection==selection&&pinnedStar.galaxy==pinnedGame.galaxy;
        }
        static void ReleasePin(){pinnedStar=null;pinnedGame=null;deniedCount=0;comboDirty=true;comboValue=int.MinValue;}
        static bool SelectStar(GameData data, StarData star)
        {
            if(data==null||star==null||editor?.selection==null)return false;
            var oldPin=pinnedStar;
            var oldGame=pinnedGame;
            try{
                if(!Choose(data,star,false))return false;
                pinnedStar=star;pinnedGame=data;deniedCount=0;comboDirty=true;
                editor.selection.SetViewStar(star);
                if(editor.selection.viewStar!=star||editor.selection.viewDysonSphere!=Sphere(data,star.index)){
                    pinnedStar=oldPin;pinnedGame=oldGame;
                    status="Editor did not select "+star.displayName;
                    MultiLog.Warn("Dyson selection rejected: "+star.name);
                    return false;
                }
                pendingFrame=star;framesPending=2;
                var own=editor.selection.viewDysonSphere;
                int nodes=0;foreach(var layer in own.layersIdBased)if(layer?.nodePool!=null)for(int j=1;j<Math.Min(layer.nodeCursor,layer.nodePool.Length);j++)if(layer.nodePool[j]?.id==j)nodes++;
                MultiLog.Info("Dyson editor pinned: "+star.name+" (native sphere "+own.starData.index+", nodes "+nodes+")");
                return true;
            }catch(Exception e){
                pinnedStar=oldPin;pinnedGame=oldGame;status="Could not select "+star.displayName;
                MultiLog.Warn("Dyson select: "+e);return false;
            }
        }
        [HarmonyPatch(typeof(UIDysonEditor),"_OnOpen")]
        static class EditorOpen
        {
            static void Postfix(UIDysonEditor __instance){
                editor=__instance;status=null;ReleasePin();
                var data=GameMain.data;
                var group=GroupOf(__instance.selection?.viewStar)??GroupOf(data?.localPlanet?.star??data?.localStar);
                if(data!=null&&group!=null&&Targets.TryGetValue(data,out var d)&&d.TryGetValue(group,out var id)&&Array.IndexOf(group.Ids,id)>=0)
                    SelectStar(data,data.galaxy.stars[id]);
            }
        }
        [HarmonyPatch(typeof(UIDysonEditor),"_OnClose")]
        static class EditorClose
        {
            static void Prefix(UIDysonEditor __instance){
                if(editor==__instance){ReleasePin();editor=null;pendingFrame=null;}
                DysonGroupVisuals.HideEditor(true);
            }
        }
        [HarmonyPatch(typeof(DESelection),nameof(DESelection.SetViewStar))]
        static class EditorSelection
        {
            // Game UI repeatedly requests its old dropdown star (confirmed by the 0.2.9 log).
            // Preserve the actual native selection, not just the destination variable.
            [HarmonyPriority(Priority.First)]
            static bool Prefix(DESelection __instance,StarData __0)
            {
                if(!PinActive(__instance)||__0==pinnedStar)return true;
                if(deniedCount++==0)MultiLog.Info("Dyson editor: ignored automatic revert from "+pinnedStar.name+" to "+(__0?.name??"null"));
                return false;
            }
        }
        static List<int> ComboData(object box) {
            if(box==null)return null;
            return (AccessTools.Property(box.GetType(),"ItemsData")?.GetValue(box,null) ??
                AccessTools.Field(box.GetType(),"ItemsData")?.GetValue(box)) as List<int>;
        }
        [HarmonyPatch(typeof(UIDETopFunction),"UpdateViewStar")]
        static class TopViewGuard {
            static bool Prefix(UIDETopFunction __instance,out StarData __state) {
                __state=editor?.selection?.viewStar;
                if(__instance.editor!=editor)return true;
                if(syncingCombo)return false;
                var box=__instance.dysonBox;
                if(box==null)return false;
                try {
                    var values=ComboData(box);
                    int current=values!=null&&box.itemIndex>=0&&box.itemIndex<values.Count?values[box.itemIndex]:int.MinValue;
                    if(!PinActive(editor?.selection)){
                        if(values==null||values.Count==0)return false;
                        if(current<0||current>=(GameMain.data?.galaxy?.stars?.Length??0)){
                            syncingCombo=true;try{box.itemIndex=0;}finally{syncingCombo=false;}current=values[0];
                        }
                        return current>=0&&current<(GameMain.data?.galaxy?.stars?.Length??0);
                    }
                    // A change in the actual native row value, not just its display name,
                    // is a user selection once the list and pin have been synchronized.
                    if(!comboDirty&&current>=0&&current<(GameMain.data?.galaxy?.stars?.Length??0)&&current!=comboValue){ReleasePin();return true;}
                    if(comboDirty){
                        syncingCombo=true;
                        try{
                            int idx=values==null?-1:values.IndexOf(pinnedStar.index);
                            if(idx>=0&&values!=null&&idx<values.Count){
                                comboValue=values[idx];if(box.itemIndex!=idx)box.itemIndex=idx;
                            }else comboValue=current; // pinned star may be filtered out
                            comboDirty=false;
                        }finally{syncingCombo=false;}
                    }
                }catch(Exception e){if(deniedCount++==0)MultiLog.Warn("Dyson dropdown: "+e.Message);}
                return false;
            }
            static void Postfix(UIDETopFunction __instance,StarData __state) {
                if(__instance.editor!=editor||editor==null||syncingCombo)return;
                var actual=editor.selection?.viewStar;
                if(actual!=null&&actual!=__state){
                    pendingFrame=actual;framesPending=2;
                    if(GroupOf(actual)!=null&&!PinActive(editor.selection))SelectStar(GameMain.data,actual);
                }
            }
        }
        // Native Refresh first reads ItemsData[itemIndex], before rebuilding it.
        static int SafeComboValue(List<int> values,int index)=>values!=null&&index>=0&&index<values.Count?values[index]:-1;
        [HarmonyPatch(typeof(UIDETopFunction),nameof(UIDETopFunction.RefreshDysonComboBox))]
        static class ComboFilterGuard {
            static void Postfix(){comboDirty=true;}
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
                var getter=AccessTools.PropertyGetter(typeof(List<int>),"Item");
                var replacement=AccessTools.Method(typeof(MultiDyson),nameof(SafeComboValue));
                bool done=false;
                foreach(var op in instructions){if(!done&&op.Calls(getter)){op.opcode=System.Reflection.Emit.OpCodes.Call;op.operand=replacement;done=true;}yield return op;}
                MultiLog.Info("Dyson dropdown safe index: "+done);
            }
        }
        static Rect PanelRect(){
            float w=Math.Min(620f,Screen.width*.52f);
            return new Rect((Screen.width-w)*.5f,75,w,status==null?106:126);
        }
        [HarmonyPatch(typeof(UIDysonEditor),"UpdateInputState")]
        static class EditorInput
        {
            static void Postfix(UIDysonEditor __instance)
            {
                if(uiBroken||editor!=__instance||!__instance.active||GroupOf(__instance.selection?.viewStar)==null)return;
                Vector3 p=Input.mousePosition;
                bool panel=PanelRect().Contains(new Vector2(p.x,Screen.height-p.y))||EnergyButtonRect().Contains(new Vector2(p.x,Screen.height-p.y));
                var picked=!panel&&!UIDysonEditor.onGUI?DysonGroupVisuals.Pick(__instance,p):null;
                if(!panel&&picked==null)return;
                if(picked!=null&&Input.GetMouseButtonDown(0))SelectStar(GameMain.data,picked);
                UIDysonEditor.onGUI=true;
                UIDysonEditor.onGUIOperate=true;
                VFInput.onGUI=true;
                if(Input.GetMouseButton(0))VFInput.UseMouseLeft();
            }
        }
        internal static void GUIWindow()
        {
            if(uiBroken||editor==null||!editor.active||editor.selection==null)return;
            var data=GameMain.data;
            var star=editor.selection.viewStar;
            var group=GroupOf(star);
            if(group==null&&star==null)group=GroupOf(data?.localPlanet?.star??data?.localStar);
            if(group==null||data==null)return;
            try{
                GUILayout.BeginArea(PanelRect(),GUI.skin.box);
                try{
                    int target=Target(data,group, data.localPlanet?.star.index??star?.index??group.Ids[0]);
                    string targetLabel=Targets.TryGetValue(data,out var selected)&&selected.ContainsKey(group)
                        ?data.galaxy.stars[target].name:"planet owner";
                    GUILayout.Label("GS · Editing: "+(star?.displayName??"—")+" · Destination: "+targetLabel+" · In flight: "+(editor.selection.viewDysonSphere?.rocketCount??0));
                    GUILayout.BeginHorizontal();
                    try{
                        for(int i=0;i<group.Ids.Length;i++){
                            int index=group.Ids[i];
                            var next=data.galaxy.stars[index];
                            if(next==null)continue;
                            bool active=star==next;
                            string name=(active?"● ":"")+((char)('A'+i)).ToString();
                            if(GUILayout.Button(new GUIContent(name,next.name),GUILayout.MinWidth(36))){
                                SelectStar(data,next);
                            }
                        }
                    }finally{GUILayout.EndHorizontal();}
                    GUILayout.BeginHorizontal();
                    try{
                        show=GUILayout.Toggle(show,"Show other spheres");
                        if(GUILayout.Button("View system",GUILayout.Width(100)))DysonGroupVisuals.FrameEditor(editor);
                    }finally{GUILayout.EndHorizontal();}
                    if(GUILayout.Button("Send rockets to "+(star?.displayName??"this star"))&&star!=null)Choose(data,star);
                    if(status!=null)GUILayout.Label(status);
                } finally{GUILayout.EndArea();}
                if(GUI.Button(EnergyButtonRect(),new GUIContent(systemTotal?"Energy: System total":"Energy: Individual","Toggle the native energy display; construction remains individual.")))systemTotal=!systemTotal;
            }catch(Exception e){uiBroken=true;MultiLog.Warn("Dyson UI: "+e);}
        }

        // Ref parameters change only these two component updates, never ray receivers.
        [HarmonyPatch(typeof(SiloComponent),nameof(SiloComponent.InternalUpdate))]
        static class SiloRoute
        {
            static void Prefix(ref SiloComponent __instance,ref DysonSphere __1)
            {
                var sphere=Resolve(__instance.planetId);
                if(sphere!=null)__1=sphere;
            }
        }
        // Some game versions check factory.dysonSphere before the component is called.
        // Scope the replacement to FactorySystem.GameTick, not the global getter.
        static DysonSphere FactoryTarget(PlanetFactory factory)
        {
            if(factory==null)return null;
            return Resolve(factory.gameData,factory.planet?.star)??factory.dysonSphere;
        }
        [HarmonyPatch(typeof(FactorySystem),nameof(FactorySystem.GameTick))]
        static class FactoryTickRoute
        {
            internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var getter=AccessTools.PropertyGetter(typeof(PlanetFactory),"dysonSphere");
                var wrapper=AccessTools.Method(typeof(MultiDyson),nameof(FactoryTarget));
                int replaced=0;
                foreach(var op in instructions){
                    if(getter!=null&&op.Calls(getter)){
                        op.opcode=System.Reflection.Emit.OpCodes.Call;op.operand=wrapper;replaced++;
                    }
                    yield return op;
                }
                MultiLog.Info("Dyson factory target: "+replaced+" factory sphere getter(s) redirected");
            }
        }

        // DSP fills the window field on open and reads the field directly
        // every frame. Share the launcher's resolver without changing any orders.
        [HarmonyPatch(typeof(UISiloWindow),"_OnUpdate")]
        static class LauncherWindowRoute
        {
            static void Prefix(PlanetFactory ___factory,ref DysonSphere ___dysonSphere)
            {
                var star=___factory?.planet?.star;
                if(GroupOf(star)==null||___factory.gameData?.dysonSpheres==null)return;
                ___dysonSphere=FactoryTarget(___factory);
            }
        }

        // Native rocket pools identify the destination independently of the current
        // launcher destination. Filter the renderer, never the rocket simulation.
        [HarmonyPatch(typeof(DysonRocketRenderer),nameof(DysonRocketRenderer.Draw))]
        static class RocketEditorFilter
        {
            static bool Prefix(DysonSphere ___dysonSphere, ERenderPlace __0)
            {
                if(__0==ERenderPlace.Dysonmap&&editor!=null&&editor.active){
                    var selected=editor.selection?.viewDysonSphere;
                    if(selected!=null&&GroupOf(selected.starData)!=null)
                        return ___dysonSphere?.starData!=null&&DysonVisualMath.OwnsRocket(___dysonSphere.starData.index,selected.starData.index);
                }
                return true;
            }
        }
        [HarmonyPatch(typeof(UIDysonEditor),"_OnLateUpdate")]
        static class EditorPreview
        {
            static void Postfix(UIDysonEditor __instance)
            {
                if(!__instance.active)return;
                if(PinActive(__instance.selection)&&(__instance.selection.viewStar!=pinnedStar||__instance.selection.viewDysonSphere!=Sphere(pinnedGame,pinnedStar.index))){
                    var expect=pinnedStar;
                    MultiLog.Warn("Dyson editor selection changed outside SetViewStar; releasing editor pin: "+expect.name);
                    
                    ReleasePin();status="The game changed selection; select a star again.";
                }
                DysonGroupVisuals.EditorUpdate(__instance,show);
                if(pendingFrame!=null&&pendingFrame==__instance.selection?.viewStar){
                    DysonGroupVisuals.FrameStar(__instance);if(--framesPending<=0)pendingFrame=null;
                }
            }
        }
    }
}
