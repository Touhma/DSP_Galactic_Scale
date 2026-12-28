using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using GalacticScale;
using HarmonyLib;
using UnityEngine;

namespace GalacticScale.MultiStar
{
    internal sealed class Group
    {
        internal readonly int[] Ids;
        internal Architecture Motion;
        internal VectorLF3 Centre;
        internal double Time;
        internal PlanetData[] Visible;
        Point[] now,next;
        bool prepared;
        
        internal Group(int[] ids,Architecture motion){
            Ids=ids;Motion=motion;now=new Point[motion.Nodes.Length];next=new Point[now.Length];
        }
        internal static double Radius(GSStar star)=>Math.Max(star.RadiusAU,star.physicsRadius/40000.0);
        internal int Slot(int id)=>Array.IndexOf(Ids,id);
        internal int Domain(int id){int s=Slot(id);return s<0?-1:Motion.Domain[s];}
        internal void Fit(bool frozen = false)
        {
            var stars = Ids.Select(i => GSSettings.Stars[i]).ToArray();
            Motion.Fit(stars.Select(s=>Math.Max(.01,s.mass)).ToArray(), stars.Select(Radius).ToArray(),
                (slot, floor) => Math.Max(floor, stars[slot].OutermostOrbitRadius) + .08, frozen);
        }
        // Select an architecture before creating planets, then fit that exact
        // architecture to the occupied domains. Do not rank different topologies
        // by their final radius (a single ring would almost always win).
        internal void Compact(int seed)
        {
            if (prepared) return;
            prepared = true;
            var stars = Ids.Select(i => GSSettings.Stars[i]).ToArray();
            // Preserve the established binary behavior; the new fit targets groups
            // of three or more stars with the original Orbis domain allocation.
            if (Ids.Length == 2 && Motion.Domain[0] == Motion.Root) { Fit(); return; }
            Motion.Fit(stars.Select(star => Math.Max(.01, star.mass)).ToArray(), stars.Select(Radius).ToArray(),
                (slot, floor) => {
                    PackPlanets(stars[slot], floor);
                    return Math.Max(floor, stars[slot].OutermostOrbitRadius) + .08;
                });
        }
        private static void PackPlanets(GSStar star, double domainFloor)
        {
            var planets = star.Planets.Where(p => p != null && !(p.Theme ?? "").StartsWith("Comet", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.OrbitRadius).ToArray();
            double floor = Math.Max(domainFloor, Radius(star) * 1.17 + .045);
            double edge = floor;
            // Reduce eccentricity only as much as required by the available
            // space. Large moon systems may exceed the target safely.
            double Pack(double fraction, bool apply)
            {
                double far = floor;
                foreach (var p in planets)
                {
                    double e = Math.Max(0, Math.Min(.35, p.OrbitEccentricity)) * fraction;
                    double extent = p.SystemRadius;
                    double axis = (far + extent + .045 + .06 * fraction) / (1 - e);
                    // Preserve some of the original radial spacing while the
                    // compact budget permits it.
                    axis += fraction * Math.Max(0, Math.Min(.5, p.OrbitRadius - axis));
                    if (apply)
                    {
                        p.OrbitRadius = (float)axis;
                        p.OrbitEccentricity = (float)e;
                        p.OrbitalPeriod = (float)Dynamics.Period(axis, Math.Max(.01, star.mass));
                    }
                    far = axis * (1 + e) + extent;
                }
                return far;
            }
            double lower = 0, upperFraction = 1;
            double target = Math.Max(Math.Max(2.35, floor + 1.6), Pack(0, false));
            for (int i = 0; i < 20; i++)
            {
                double mid = (lower + upperFraction) * .5;
                if (Pack(mid, false) <= target) lower = mid; else upperFraction = mid;
            }
            edge = Pack(Pack(1, false) <= target ? 1 : lower, true);
            foreach (var p in star.Planets.Where(p => p != null && (p.Theme ?? "").StartsWith("Comet", StringComparison.OrdinalIgnoreCase)))
            {
                double q = Math.Max(floor + p.SystemRadius + .045, p.OrbitRadius * (1 - p.OrbitEccentricity));
                bool exterior = q > edge;
                if (exterior) q = edge + p.SystemRadius + .045;
                else q = Math.Max(floor + p.SystemRadius + .045, Math.Min(q, edge));
                double upper = Math.Max(q + .2, Math.Max(floor + 2.6, edge + .4));
                double e = Math.Min(Math.Max(0, p.OrbitEccentricity), (upper - q) / (upper + q));
                double axis = q / (1 - e);
                p.OrbitRadius = (float)axis; p.OrbitEccentricity = (float)e;
                p.OrbitalPeriod = (float)Dynamics.Period(axis, Math.Max(.01, star.mass));
            }
        }
        VectorLF3 Pos(Point p)=>Centre+new VectorLF3(p.X/60,p.Y/60,p.Z/60);
        internal VectorLF3 NodeU(int node)=>Pos(now[node])*2400000.0;
        internal VectorLF3 Origin(int slot)=>NodeU(Motion.Domain[slot]);
        internal VectorLF3 PredictStar(int slot,double time)=>Pos(Motion.PositionAt(slot,time))*2400000.0;
        internal VectorLF3 PredictOrigin(int slot,double time)=>Pos(Motion.PositionAt(Motion.Domain[slot],time))*2400000.0;
        internal double OwnerOffset(int slot){int d=Motion.Domain[slot];return d<0?0:Math.Sqrt(now[slot].D2(now[d]));}
        internal double Floor(int slot){int d=Motion.Domain[slot];return d<0?0:Motion.Nodes[d].Floor;}
        internal void Place(){
            Time=0;Motion.At(0,now);
            for(int i=0;i<Ids.Length;i++)GSSettings.Stars[Ids[i]].position=Pos(now[i]);
        }
        internal void Move(GalaxyData g,double time){
            Time=time;Motion.At(time,now);Motion.At(time+1.0/60,next);
            for(int i=0;i<Ids.Length;i++){
                var s=g.stars[Ids[i]];if(s==null)continue;s.position=Pos(now[i]);s.uPosition=s.position*2400000.0;
                int k=s.astroId;if(k<0||k>=g.astrosData.Length)continue;
                g.astrosData[k].uPos=s.uPosition;g.astrosData[k].uPosNext=Pos(next[i])*2400000.0;
            }
        }
        internal void Correct(GalaxyData g,PlanetData local=null){
            for(int i=0;i<Ids.Length;i++){
                int d=Motion.Domain[i];if(d<0)continue;
                var s=g.stars[Ids[i]];if(s?.planets==null)continue;var origin=NodeU(d);var after=Pos(next[d])*2400000.0;
                for(int k=0;k<s.planetCount;k++){
                    var p=s.planets[k];if(p==null)continue;
                    // runtimePosition remains relative to the planetary barycentre.
                    // Moon and submoon runtime poses therefore remain native-compatible.
                    p.uPosition=origin+p.runtimePosition*40000.0;
                    p.uPositionNext=after+p.runtimePositionNext*40000.0;
                    if(p.id>=0&&p.id<g.astrosData.Length){g.astrosData[p.id].uPos=p.uPosition;g.astrosData[p.id].uPosNext=p.uPositionNext;}
                    // Match the native primary sun to its real moving direction.
                    if(d!=i&&(p.factory!=null||p==local))PrimaryDirection.Set(p,Maths.QInvRotate(p.runtimeRotation,(Vector3)((s.uPosition-p.uPosition)/40000.0)));
                }
            }
        }
        static string F(double x)=>x.ToString("R",CultureInfo.InvariantCulture);
        internal string Encode()=>string.Join(";",new[]{"T",string.Join(".",Ids),
            string.Join("/",Motion.Nodes.Select(b=>b.Left+":"+b.Right+":"+b.Owner+":"+F(b.Axis)+":"+F(b.Phase)+(Motion.Circular?":"+string.Join(".",b.Children??Array.Empty<int>())+":"+b.Band+":"+F(b.Track)+":"+F(b.TrackPhase)+":"+F(b.Tilt)+":"+F(b.Longitude):""))),
            F(Motion.Speed),F(Centre.x),F(Centre.y),F(Centre.z),F(Motion.MinimumPeriod),Motion.Exotic.ToString(CultureInfo.InvariantCulture)});
        static double Num(string x){double d=double.Parse(x,CultureInfo.InvariantCulture);if(double.IsNaN(d)||double.IsInfinity(d))throw new FormatException();return d;}
        static int[] IdList(string text,int n){var ids=text.Split('.').Select(int.Parse).ToArray();if(ids.Length<2||ids.Length>6||ids.Distinct().Count()!=ids.Length||ids.Any(i=>i<0||i>=n))throw new FormatException();return ids;}
        internal static Group Parse(string text,int n){
            try{
                Group group;
                if(text.StartsWith("T;",StringComparison.Ordinal)){
                    var f=text.Split(';');if(f.Length<7||f.Length>9)return null;
                    var ids=IdList(f[1],n);var nodes=f[2].Split('/').Select(row=>{
                        var s=row.Split(':');if(s.Length!=5&&s.Length!=11)throw new FormatException();
                        var b=new Branch{Left=int.Parse(s[0]),Right=int.Parse(s[1]),Owner=int.Parse(s[2]),Axis=Num(s[3]),Phase=Num(s[4])};
                        if(s.Length==11){b.Children=s[5].Length==0?null:s[5].Split('.').Select(int.Parse).ToArray();b.Band=int.Parse(s[6]);b.Track=Num(s[7]);b.TrackPhase=Num(s[8]);b.Tilt=Num(s[9]);b.Longitude=Num(s[10]);}
                        return b;
                    }).ToArray();
                    double speed=Num(f[3]);if(speed<1||speed>10||nodes.Any(b=>!b.Leaf&&b.Axis<=0))return null;
                    double min=f.Length>=8?Num(f[7]):(speed==1?90:180);if(min<90||min>100000)return null;
                    group=new Group(ids,new Architecture(ids.Length,nodes,speed,min,f.Length==9?int.Parse(f[8]):0)){Centre=new VectorLF3(Num(f[4]),Num(f[5]),Num(f[6]))};
                } else return null;
                group.Fit(true);return group;
            }catch(Exception e) when(e is FormatException||e is ArgumentException||e is OverflowException||e is IndexOutOfRangeException){return null;}
        }
    }

