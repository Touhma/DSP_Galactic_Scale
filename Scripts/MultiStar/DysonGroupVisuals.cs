using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace GalacticScale.MultiStar
{
    // Persistent scene renderers, not enqueued Graphics.DrawMesh calls. UI cameras
    // render only their own scene layer; drawing is anchored to the same star
    // nodes already used by MultiStar's validated stellar orbit paths.
    internal static class DysonGroupVisuals
    {
        const float Scale=(float)DysonVisualMath.Scale;
        static readonly Scene editorScene=new Scene(true);
        static bool failedY;
        static Mesh starMesh;
        static Material meshMaterial;
        static readonly System.Reflection.FieldInfo StarMats=PrivateUi.Field(typeof(UIDysonEditor),"starMats");
        static readonly System.Reflection.FieldInfo SceneGroup=PrivateUi.Field(typeof(UIDysonEditor),"sceneGroup");
        static readonly System.Reflection.MethodInfo CalcCamera=PrivateUi.Method(typeof(DysonMapCamera),"CalcTransform");
        static Group Of(StarData star)=>star==null?null:Systems.Read(star.galaxy)?.Find(star.index);
        static DysonSphere Sphere(GameData d,int index)=>d?.dysonSpheres!=null&&index>=0&&index<d.dysonSpheres.Length?d.dysonSpheres[index]:null;
        static Vector3 Position(VectorLF3 pos, StarData anchor,Vector3 world)
            => world+new Vector3((float)DysonVisualMath.Offset(pos.x,anchor.uPosition.x),(float)DysonVisualMath.Offset(pos.y,anchor.uPosition.y),(float)DysonVisualMath.Offset(pos.z,anchor.uPosition.z));
        static bool Finite(float r)=>!float.IsNaN(r)&&!float.IsInfinity(r);
        static bool Finite(Vector3 v)=>Finite(v.x)&&Finite(v.y)&&Finite(v.z);
        static float Radius(StarData star)=>Mathf.Max(.014f, star.viewRadius*Scale);

        sealed class Part
        {
            internal GameObject Root;
            internal Mesh Mesh;
            internal MeshRenderer Renderer;
            internal bool OwnMesh=true;
            internal void Free(){
                if(Root!=null)UnityEngine.Object.Destroy(Root);
                if(OwnMesh&&Mesh!=null)UnityEngine.Object.Destroy(Mesh);
                Root=null;Mesh=null;
            }
            internal void Hide(){if(Root!=null)Root.SetActive(false);}
        }
        sealed class StarView
        {
            internal Part Body;
            internal bool NativeBody;
            internal Material BodyMaterial;
            internal readonly Part[] Layers=new Part[11];
            internal readonly DysonSphereLayer[] Data=new DysonSphereLayer[11];
            internal void Free(){
                Body?.Free();if(BodyMaterial!=null)UnityEngine.Object.Destroy(BodyMaterial);
                foreach(var l in Layers)l?.Free();
            }
        }
        sealed class Scene
        {
            internal readonly bool Editor;
            internal GameObject Root;
            internal Group Group;
            internal GameData Game;
            internal StarData Reference;
            internal readonly Dictionary<int,StarView> Stars=new Dictionary<int,StarView>();
            internal float Refresh;
            internal bool Logged;
            internal Scene(bool editor){Editor=editor;}
            internal void Hide(bool free){
                if(Root!=null)Root.SetActive(false);
                if(!free)return;
                foreach(var s in Stars.Values)s.Free();
                Stars.Clear();
                if(Root!=null)UnityEngine.Object.Destroy(Root);
                Root=null;Group=null;Game=null;Reference=null;Refresh=0;Logged=false;
            }
            internal bool Ensure(Transform parent,int layer,GameData game,Group group,StarData reference){
                if(parent==null)return false;
                if(Root==null||Group!=group||Game!=game||Root.transform.parent!=parent||Root.layer!=layer){
                    Hide(true);Root=new GameObject(Editor?"MultiStar Dyson Y context":"MultiStar Dyson V context");
                    Root.layer=layer;Root.transform.SetParent(parent,false);Group=group;Game=game;
                }
                if(Reference!=reference){Refresh=0;Reference=reference;}
                Root.SetActive(true);return true;
            }
        }
        static Material GeometryMaterial()
        {
            if(meshMaterial!=null)return meshMaterial;
            // This shader is already proven visible for MultiStar's V orbit meshes.
            var sh=Shader.Find("Sprites/Default")??Shader.Find("Hidden/Internal-Colored");
            if(sh==null)return null;
            meshMaterial=new Material(sh){name="MultiStar sphere structures",hideFlags=HideFlags.HideAndDontSave};
            if(meshMaterial.HasProperty("_Color"))meshMaterial.color=Color.white;
            if(meshMaterial.HasProperty("_Cull"))meshMaterial.SetInt("_Cull",(int)CullMode.Off);
            if(meshMaterial.HasProperty("_ZWrite"))meshMaterial.SetInt("_ZWrite",0);
            return meshMaterial;
        }
        static Part MakePart(Scene s,string name,Material mat,Mesh existing=null)
        {
            var root=new GameObject(name){layer=s.Root.layer};
            root.transform.SetParent(s.Root.transform,false);
            var mesh=existing??new Mesh{name=name,indexFormat=IndexFormat.UInt32};
            if(existing==null)mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=mat;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            return new Part{Root=root,Mesh=mesh,Renderer=renderer,OwnMesh=existing==null};
        }
        static void Pose(Part part,Vector3 pos,Quaternion rotation,float scale)
        {
            if(part?.Root==null)return;
            if(!Finite(pos)||!Finite(scale)||scale<=0){part.Hide();return;}
            var t=part.Root.transform;t.SetPositionAndRotation(pos,rotation);
            var ps=t.parent.lossyScale;
            t.localScale=new Vector3(scale/Mathf.Max(.000001f,Mathf.Abs(ps.x)),scale/Mathf.Max(.000001f,Mathf.Abs(ps.y)),scale/Mathf.Max(.000001f,Mathf.Abs(ps.z)));
            part.Root.SetActive(true);
        }
        static Mesh SunMesh()
        {
            if(starMesh!=null)return starMesh;
            var v=new List<Vector3>();var colors=new List<Color32>();var uv=new List<Vector2>();var ix=new List<int>();
            const int rows=32,columns=64;
            for(int y=0;y<=rows;y++)for(int x=0;x<=columns;x++){
                float a=Mathf.PI*y/rows,b=2*Mathf.PI*x/columns;
                Vector3 p=new Vector3(Mathf.Sin(a)*Mathf.Cos(b),Mathf.Cos(a),Mathf.Sin(a)*Mathf.Sin(b));
                v.Add(p);uv.Add(new Vector2((float)x/columns,(float)y/rows));
                // Subtle 3D granulation, not a hollow marker. Texture is continuous
                // across the UV seam because it is sampled in sphere coordinates.
                float n=.78f+.22f*Mathf.PerlinNoise(p.x*18+p.z*7,p.y*18-p.z*13);
                colors.Add((Color32)new Color(n,n,n,1));
            }
            for(int y=0;y<rows;y++)for(int x=0;x<columns;x++){
                int a=y*(columns+1)+x,b=a+columns+1;
                ix.Add(a);ix.Add(a+1);ix.Add(b);ix.Add(a+1);ix.Add(b+1);ix.Add(b);
            }
            starMesh=new Mesh{name="MultiStar solid sun"};starMesh.SetVertices(v);starMesh.SetColors(colors);starMesh.SetUVs(0,uv);
            starMesh.SetIndices(ix.ToArray(),MeshTopology.Triangles,0);starMesh.RecalculateNormals();starMesh.RecalculateBounds();
            return starMesh;
        }
        static Color Tint(StarData star)
        {
            if(star.type==EStarType.BlackHole)return new Color(.09f,.055f,.16f,1);
            if(star.type==EStarType.NeutronStar||star.type==EStarType.WhiteDwarf)return new Color(.83f,.94f,1,1);
            switch(star.spectr){
                case ESpectrType.M:return new Color(1,.29f,.13f,1);
                case ESpectrType.K:return new Color(1,.57f,.23f,1);
                case ESpectrType.G:return new Color(1,.87f,.49f,1);
                case ESpectrType.F:return new Color(1,.98f,.85f,1);
                case ESpectrType.A:return new Color(.84f,.92f,1,1);
                default:return new Color(.56f,.74f,1,1);
            }
        }

        // Stable camera-space star bodies, using the same tested material and a
        // solid mesh when the native star shader requires special global data.
        static void Body(UIDysonEditor editor,Scene scene,StarView view,StarData star,Vector3 pos,Camera camera)
        {
            if(view.Body==null){
                var nativeMesh=editor.starRenderer.GetComponent<MeshFilter>()?.sharedMesh;
                Material mat=null;
                try{
                    var blender=StarMats?.GetValue(editor) as StarMaterialBlender;
                    if(nativeMesh!=null&&blender!=null)mat=blender.GetInstMaterial(star);
                    if(mat!=null&&star.type==EStarType.GiantStar){
                        if(mat.HasProperty("_NoiseTile"))mat.SetFloat("_NoiseTile",mat.GetFloat("_NoiseTile")*3);
                        if(mat.HasProperty("_ChaosTile"))mat.SetFloat("_ChaosTile",mat.GetFloat("_ChaosTile")/3);
                    }
                }catch(Exception ex){MultiLog.Warn("Dyson native star material: "+ex.Message);}
                if(mat==null){mat=new Material(GeometryMaterial());nativeMesh=null;if(mat.HasProperty("_Color"))mat.color=Tint(star);}
                mat.name="MultiStar sun "+star.name;mat.hideFlags=HideFlags.HideAndDontSave;
                view.BodyMaterial=mat;view.NativeBody=nativeMesh!=null;view.Body=MakePart(scene,"Sun "+star.name,mat,nativeMesh??SunMesh());
            }
            float distance=Vector3.Distance(camera.transform.position,pos);
            float pixelScale=2*distance*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f)/Math.Max(1,camera.pixelHeight);
            // Keep at least a couple of screen pixels, like the map's own star
            // icons, without exaggerating normal nearby stellar radii.
            Pose(view.Body,pos,Quaternion.identity,Mathf.Max(Radius(star),pixelScale*2.0f)*(view.NativeBody?2:1));
        }

        struct MeshData
        {
            internal readonly List<Vector3> V;
            internal readonly List<Color32> C;
            internal readonly List<int> I;
            internal MeshData(int cap){V=new List<Vector3>(cap);C=new List<Color32>(cap);I=new List<int>(cap);}
            internal void Tri(Vector3 a,Vector3 b,Vector3 c,Color32 color){
                if(!Finite(a)||!Finite(b)||!Finite(c))return;
                int n=V.Count;V.Add(a);V.Add(b);V.Add(c);C.Add(color);C.Add(color);C.Add(color);I.Add(n);I.Add(n+1);I.Add(n+2);
            }
            internal void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color32 color){Tri(a,b,c,color);Tri(a,c,d,color);}
        }
        static Color32 Colour(Color32 native,bool completed,byte alpha=255)
        {
            // The default unpainted Dyson components are bright and blue-gray
            // in the editor. Preserve explicitly painted colors.
            bool dark=native.r<20&&native.g<20&&native.b<20;
            Color32 c=dark||native.a==0?new Color32(173,204,238,alpha):new Color32(native.r,native.g,native.b,alpha);
            if(!completed)c=new Color32((byte)Math.Min(255,(int)c.r+22),(byte)Math.Min(255,(int)c.g+10),c.b,(byte)(alpha*.65f));
            return c;
        }
        static void Beam(ref MeshData mesh,Vector3 a,Vector3 b,float w,Color32 c)
        {
            var d=b-a;if(d.sqrMagnitude<1e-12f)return;
            var u=Vector3.Cross(d,(a+b).normalized).normalized*w;
            if(u.sqrMagnitude<1e-12f)u=Vector3.Cross(d,Vector3.up).normalized*w;
            var t=Vector3.Cross(d,u).normalized*w;
            Vector3 p=u+t,q=u-t,r=-u-t,z=-u+t;
            mesh.Quad(a+p,b+p,b+q,a+q,c);mesh.Quad(a+q,b+q,b+r,a+r,c);
            mesh.Quad(a+r,b+r,b+z,a+z,c);mesh.Quad(a+z,b+z,b+p,a+p,c);
        }
        static void Arc(ref MeshData mesh,Vector3 a,Vector3 b,float start,float end,float width,Color32 c,int cap)
        {
            if(a.sqrMagnitude<1e-10f||b.sqrMagnitude<1e-10f||end<=start)return;
            a=a.normalized;b=b.normalized;
            int n=Mathf.Clamp(Mathf.CeilToInt(Vector3.Angle(a,b)*(end-start)/8),1,16);
            for(int i=0;i<n&&mesh.V.Count+24<=cap;i++)
                Beam(ref mesh,Vector3.Slerp(a,b,Mathf.Lerp(start,end,(float)i/n)),Vector3.Slerp(a,b,Mathf.Lerp(start,end,(float)(i+1)/n)),width,c);
        }
        static void Node(ref MeshData mesh,Vector3 p,float w,Color32 c)
        {
            p=p.normalized;
            Vector3 x=Vector3.right*w,y=Vector3.up*w,z=Vector3.forward*w;
            Vector3[] belt={p+x,p+z,p-x,p-z};
            for(int k=0;k<4;k++){mesh.Tri(p+y,belt[k],belt[(k+1)%4],c);mesh.Tri(p-y,belt[(k+1)%4],belt[k],c);}
        }
        static bool MaskAllows(DysonSphere sphere,DysonSphereLayer layer,bool design)
        {
            int mask=design?sphere.inEditorRenderMaskL:sphere.inGameRenderMaskL;
            // Layer IDs are native and masks use their ID bit, as the editor
            // layer visibility buttons do. A negative mask is all visible.
            return mask<0||(mask&(1<<layer.id))!=0;
        }
        static void BuildLayer(Part part,DysonSphereLayer l,bool design,int cap)
        {
            var m=new MeshData(Math.Min(cap,4096));
            // Width scales with actual layer radius. Real-world thickness / radius
            // plus a small visual minimum so distant layers are legible.
            float width=Mathf.Clamp(20f/Mathf.Max(1f,l.orbitRadius),.00055f,.003f);
            int frameCount=l.framePool==null?0:Math.Min(l.frameCursor,l.framePool.Length);
            int frameCap=cap/2;
            int frameStep=DysonVisualMath.Stride(frameCount,Math.Max(1,frameCap/72));
            for(int i=1;i<frameCount&&m.V.Count+24<=frameCap;i+=frameStep){
                var f=l.framePool[i];
                if(f==null||f.id!=i||f.nodeA==null||f.nodeB==null)continue;
                int max=Math.Max(1,f.spMax);bool complete=f.spA+f.spB>=max;
                var c=Colour(f.color,complete);
                if(design||complete)Arc(ref m,f.nodeA.pos,f.nodeB.pos,0,1,width,c,frameCap);
                else{
                    float a=Mathf.Clamp01((float)f.spA/max),b=Mathf.Clamp01((float)f.spB/max);
                    if(a>0)Arc(ref m,f.nodeA.pos,f.nodeB.pos,0,a,width,c,frameCap);
                    if(b>0)Arc(ref m,f.nodeA.pos,f.nodeB.pos,Mathf.Max(a,1-b),1,width,c,frameCap);
                }
            }
            int nodeLimit=Math.Min(cap*2/3,cap-24);
            int nodeCount=l.nodePool==null?0:Math.Min(l.nodeCursor,l.nodePool.Length);
            int nodeStep=DysonVisualMath.Stride(nodeCount,Math.Max(1,(nodeLimit-m.V.Count)/24));
            for(int i=1;i<nodeCount&&m.V.Count+24<=nodeLimit;i+=nodeStep){
                var n=l.nodePool[i];if(n==null||n.id!=i||(!design&&n.sp<=0))continue;
                Node(ref m,n.pos,width*2.8f,Colour(n.color,n.sp>=n.spMax));
            }
            int shellCount=l.shellPool==null?0:Math.Min(l.shellCursor,l.shellPool.Length);
            for(int i=1;i<shellCount&&m.V.Count+3<=cap;i++){
                var sh=l.shellPool[i];if(sh==null||sh.id!=i||sh.verts==null||sh.indices==null||(!design&&sh.cellPoint<=0))continue;
                // Use actual polygon tessellation, not a complete fictitious sphere.
                float progress=Mathf.Clamp01((float)sh.cellPoint/Math.Max(1,sh.cellPointMax));
                var c=Colour(sh.color,sh.cellPoint>=sh.cellPointMax,(byte)(design?120:Mathf.Lerp(35,205,progress)));
                int triCount=sh.indices.Length/3;
                int step=DysonVisualMath.Stride(triCount,Math.Max(1,(cap-m.V.Count)/3));
                for(int t=0;t<triCount&&m.V.Count+3<=cap;t+=step){
                    int j=t*3,a=sh.indices[j],b=sh.indices[j+1],d=sh.indices[j+2];
                    if(a<0||b<0||d<0||a>=sh.verts.Length||b>=sh.verts.Length||d>=sh.verts.Length)continue;
                    m.Tri(sh.verts[a].normalized,sh.verts[b].normalized,sh.verts[d].normalized,c);
                }
            }
            var mesh=part.Mesh;mesh.Clear();
            if(m.V.Count==0){part.Hide();return;}
            mesh.SetVertices(m.V);mesh.SetColors(m.C);mesh.SetIndices(m.I.ToArray(),MeshTopology.Triangles,0);
            mesh.RecalculateBounds();
        }

        static void UpdateLayers(Scene scene,StarView view,DysonSphere sphere,Vector3 pos,bool rebuild,bool design,int cap)
        {
            for(int i=1;i<view.Layers.Length;i++){
                var layer=sphere?.layersIdBased!=null&&i<sphere.layersIdBased.Length?sphere.layersIdBased[i]:null;
                var old=view.Layers[i];
                if(layer==null||layer.id!=i||!MaskAllows(sphere,layer,design)){old?.Hide();continue;}
                bool fresh=old==null||view.Data[i]!=layer;
                if(fresh){old?.Free();old=MakePart(scene,"Dyson "+sphere.starData.name+" layer "+i,GeometryMaterial());view.Layers[i]=old;view.Data[i]=layer;}
                if(rebuild||fresh)BuildLayer(old,layer,design,cap);
                if(old.Mesh.vertexCount>0)Pose(old,pos,layer.currentRotation,layer.orbitRadius*Scale);
                else old.Hide();
            }
        }

        internal static StarData Pick(UIDysonEditor e,Vector3 mouse){
            if(editorScene.Root==null||!editorScene.Root.activeInHierarchy||editorScene.Game!=GameMain.data)return null;
            var cam=e.cameraController?.editorCamera??e.screenCamera;
            if(cam==null)return null;
            StarData result=null;float best=float.MaxValue;
            foreach(var pair in editorScene.Stars){
                var body=pair.Value.Body;if(body?.Root==null||!body.Root.activeInHierarchy)continue;
                var center=body.Root.transform.position;var screen=cam.WorldToScreenPoint(center);
                if(screen.z<=0)continue;
                var scale=body.Root.transform.lossyScale;float radius=Mathf.Max(scale.x,Mathf.Max(scale.y,scale.z))*(pair.Value.NativeBody ? .5f : 1f);
                var edge=cam.WorldToScreenPoint(center+cam.transform.right*radius);
                float size=Mathf.Max(6,Mathf.Abs(edge.x-screen.x));
                float dx=mouse.x-screen.x,dy=mouse.y-screen.y;
                if(dx*dx+dy*dy<=size*size&&screen.z<best){best=screen.z;result=editorScene.Game.galaxy.stars[pair.Key];}
            }
            return result;
        }
        internal static void HideEditor(bool free=false)=>editorScene.Hide(free);
        internal static void EditorUpdate(UIDysonEditor e,bool show)
        {
            if(failedY)return;
            try{
                var star=e.selection?.viewStar;var data=GameMain.data;var group=Of(star);
                var cam=e.cameraController?.editorCamera??e.screenCamera;
                var scene=SceneGroup?.GetValue(e) as GameObject;
                var parent=scene!=null&&scene.activeInHierarchy?scene.transform:e.starRenderer?.transform.parent;
                if(!e.active||group==null||cam==null||parent==null||data==null||e.starRenderer==null||GeometryMaterial()==null){HideEditor();return;}
                int layer=e.starRenderer.gameObject.layer;
                if((cam.cullingMask&(1<<layer))==0){HideEditor();if(!editorScene.Logged){editorScene.Logged=true;MultiLog.Warn("Dyson Y: editor camera excludes star layer "+layer);}return;}
                if(!editorScene.Ensure(parent,layer,data,group,star))return;
                bool rebuild=Time.unscaledTime>=editorScene.Refresh;
                if(rebuild)editorScene.Refresh=Time.unscaledTime+1.5f;
                Vector3 anchor=e.starRenderer.transform.position;
                int count=0,sphereParts=0;
                foreach(int id in group.Ids){
                    if(!editorScene.Stars.TryGetValue(id,out var view)){view=new StarView();editorScene.Stars[id]=view;}
                    if(id==star.index){view.Body?.Hide();foreach(var p in view.Layers)p?.Hide();continue;}
                    var s=data.galaxy.stars[id];if(s==null)continue;
                    var pos=Position(s.uPosition,star,anchor);
                    Body(e,editorScene,view,s,pos,cam);count++;
                    if(show)UpdateLayers(editorScene,view,Sphere(data,id),pos,rebuild,true,Math.Max(9000,50000/group.Ids.Length));
                    else foreach(var p in view.Layers)p?.Hide();
                    sphereParts+=view.Layers.Count(p=>p?.Root!=null&&p.Root.activeSelf);
                }
                if(!editorScene.Logged){
                    editorScene.Logged=true;
                    MultiLog.Info("Dyson Y scene: "+count+" companion bodies, "+sphereParts+" structure layers, camera="+cam.name+" layer="+layer+" anchor="+anchor+" mask="+cam.cullingMask+" root active="+editorScene.Root.activeInHierarchy);
                }
            }catch(Exception ex){failedY=true;HideEditor(true);MultiLog.Warn("Dyson Y scene disabled: "+ex);}
        }
        internal static void FrameStar(UIDysonEditor e) {
            try{
                var star=e.selection?.viewStar;var cam=e.cameraController;
                if(star==null||cam==null||e.starRenderer==null)return;
                var camera=cam.editorCamera??e.screenCamera;
                if(camera==null)return;
                Vector3 center=e.starRenderer.transform.position;
                float r=Radius(star);
                var sphere=e.selection.viewDysonSphere;
                if(sphere?.layersIdBased!=null)foreach(var l in sphere.layersIdBased)if(l!=null&&l.id>0)r=Math.Max(r,l.orbitRadius*Scale);
                float zoom=(float)DysonVisualMath.Fit(Math.Max(r,.01f),Mathf.Clamp(camera.fieldOfView,15f,100f)*Mathf.Deg2Rad*.5f,camera.aspect);
                if(!Finite(zoom)||zoom<.01f)return;
                cam.targetWanted=center;cam.target=center;cam.distWanted=zoom;cam.dist=zoom;
                cam.maxDist=Math.Max(cam.maxDist,zoom*1.6f);
                camera.farClipPlane=Math.Max(camera.farClipPlane,zoom+r*3);
                CalcCamera?.Invoke(cam,null);
            }catch(Exception ex){MultiLog.Warn("Dyson star framing: "+ex.Message);}
        }
        internal static void FrameEditor(UIDysonEditor e)
        {
            try{
                var star=e.selection?.viewStar;var group=Of(star);var cam=e.cameraController;var data=GameMain.data;
                var camera=cam?.editorCamera??e.screenCamera;
                if(group==null||cam==null||data==null||camera==null)return;
                Vector3 anchor=e.starRenderer!=null?e.starRenderer.transform.position:Vector3.zero;
                Vector3 min=anchor,max=anchor;
                foreach(int id in group.Ids){
                    var s=data.galaxy.stars[id];if(s==null)continue;
                    float r=Radius(s);var sphere=Sphere(data,id);
                    if(sphere?.layersIdBased!=null)foreach(var l in sphere.layersIdBased)if(l!=null&&l.id>0)r=Math.Max(r,l.orbitRadius*Scale);
                    var pos=Position(s.uPosition,star,anchor);min=Vector3.Min(min,pos-Vector3.one*r);max=Vector3.Max(max,pos+Vector3.one*r);
                }
                var center=(min+max)*.5f;float radius=(max-min).magnitude*.5f;
                float zoom=(float)DysonVisualMath.Fit(radius,Mathf.Clamp(camera.fieldOfView,15f,100f)*Mathf.Deg2Rad*.5f,camera.aspect);
                if(!Finite(zoom)||zoom<.01f)return;
                cam.maxDist=Math.Max(cam.maxDist,zoom*1.6f);cam.targetWanted=center;cam.target=center;
                cam.distWanted=zoom;cam.dist=zoom;
                camera.farClipPlane=Math.Max(camera.farClipPlane,zoom+radius*3f);
                if(e.screenCamera!=null)e.screenCamera.farClipPlane=Math.Max(e.screenCamera.farClipPlane,zoom+radius*3f);
                CalcCamera?.Invoke(cam,null);
                MultiLog.Info("Dyson Y frame group: center="+center+" radius="+radius+" zoom="+zoom+" far="+camera.farClipPlane);
            }catch(Exception ex){MultiLog.Warn("Dyson Y zoom: "+ex);}
        }
    }
}
