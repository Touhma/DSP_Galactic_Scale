using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using GalacticScale;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticScale.MultiStar
{
    // Shared-domain planets and stellar branches use an independent, directional
    // path. The native material assumes a single owner and cannot safely be
    // translated by just moving its object. Retain the native paths elsewhere.
    internal sealed class OrbitTrail
    {
        internal const int Segments=256;
        const int Count=Segments+1;
        // More radial samples, a narrow gradual fade, no angular fill seam.
        static readonly float[] Ring={.8666667f,.885f,.905f,.925f,.945f,.965f,.985f,1f};
        static readonly int[] Triangles=BuildTriangles();
        static readonly float[] Angles=Enumerable.Range(0,Count).Select(i=>i*(2f*Mathf.PI/Segments)).ToArray();
        readonly GameObject root;
        readonly LineRenderer line;
        readonly Mesh disk;
        readonly Vector3[] points=new Vector3[Count],vertices=new Vector3[Count*Ring.Length];
        readonly Color[] colours=new Color[Count*Ring.Length];
        readonly Vector2[] uv=new Vector2[Count*Ring.Length];
        readonly Gradient gradient=new Gradient();
        internal OrbitTrail(Transform parent,int layer,Material material,Color color,bool stellar=false){
            root=new GameObject("MultiStar directional orbit");root.layer=layer;root.transform.SetParent(parent,false);
            var border=new GameObject("Orbit path");border.layer=layer;border.transform.SetParent(root.transform,false);
            line=border.AddComponent<LineRenderer>();line.useWorldSpace=true;line.loop=false;line.positionCount=Count;
            line.sharedMaterial=material;line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.receiveShadows=false;
            if(stellar){
            gradient.SetKeys(new[]{new GradientColorKey(color,0),new GradientColorKey(color,1)},new[]{
                new GradientAlphaKey(.90f*color.a,0),new GradientAlphaKey(.42f*color.a,.025f),new GradientAlphaKey(.10f*color.a,.09f),
                new GradientAlphaKey(.08f*color.a,.43f),new GradientAlphaKey(.22f*color.a,.72f),
                new GradientAlphaKey(.65f*color.a,.91f),new GradientAlphaKey(.90f*color.a,1)});
            line.colorGradient=gradient;
            line.widthCurve=new AnimationCurve(new Keyframe(0,1),new Keyframe(.035f,.40f),new Keyframe(.1f,.30f),new Keyframe(.5f,.28f),new Keyframe(.79f,.50f),new Keyframe(1,1));
            }else{
                // The path starts at the planet and follows actual motion.
                // The bright trail lies behind it; the forward arc quickly fades.
                gradient.SetKeys(new[]{new GradientColorKey(color,0),new GradientColorKey(color,1)},new[]{
                    new GradientAlphaKey(.055f*color.a,0),new GradientAlphaKey(.055f*color.a,.0045f),new GradientAlphaKey(.055f*color.a,.016f),
                    new GradientAlphaKey(.10f*color.a,.45f),new GradientAlphaKey(.30f*color.a,.70f),
                    new GradientAlphaKey(.68f*color.a,.90f),new GradientAlphaKey(.98f*color.a,1)});
                line.colorGradient=gradient;
                line.widthCurve=new AnimationCurve(new Keyframe(0,.20f),new Keyframe(.0045f,.20f),new Keyframe(.016f,.20f),new Keyframe(.45f,.24f),new Keyframe(.70f,.45f),new Keyframe(.90f,.8f),new Keyframe(1,1.35f));
            }
            var fill=new GameObject("Orbit falloff");fill.layer=layer;fill.transform.SetParent(root.transform,false);
            disk=new Mesh{name="MultiStar orbital falloff"};disk.MarkDynamic();
            var mesh=fill.AddComponent<MeshFilter>();mesh.sharedMesh=disk;
            var renderer=fill.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
            // Keep the fill behind the centre line where both are transparent.
            renderer.sortingOrder=-1;line.sortingOrder=0;
            for(int j=0;j<Count;j++)for(int k=0;k<Ring.Length;k++){
                int v=j*Ring.Length+k;uv[v]=new Vector2((float)j/Segments,Ring[k]);
                var c=color;
                c.a*=OrbitTrace.FillAlpha(Ring[k],stellar);colours[v]=c;
            }
            disk.vertices=vertices;disk.uv=uv;disk.colors=colours;disk.triangles=Triangles;
        }
        static int[] BuildTriangles(){
            // Sprites/Default is two-sided; avoid drawing the same fill twice.
            var result=new int[Segments*(Ring.Length-1)*6];int n=0;
            for(int j=0;j<Segments;j++)for(int k=0;k<Ring.Length-1;k++){
                int a=j*Ring.Length+k,b=a+1,c=a+Ring.Length,d=c+1;
                result[n++]=a;result[n++]=b;result[n++]=c;result[n++]=b;result[n++]=d;result[n++]=c;
            }
            return result;
        }
        internal static Material CreateMaterial(){
            var shader=Shader.Find("Sprites/Default");return shader==null?null:new Material(shader){name="MultiStar orbital gradients"};
        }
        internal void Hide(){if(root!=null)root.SetActive(false);}
        internal void Free(){if(root!=null)UnityEngine.Object.Destroy(root);if(disk!=null)UnityEngine.Object.Destroy(disk);}
        internal void Draw(Vector3 body,float axis,float eccentricity,float peri,Quaternion rotation,Vector3 actualOffset,bool retrograde,float width,float fillFraction=1f){
            if(axis<=0||actualOffset.sqrMagnitude<1e-14f){Hide();return;}
            // Recover the eccentric anomaly from the actual physical offset,
            // not from an independent phase or a point sampled on a polygon.
            var local=Quaternion.Inverse(rotation)*actualOffset;
            float w=peri*Mathf.Deg2Rad,c=Mathf.Cos(w),s=Mathf.Sin(w);
            float minor=Mathf.Sqrt(Mathf.Max(.0001f,1-eccentricity*eccentricity));
            float phase=(float)OrbitTrace.Phase(local.x,local.z,axis,eccentricity,w);
            Vector3 Offset(float t){
                float x=axis*(Mathf.Cos(t)-eccentricity),z=axis*minor*Mathf.Sin(t);
                return rotation*new Vector3(x*c-z*s,0,x*s+z*c);
            }
            DrawCurve(body,Offset,phase,retrograde,width,rotation*new Vector3(-axis*eccentricity*c,0,-axis*eccentricity*s),fillFraction);
        }
        internal void DrawCurve(Vector3 body,Func<float,Vector3> Offset,float phase,bool retrograde,float width,Vector3 geometricCenter,float fillFraction=1f){
            // Anchor to the rendered body, so the first and last vertices
            // coincide with its centre even with map interpolation/floating origin.
            Vector3 centre=body-Offset(phase);
            root.transform.SetPositionAndRotation(centre,Quaternion.identity);
            var parentScale=root.transform.parent.lossyScale;
            root.transform.localScale=new Vector3(1/Mathf.Max(.000001f,Mathf.Abs(parentScale.x)),1/Mathf.Max(.000001f,Mathf.Abs(parentScale.y)),1/Mathf.Max(.000001f,Mathf.Abs(parentScale.z)));
            for(int i=0;i<Count;i++){
                var offset=i==0||i==Segments?body-centre:Offset(phase+(retrograde?-Angles[i]:Angles[i]));
                points[i]=i==0||i==Segments?body:centre+offset;
                for(int k=0;k<Ring.Length;k++)vertices[i*Ring.Length+k]=geometricCenter+(offset-geometricCenter)*(1f-(1f-Ring[k])*Mathf.Clamp01(fillFraction));
            }
            line.widthMultiplier=width;line.SetPositions(points);
            disk.vertices=vertices;disk.RecalculateBounds();root.SetActive(true);
        }
    }

    [HarmonyPatch(typeof(UIStarmapPlanet),"_OnLateUpdate")]
    internal static class PlanetMapOrbit
    {
        sealed class Path {
            internal OrbitTrail Trail;internal Material Material;internal GameObject Disk;
            internal bool Hidden,DiskWasActive,NativeWasEnabled;
            internal void Restore(LineRenderer native){
                if(Hidden&&native!=null){native.enabled=NativeWasEnabled;if(Disk!=null)Disk.SetActive(DiskWasActive);Hidden=false;}
                Trail?.Hide();
            }
            internal void Free(LineRenderer native){Restore(native);Trail?.Free();if(Material!=null)UnityEngine.Object.Destroy(Material);}
        }
        static readonly ConditionalWeakTable<LineRenderer,Path> paths=new ConditionalWeakTable<LineRenderer,Path>();
        static readonly FieldInfo camera=PrivateUi.Field(typeof(UIStarmap),"screenCamera");
        static bool failed;
        static void Prefix(LineRenderer ___orbitRenderer){Hide(___orbitRenderer);}
        internal static void Hide(LineRenderer line){if(line!=null&&paths.TryGetValue(line,out var p))p.Restore(line);}
        internal static void Free(LineRenderer line){if(line!=null&&paths.TryGetValue(line,out var p)){p.Free(line);paths.Remove(line);}}
        [HarmonyPriority(Priority.Last)]
        static void Postfix(PlanetData ___planet,Renderer ___planetRenderer,LineRenderer ___orbitRenderer,UIStarmap ___starmap){
            if(failed)return;
            try{Apply(___planet,___planetRenderer,___orbitRenderer,___starmap);}
            catch(Exception e){Hide(___orbitRenderer);failed=true;MultiLog.Warn("MultiStar V: orbit correction disabled: "+e);}
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Apply(PlanetData p,Renderer body,LineRenderer line,UIStarmap map){
            if(p==null||body==null||line==null||!line.enabled)return;
            var group=Systems.Read(p.galaxy)?.Find(p.star.index);if(group==null)return;
            int slot=group.Slot(p.star.index);if(slot<0||group.Motion.Domain[slot]<0||group.Motion.Domain[slot]==slot)return;
            var path=paths.GetValue(line,_=>new Path());
            if(path.Trail==null){
                path.Material=OrbitTrail.CreateMaterial();if(path.Material==null)return;
                path.Trail=new OrbitTrail(line.transform.parent,line.gameObject.layer,path.Material,new Color(.28f,.80f,.91f,.86f));
            }
            float ecc=0,peri=0;
            if(GS2.gsPlanets!=null&&GS2.gsPlanets.TryGetValue(p.id,out var elements)&&elements!=null){ecc=Mathf.Clamp(elements.OrbitEccentricity,0,.99f);peri=elements.OrbitArgumentOfPeriapsis;}
            var rotation=p.runtimeOrbitRotation;float axis=p.orbitRadius*10;
            // Native runtimePosition is still relative to this planetary domain.
            // Subtract the immediate parent for moons, not the group barycentre.
            var actual=(Vector3)((p.runtimePosition-(p.orbitAroundPlanet==null?default(VectorLF3):p.orbitAroundPlanet.runtimePosition))*10.0);
            if(axis<=0||actual.sqrMagnitude<1e-14f)return;
            var cam=map==null?null:camera.GetValue(map) as Camera;
            float width=cam==null?.025f:Mathf.Clamp(cam.transform.localPosition.magnitude*.00062f,.005f,.65f);
            // Keep the radial glow inside the local free space and a small portion of the view.
            float thickness=axis*.1333333f;
            if(cam!=null)thickness=Mathf.Min(thickness,cam.transform.localPosition.magnitude*.075f);
            if(p.star.planets!=null)foreach(var other in p.star.planets){
                if(other==null||other==p||other.orbitAroundPlanet!=p.orbitAroundPlanet)continue;
                float gap=Mathf.Abs(other.orbitRadius-p.orbitRadius)*10f;
                if(gap>0.0001f)thickness=Mathf.Min(thickness,gap*.80f);
            }
            path.Trail.Draw(body.transform.position,axis,ecc,peri,rotation,actual,p.orbitalPeriod<0,Mathf.Min(width,Mathf.Max(.003f,axis*.025f)),Mathf.Clamp01(thickness/(axis*.1333333f)));
            var disk=line.transform.Find("orbit-disk");
            if(disk==null&&path.Disk==null){foreach(var mesh in line.GetComponentsInChildren<MeshRenderer>(true))if(mesh.gameObject.name=="orbit-disk"){disk=mesh.transform;break;}}
            if(disk!=null)path.Disk=disk.gameObject;
            path.DiskWasActive=path.Disk!=null&&path.Disk.activeSelf;
            if(path.Disk!=null)path.Disk.SetActive(false);
            path.NativeWasEnabled=line.enabled;line.enabled=false;path.Hidden=true;

        }
    }
    [HarmonyPatch(typeof(UIStarmapPlanet),"_OnClose")]
    internal static class PlanetPathCleanup{static void Postfix(LineRenderer ___orbitRenderer)=>PlanetMapOrbit.Hide(___orbitRenderer);}
    [HarmonyPatch(typeof(UIStarmapPlanet),"_OnDestroy")]
    internal static class PlanetPathFree{static void Prefix(LineRenderer ___orbitRenderer)=>PlanetMapOrbit.Free(___orbitRenderer);}

    // At most ten paths (two child trajectories per binary node) for the one
    // selected group. Never make a renderer for every star in the cluster.
    [HarmonyPatch(typeof(UIStarmap),"_OnLateUpdate")]
    internal static class StellarMapOrbits
    {
        sealed class Paths
        {
            internal GameObject Root;internal Material Material;
            internal readonly OrbitTrail[] Lines=new OrbitTrail[10];
            internal readonly bool[] IsBarycenter=new bool[10];
            internal void Ensure(int index, int layer, bool bary){if(Lines[index]!=null&&IsBarycenter[index]!=bary){Lines[index].Free();Lines[index]=null;} if(Lines[index]==null){IsBarycenter[index]=bary;Lines[index]=new OrbitTrail(Root.transform,layer,Material,bary?new Color(.78f,.62f,1f,.82f):new Color(1f,.77f,.25f,.82f),true);}}
            internal void Hide(){if(Root!=null)Root.SetActive(false);}
            internal void Dispose(){foreach(var trail in Lines)trail?.Free();if(Root!=null)UnityEngine.Object.Destroy(Root);if(Material!=null)UnityEngine.Object.Destroy(Material);Root=null;Material=null;}
        }
        static readonly ConditionalWeakTable<UIStarmap,Paths> renderers=new ConditionalWeakTable<UIStarmap,Paths>();
        static readonly FieldInfo starField=PrivateUi.Field(typeof(UIStarmapStar),"star");
        static readonly FieldInfo objField=PrivateUi.Field(typeof(UIStarmapStar),"starObject");
        static readonly FieldInfo posField=PrivateUi.Field(typeof(UIStarmapStarObject),"vpos");
        static readonly FieldInfo spotField=PrivateUi.Field(typeof(UIStarmapStarObject),"spotObj");
        static readonly MethodInfo viewGetter=PrivateUi.Getter(typeof(UIStarmap),"viewStarSystem");
        static bool failed;
        internal static starAnchor Anchor(UIStarmapStar[] stars,StarData selected){
            if(stars==null)return default;
            int index=selected.index;
            UIStarmapStar ui=index>=0&&index<stars.Length?stars[index]:null;
            if(ui==null||starField.GetValue(ui)!=selected)ui=stars.FirstOrDefault(x=>x!=null&&starField.GetValue(x)==selected);
            var obj=ui==null?null:objField.GetValue(ui) as UIStarmapStarObject;
            if(obj==null)return default;
            var spot=spotField?.GetValue(obj) as Renderer;
            return new starAnchor{Valid=true,World=(Vector3)posField.GetValue(obj),Layer=spot==null?obj.gameObject.layer:spot.gameObject.layer};
        }
        internal struct starAnchor{internal bool Valid;internal Vector3 World;internal int Layer;}
        static void Postfix(UIStarmap __instance,UIStarmapStar[] ___starUIs,GameObject ___starmapObjectGroup,Camera ___screenCamera){
            if(failed)return;
            Paths state=null;
            try{
                renderers.TryGetValue(__instance,out state);
                var selected=viewGetter.Invoke(__instance,null) as StarData;
                var group=selected==null?null:Systems.Read(selected.galaxy)?.Find(selected.index);
                if(group==null||!__instance.active||___starmapObjectGroup==null||___screenCamera==null||___screenCamera.transform.localPosition.magnitude>Math.Max(160,group.Motion.Extent*200)){state?.Hide();return;}
                var anchor=Anchor(___starUIs,selected);if(!anchor.Valid){state?.Hide();return;}
                state=renderers.GetValue(__instance,_=>new Paths());
                Draw(state,___starmapObjectGroup.transform,___screenCamera,group,selected,anchor,___starUIs);
            }catch(Exception e){state?.Hide();failed=true;MultiLog.Warn("MultiStar V: stellar tracks disabled: "+e);}
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Draw(Paths state,Transform parent,Camera camera,Group group,StarData selected,starAnchor anchor,UIStarmapStar[] stars){
            if(state.Root==null){
                state.Material=OrbitTrail.CreateMaterial();if(state.Material==null)return;
                state.Root=new GameObject("MultiStar: stellar orbits");state.Root.layer=anchor.Layer;state.Root.transform.SetParent(parent,false);
            }
            state.Root.SetActive(true);int count=0;
            float width=Mathf.Clamp(camera.transform.localPosition.magnitude*.0007f,.008f,.85f);
            if(group.Motion.Circular){
                var motion=group.Motion;
                for(int j=motion.Count;j<motion.Nodes.Length;j++){
                    var b=motion.Nodes[j];
                    var world=anchor.World+(Vector3)((group.NodeU(j)-selected.uPosition)*.00025);
                    // One path for each shared track, not one translucent
                    // duplicate per star. All positions share its exact locus.
                    foreach(var band in b.Children.GroupBy(c=>motion.Nodes[c].Band)){
                        if(band.Key<0)continue;
                        int child=band.Contains(group.Slot(selected.index))?group.Slot(selected.index):band.First();
                        float phase=(float)motion.TrackAngle(child,group.Time),radius=(float)(motion.Nodes[child].Track*10);
                        var actual=(Vector3)((group.NodeU(child)-group.NodeU(j))*.00025);
                        var position=world+actual;
                        state.Ensure(count,anchor.Layer,band.Any(c=>!motion.Nodes[c].Leaf));
                        Vector3 Curve(float a){var p=motion.CircularOffset(child,a);return new Vector3((float)(10*p.X),(float)(10*p.Y),(float)(10*p.Z));}
                        state.Lines[count++].DrawCurve(position,Curve,phase,false,Mathf.Min(width,Mathf.Max(.003f,radius*.045f)),Vector3.zero);
                    }
                }
            }else if(group.Motion.Common){
                var motion=group.Motion;float phase=(float)motion.ExoticPhase(group.Time);
                var center=anchor.World+(Vector3)((group.NodeU(motion.Root)-selected.uPosition)*.00025);
                for(int j=0;j<motion.Count;j++){
                    int slot=j;var position=center+(Vector3)((group.NodeU(j)-group.NodeU(motion.Root))*.00025);
                    var visible=Anchor(stars,selected.galaxy.stars[group.Ids[j]]);
                    if(visible.Valid&&(visible.World-position).sqrMagnitude<Math.Max(.0001,motion.Nodes[motion.Root].Axis*motion.Nodes[motion.Root].Axis*.25))position=visible.World;
                    state.Ensure(count,anchor.Layer,false);
                    Vector3 Curve(float a){var p=motion.ExoticPoint(slot,a);return new Vector3((float)(10*p.X),(float)(10*p.Y),(float)(10*p.Z));}
                    state.Lines[count++].DrawCurve(position,Curve,phase,false,Mathf.Min(width,Mathf.Max(.003f,(float)motion.Nodes[motion.Root].Axis*.45f)),Vector3.zero);
                }
            }else for(int j=group.Motion.Count;j<group.Motion.Nodes.Length;j++){
                var b=group.Motion.Nodes[j];
                var world=anchor.World+(Vector3)((group.NodeU(j)-selected.uPosition)*.00025);
                for(int k=0;k<2;k++){
                    int child=k==0?b.Left:b.Right;
                    float radius=(float)(group.Motion.RadiusOfChild(j,child)*10);
                    var actual=(Vector3)((group.NodeU(child)-group.NodeU(j))*.00025);
                    var position=world+actual;
                    if(group.Motion.Nodes[child].Leaf){
                        var visible=Anchor(stars,selected.galaxy.stars[group.Ids[child]]);
                        if(visible.Valid&&(visible.World-position).sqrMagnitude<Math.Max(.0001f,radius*radius*.0025f))position=visible.World;
                    }
                    int i=count++;
                    state.Ensure(i,anchor.Layer,!group.Motion.Nodes[child].Leaf);
                    float stroke=Mathf.Min(width,Mathf.Max(.003f,radius*.045f));
                    if(group.Motion.Exotic==6){
                        int parentNode=j,childNode=child;float phase=(float)(b.Phase+2*Math.PI*(group.Time%b.Period)/b.Period);
                        Vector3 Curve(float a){var p=group.Motion.ChildOffset(parentNode,childNode,a);return new Vector3((float)(10*p.X),(float)(10*p.Y),(float)(10*p.Z));}
                        state.Lines[i].DrawCurve(position,Curve,phase,false,stroke,Vector3.zero);
                    }else state.Lines[i].Draw(position,radius,0,0,Quaternion.identity,actual,false,stroke);
                }
            }
            for(int i=count;i<state.Lines.Length;i++)state.Lines[i]?.Hide();
        }
        internal static void Hide(UIStarmap map){if(renderers.TryGetValue(map,out var state))state.Hide();}
        internal static void Free(UIStarmap map){if(renderers.TryGetValue(map,out var state)){state.Dispose();renderers.Remove(map);}}
    }
    [HarmonyPatch(typeof(UIStarmap),"_OnClose")]
    internal static class HideStellarPaths{static void Postfix(UIStarmap __instance)=>StellarMapOrbits.Hide(__instance);}
    [HarmonyPatch(typeof(UIStarmap),"_OnDestroy")]
    internal static class FreeStellarPaths{static void Postfix(UIStarmap __instance)=>StellarMapOrbits.Free(__instance);}

    // Preserve the original star widgets and their click handlers; reveal other
    // members' A–F labels in the focused system, not a detached HUD list.
    [HarmonyPatch(typeof(UIStarmapStar),"_OnLateUpdate")]
    internal static class GroupLabels
    {
        static readonly MethodInfo view=PrivateUi.Getter(typeof(UIStarmap),"viewStarSystem");
        static readonly MethodInfo project=PrivateUi.Method(typeof(UIStarmap),"WorldPointIntoScreen");
        static readonly FieldInfo vpos=PrivateUi.Field(typeof(UIStarmapStarObject),"vpos");
        static bool failed;
        static int frame=-1;
        static UIStarmap lastMap;
        static Group selectedGroup;
        static readonly FieldInfo cameraField=PrivateUi.Field(typeof(UIStarmap),"screenCamera");
        [HarmonyPriority(Priority.Last)]
        static void Postfix(UIStarmap ___starmap,StarData ___star,Text ___nameText,UIStarmapStarObject ___starObject){
            if(failed||___star==null||___starmap==null||___nameText==null||___starObject==null)return;
            // The common single-star case is a cheap dictionary lookup.
            var group=Systems.Read(___star.galaxy)?.Find(___star.index);if(group==null)return;
            try{
                if(frame!=Time.frameCount||lastMap!=___starmap){
                    frame=Time.frameCount;lastMap=___starmap;selectedGroup=null;
                    var selected=view.Invoke(___starmap,null) as StarData;
                    if(selected!=null){
                        var candidate=Systems.Read(selected.galaxy)?.Find(selected.index);
                        var camera=cameraField.GetValue(___starmap) as Camera;
                        if(candidate!=null&&camera!=null&&camera.transform.localPosition.magnitude<Math.Max(160,candidate.Motion.Extent*200))selectedGroup=candidate;
                    }
                }
                if(group!=selectedGroup)return;
                object[] args={vpos.GetValue(___starObject),Vector2.zero};
                if(!(bool)project.Invoke(___starmap,args))return;
                ___nameText.text=___star.displayName;
                ___nameText.rectTransform.anchoredPosition=(Vector2)args[1]+new Vector2(9,5);
                ___nameText.gameObject.SetActive(true);
            }catch(Exception e){failed=true;MultiLog.Warn("MultiStar V: group labels disabled: "+e);}
        }
    }
}