    internal sealed class Systems
    {
        static readonly ConditionalWeakTable<GSSettings,Systems> Saved=new ConditionalWeakTable<GSSettings,Systems>();
        static readonly ConditionalWeakTable<GalaxyData,Systems> Active=new ConditionalWeakTable<GalaxyData,Systems>();
        internal readonly List<Group> Groups=new List<Group>();
        readonly Dictionary<int,Group> membership=new Dictionary<int,Group>();
        
        internal int DysonTenths=10;
        internal readonly System.Collections.Concurrent.ConcurrentDictionary<long,int> EjectorRoutes=new System.Collections.Concurrent.ConcurrentDictionary<long,int>();
        readonly System.Collections.Concurrent.ConcurrentDictionary<int,int> RocketRoutes=new System.Collections.Concurrent.ConcurrentDictionary<int,int>();
        internal bool TryRocketTarget(Group group,out int id){
            id=-1;
            return group!=null&&RocketRoutes.TryGetValue(group.Ids[0],out id)&&group.Slot(id)>=0;
        }
        internal bool SetRocketTarget(Group group,int id){
            if(group==null||group.Slot(id)<0||Find(group.Ids[0])!=group)return false;
            RocketRoutes[group.Ids[0]]=id;
            return true;
        }
        internal static Systems Read(GSSettings settings)=>settings!=null&&Saved.TryGetValue(settings,out var s)?s:null;
        internal static Systems Read(GalaxyData galaxy)=>galaxy!=null&&Active.TryGetValue(galaxy,out var s)?s:null;
        void Save(){Saved.Remove(GSSettings.Instance);Saved.Add(GSSettings.Instance,this);}
        // Version, efficiency, ejector routing, rocket routing, then one record per hierarchy.
        internal string Encode()=>"2,"+DysonTenths+","+string.Join("~",EjectorRoutes.OrderBy(x=>x.Key).Select(x=>x.Key+":"+x.Value))+
            ","+string.Join("~",RocketRoutes.OrderBy(x=>x.Key).Select(x=>x.Key+":"+x.Value))+"|"+string.Join("|",Groups.Select(g=>g.Encode()));
        void Add(Group group){Groups.Add(group);foreach(int i in group.Ids)membership.Add(i,group);}
        internal static void Decode(string text){
            var parts=text.Split('|');var power=parts[0].Split(',');
            bool old=power.Length==3&&power[0]=="1";
            bool current=power.Length==4&&power[0]=="2";
            if(!old&&!current)return;
            var model=new Systems();
            if(int.TryParse(power[1],out int mult))model.DysonTenths=Math.Max(1,Math.Min(100,mult));
            foreach(var entry in power[2].Split('~')){var pair=entry.Split(':');if(pair.Length==2&&long.TryParse(pair[0],out long k)&&int.TryParse(pair[1],out int v))model.EjectorRoutes[k]=v;}
            foreach(string record in parts.Skip(1)){
                var group=Group.Parse(record,GSSettings.Stars.Count);
                if(group!=null&&!group.Ids.Any(i=>model.Find(i)!=null))model.Add(group);
            }
            if(current)foreach(var entry in power[3].Split('~')){
                var pair=entry.Split(':');
                if(pair.Length==2&&int.TryParse(pair[0],out int key)&&int.TryParse(pair[1],out int target)){
                    var group=model.Find(key);
                    if(group!=null&&group.Ids[0]==key)model.SetRocketTarget(group,target);
                }
            }
            model.placed=true;model.Save();
        }
        internal void Bind(GalaxyData g){
            Active.Remove(g);Active.Add(g,this);
            foreach(var group in Groups){group.Visible=null;if(g.astrosData!=null){group.Move(g,0);group.Correct(g);}}
        }
        internal Group Find(int i)=>membership.TryGetValue(i,out var group)?group:null;
        internal Group Find(GSStar star)=>Find(GSSettings.Stars.IndexOf(star));
        internal string Description(int index){var group=Find(index);return group==null?"":group.Ids.Length+" stars · "+(group.Motion.Exotic>0&&!group.Motion.Circular?group.Motion.ExoticName:group.Motion.Topology(group.Motion.Root));}
        static void NameGroup(Group group,HashSet<string> used){
            var stars=GSSettings.Stars;var root=stars[group.Ids[0]].Name;
            int k=2;string prefix=root;
            while(group.Ids.Select((_,i)=>prefix+" "+(char)('A'+i)).Any(used.Contains))prefix=root+" "+k++;
            for(int i=0;i<group.Ids.Length;i++){
                var s=stars[group.Ids[i]];s.Name=prefix+" "+(char)('A'+i);used.Add(s.Name);
                int domain=group.Motion.Domain[i];
                if(domain>=0&&domain!=i){
                    string suffix=domain==group.Motion.Root?"": " "+string.Concat(Enumerable.Range(0,group.Ids.Length).Where(k=>(group.Motion.Nodes[domain].Mask&(1<<k))!=0).Select(k=>(char)('A'+k)));
                    s.genData.Set("multiPlanetPrefix",prefix+suffix);
                }
            }
        }
        internal static void Generate(GSGenPreferences prefs, ref GSStar birth, string selected)
        {
            int chance=Math.Max(0,Math.Min(100,prefs.GetInt("multipleRate",0)));
            int startingSize=Math.Max(0,Math.Min(6,prefs.GetInt("startingSystemSize",0)));
            const int multiplier=10; // No extra Dyson boost in newly generated galaxies.
            if(chance==0 && multiplier==10 && startingSize==0)return;
            var stars=GSSettings.Stars;
            var model=new Systems{DysonTenths=multiplier};
            var random=new System.Random(Cosmos.Mix(GSSettings.Seed,836));
            var used=new HashSet<string>(stars.Select(s=>s.Name));
            // Static GS binaries already have a luminosity budget and a relative offset.
            // Keep them and decorative cores out of the moving hierarchy.
            var eligible=Enumerable.Range(0,stars.Count).Where(i=>!stars[i].Decorative && !stars[i].genData.Get("josefCentralBlackHole",false) &&
                string.IsNullOrEmpty(stars[i].BinaryCompanion)).OrderBy(i=>random.Next()).ToList();
            // Forced natal sizes are independent of the global multiple rate.
            // Do not absorb a native decorative binary into a moving group.
            if(startingSize>0 && !eligible.Contains(stars.IndexOf(birth)) && string.IsNullOrEmpty(selected)){
                var original=birth;
                var replacement=eligible.Select(i=>stars[i]).FirstOrDefault(s=>s.Type==original.Type&&s.Spectr==original.Spectr)
                    ??eligible.Select(i=>stars[i]).FirstOrDefault();
                if(replacement!=null)birth=replacement;
            }
            int home=stars.IndexOf(birth);
            if(eligible.Remove(home))eligible.Insert(0,home);
            for(int i=0;i<eligible.Count-1;)
            {
                bool natal=eligible[i]==home;
                int n=Hierarchy.Count(random,eligible.Count-i,chance,natal?startingSize:0);
                if(n<2){i++;continue;}
                var ids=eligible.GetRange(i,n).ToArray();
                i+=n;
                var array = ids.Select(id => stars[id]).ToArray();
                bool shared=n==2 && prefs.GetBool("sharedBinaryBelt",false);
                Architecture motion;
                if (n == 2)
                {
                    var nodes=Architecture.Plan(n,random).Nodes;
                    foreach(var node in nodes)node.Owner=-1;
                    if(shared)nodes[nodes.Length-1].Owner=0;
                    else for(int j=0;j<n;j++)nodes[j].Owner=j;
                    motion = new Architecture(n,nodes);
                }
                else
                {
                    motion = Architecture.VariedCompact(n, random, array.Select(s => Math.Max(.01, s.mass)).ToArray(),
                        array.Select(Group.Radius).ToArray());
                }
                var group=new Group(ids,motion);
                group.Fit();
                for(int j=0;j<n;j++)
                {
                    var star = stars[ids[j]];
                    star.Decorative = motion.Domain[j] < 0;
                    if (star.Decorative) star.Planets.Clear();
                    else if (motion.Domain[j] != j) star.genData.Set("multiFloor", (float)group.Floor(j));
                }
                model.Add(group);
                NameGroup(group,used);
            }
            if(model.Groups.Count==0 && multiplier==10)return;
            if(!string.IsNullOrEmpty(selected))
            {
                var chosen=stars.FirstOrDefault(s=>s.Name==selected && !s.Decorative);
                if(chosen!=null)birth=chosen;
            }
            model.Save();
        }

        // Called once after GS has assigned the initial cluster layout. Loaded saves
        // supply their own persisted centres and orbital axes.
        private bool placed;
        internal void Place()
        {
            Runtime.Install();
            if(placed || Groups.Count==0)return;
            placed=true;
            var stars=GSSettings.Stars;
            var occupied=new List<(VectorLF3 centre,double radius)>();
            for(int i=0;i<stars.Count;i++)
            {
                var s=stars[i];
                s.assignedIndex=i;
                if(Find(i)!=null || (s.Decorative && !s.genData.Get("josefCentralBlackHole", false)))continue;
                double radius=Math.Max(Group.Radius(s),s.SystemRadius)/60;
                if(!string.IsNullOrEmpty(s.BinaryCompanion))
                    radius=Math.Max(radius,s.genData.Get("binaryOffset",0f)+.05);
                occupied.Add((s.position,radius));
            }
            foreach(var group in Groups)
            {
                group.Compact(GS2.Random.Mix(GSSettings.Seed, group.Ids[0], 99173));
                var centre=stars[group.Ids[0]].position;
                var radius=(group.Motion.Extent+2.25)/60;
                // Search locally before expanding the cluster. A single remote comet
                // should not push every subsequent group out past the previous one.
                bool Clear(VectorLF3 point)
                {
                    foreach(var item in occupied)
                        if((point-item.centre).magnitude < radius+item.radius+.05)return false;
                    return true;
                }
                if(!Clear(centre))
                {
                    var anchor=centre;
                    for(int trial=1;trial<=96;trial++)
                    {
                        var angle=trial*2.399963229728653;
                        var offset=Math.Sqrt(trial)*Math.Max(.5,radius);
                        centre=anchor+new VectorLF3(Math.Cos(angle)*offset,0,Math.Sin(angle)*offset);
                        if(Clear(centre))break;
                    }
                    if(!Clear(centre))
                    {
                        var dir=centre.magnitude>1e-8?centre.normalized:new VectorLF3(1,0,0);
                        centre=dir*(occupied.Max(o=>o.centre.magnitude+o.radius)+radius+.1);
                    }
                }
                group.Centre=centre;
                group.Place();
                occupied.Add((centre,radius));
            }
        }
    }

    internal static class PrimaryDirection
    {
        // Pre-resolve a skip-visibility setter once. No boxed field writes per
        // planet and no FieldAccessException if the live game keeps it private.
        static Action<PlanetData,Vector3> Bind(){
            try{
                var field=typeof(PlanetData).GetField("runtimeLocalSunDirection",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic);
                var dm=new System.Reflection.Emit.DynamicMethod("MultiStarSunDirection",typeof(void),new[]{typeof(PlanetData),typeof(Vector3)},typeof(PlanetData),true);
                var il=dm.GetILGenerator();il.Emit(System.Reflection.Emit.OpCodes.Ldarg_0);il.Emit(System.Reflection.Emit.OpCodes.Ldarg_1);il.Emit(System.Reflection.Emit.OpCodes.Stfld,field);il.Emit(System.Reflection.Emit.OpCodes.Ret);
                return (Action<PlanetData,Vector3>)dm.CreateDelegate(typeof(Action<PlanetData,Vector3>));
            }catch(Exception e){MultiLog.Warn("MultiStar: native solar direction unavailable: "+e);return null;}
        }
        static readonly Action<PlanetData,Vector3> setter=Bind();
        internal static void Set(PlanetData p,Vector3 value)=>setter?.Invoke(p,value);
    }

    [HarmonyPatch(typeof(GalaxyData),"UpdatePoses")]
    internal static class MotionPatch
    {
        [HarmonyPriority(Priority.First)]
        static void Prefix(GalaxyData __instance,double __0){var model=Systems.Read(__instance);if(model==null||__instance.astrosData==null||__instance.stars==null)return;foreach(var group in model.Groups)group.Move(__instance,__0);}
        [HarmonyPriority(Priority.Last)]
        static void Postfix(GalaxyData __instance){var model=Systems.Read(__instance);if(model==null||__instance.astrosData==null||__instance.stars==null)return;var local=GameMain.data==null?null:GameMain.localPlanet;foreach(var group in model.Groups)group.Correct(__instance,local);}
    }
    // Keep predictions (including ships' intercepts) in the same universal frame.
    [HarmonyPatch(typeof(PlanetData),"PredictUPose")]
    internal static class PredictOrbit
    {
        static bool failed;
        static void Postfix(PlanetData __instance,double __0,ref VectorLF3 __1){
            if(failed)return;
            try{Apply(__instance,__0,ref __1);}catch(Exception e){failed=true;MultiLog.Warn("MultiStar: orbit prediction disabled: "+e);}
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Apply(PlanetData p,double time,ref VectorLF3 pos){var group=p.star==null?null:Systems.Read(p.galaxy)?.Find(p.star.index);if(group==null)return;
            int slot=group.Slot(p.star.index);if(group.Motion.Domain[slot]<0)return;
            p.PredictPose(time,out VectorLF3 relative,out Quaternion unused);
            pos=group.PredictOrigin(slot,time)+relative*40000.0;
        }
    }
    [HarmonyPatch(typeof(StarData),"get_systemRadius")]
    internal static class SystemRadiusPatch
    {
        static void Postfix(StarData __instance,ref float __result){
            var group=Systems.Read(__instance.galaxy)?.Find(__instance.index);if(group!=null)__result+=(float)group.OwnerOffset(group.Slot(__instance.index));
        }
    }
    // GS performs locality against a sphere centered on the *stellar* body.
    // Extend only occupied MultiStar domains by the conservative barycentre offset.
    [HarmonyPatch(typeof(HandleLocalStarPlanets),"TransitionDistance",new Type[]{typeof(StarData)})]
    internal static class LocalityPatch
    {
        static void Postfix(StarData __0,ref double __result){
            var group=Systems.Read(__0.galaxy)?.Find(__0.index);if(group!=null)__result+=group.OwnerOffset(group.Slot(__0.index))*40000.0;
        }
    }
    [HarmonyPatch(typeof(GS2),"GetBinaryStarHost")]
    internal static class EmptyStarHost
    {
        static void Postfix(GSStar __0,ref GSStar __result){
            if(__result!=null||__0==null||!__0.Decorative)return;
            var group=Systems.Read(GSSettings.Instance)?.Find(__0);if(group==null)return;
            int slot=group.Slot(GSSettings.Stars.IndexOf(__0));
            int owner=group.Motion.Nodes.Select((b,i)=>b.Owner>=0&&(b.Mask&(1<<slot))!=0?(int?)i:null).FirstOrDefault(i=>i.HasValue)??-1;
            __result=GSSettings.Stars[group.Ids[owner>=0?group.Motion.Nodes[owner].Owner:0]];
        }
    }
}
