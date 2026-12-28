using System;
using System.Linq;
using System.Collections.Generic;

namespace GalacticScale.MultiStar
{
    // A binary hierarchy is a tree of barycentres, never a free N-body simulation.
    // Leaves are the actual stars. Each occupied node has exactly one vanilla
    // StarData owner, which may be one of its members but not another domain's owner.
    internal sealed class Branch
    {
        internal int Left=-1,Right=-1,Owner=-1,Mask;
        internal double Axis,Phase,Mass,Extent,Floor,Period;
        internal bool HasPlanets;
        internal int[] Children;
        internal int Band;
        internal double Track,TrackPhase,Tilt,Longitude,TrackPeriod;
        internal bool Leaf=>Children==null&&Left<0;
        internal int[] ChildNodes=>Children??(Leaf?Array.Empty<int>():new[]{Left,Right});
    }
    internal sealed class Architecture
    {
        internal readonly int Count;
        internal readonly Branch[] Nodes;
        internal readonly int[] Domain;
        internal readonly double Speed,MinimumPeriod;
        internal readonly int Exotic;
        internal bool Circular=>Exotic==7;
        internal bool Common=>Exotic>0&&Exotic<6;
        internal int Root=>Nodes.Length-1;
        internal double Extent=>Nodes[Root].Extent;
        internal Architecture(int n,Branch[] nodes,double speed=1,double minimumPeriod=1000,int exotic=0){
            Count=n;Nodes=nodes;Exotic=exotic;Speed=speed;MinimumPeriod=minimumPeriod;Domain=Enumerable.Repeat(-1,n).ToArray();
            if(n<2||n>6||(exotic==7?nodes.Length<n+1||nodes.Length>2*n-1:nodes.Length!=2*n-1))throw new ArgumentException("MultiStar tree size");
            var parents=new int[nodes.Length];
            for(int i=0;i<nodes.Length;i++){
                var b=nodes[i];
                if(i<n){if(!b.Leaf||b.Right!=-1)throw new ArgumentException("MultiStar leaf");b.Mask=1<<i;}
                else {
                    var children=b.ChildNodes;
                    if(children.Length<2||(!Circular&&children.Length!=2))throw new ArgumentException("MultiStar hierarchy");
                    b.Mask=0;
                    foreach(int child in children){
                        if(child<0||child>=i||(b.Mask&nodes[child].Mask)!=0)throw new ArgumentException("MultiStar hierarchy");
                        parents[child]++;b.Mask|=nodes[child].Mask;
                    }
                }
                if(b.Owner>=0){
                    if(b.Owner>=n||(b.Mask&(1<<b.Owner))==0||Domain[b.Owner]>=0)throw new ArgumentException("MultiStar owner");
                    Domain[b.Owner]=i;
                }
            }
            if(nodes[Root].Mask!=(1<<n)-1||parents.Where((p,i)=>i!=Root).Any(p=>p!=1)||Domain[0]<0)throw new ArgumentException("MultiStar root");
            if(exotic<0||exotic>7||(Common&&(n<3||Domain[0]!=Root||Domain.Count(d=>d>=0)!=1)))throw new ArgumentException("MultiStar exotic domain");
        }
        internal static Architecture Plan(int n,Random r,int mode=0){
            var nodes=Enumerable.Range(0,n).Select(_=>new Branch()).ToList();
            int depthLimit=n<=3?2:n>=5&&r.Next(100)<18?4:3;
            int Split(int begin,int length,int depth){
                if(length==1)return begin;
                // Bound excessive nesting, but permit lopsided systems as well
                // as 2+2, 2+3, 3+3, 2+4 and other combinations.
                int cap=1<<(depthLimit-depth-1);
                int lo=Math.Max(1,length-cap),hi=Math.Min(length-1,cap);
                int left=r.Next(lo,hi+1);
                if(length>=4&&r.Next(100)<38)left=length/2;
                int a=Split(begin,left,depth+1),b=Split(begin+left,length-left,depth+1);
                nodes.Add(new Branch{Left=a,Right=b,Mask=nodes[a].Mask|nodes[b].Mask,Phase=r.NextDouble()*2*Math.PI});
                return nodes.Count-1;
            }
            for(int i=0;i<n;i++)nodes[i].Mask=1<<i;
            int root=Split(0,n,0),used=0;
            void Own(int node){
                int available=nodes[node].Mask&~used;
                if(available==0)return;
                int leaf=0;while((available&(1<<leaf))==0)leaf++;
                nodes[node].Owner=leaf;used|=1<<leaf;
            }
            void Populate(int node,bool required){
                var b=nodes[node];
                if(!required&&r.Next(100)<24)return;
                if(b.Leaf){Own(node);return;}
                // Entire pairs, triples, quadruples, quintuples and sextuples
                // can have a common exterior planetary belt.
                if(r.Next(100)<(node==root?31:48)){Own(node);return;}
                Populate(b.Left,required);Populate(b.Right,false);
                // Sometimes a free member owns a further circummultiple belt.
                if(node==root&&r.Next(100)<10&&(b.Mask&~used)!=0)Own(node);
            }
            if(n==2&&mode==1)Own(root);
            else if(n==2&&mode==2){Own(0);Own(1);}
            else Populate(root,true);
            return new Architecture(n,nodes.ToArray());
        }
        // An ordered recursive partition of the stars; each parent contains
        // one or several concentric circular tracks. Each track distributes
        // its child centres uniformly, with a common inclination and period.
        internal static Architecture CircularPlan(int n,Random r,int mode=0,bool anchored=false){
            var nodes=Enumerable.Range(0,n).Select(i=>new Branch{Mask=1<<i}).ToList();
            int Split(int begin,int length,int depth){
                if(length==1)return begin;
                int k=anchored&&depth<3?2:depth>=2?length:r.Next(2,length+1);
                var sizes=Enumerable.Repeat(1,k).ToArray();
                for(int j=k;j<length;j++)sizes[r.Next(k)]++;
                var children=new int[k];int start=begin;
                for(int j=0;j<k;j++){children[j]=Split(start,sizes[j],depth+1);start+=sizes[j];}
                int band=0,cursor=0;
                // The hierarchical family has a central star (or central subsystem)
                // plus one or more moving companions. The stationary child has no orbital period.
                if(anchored){
                    int central=children[0];nodes[central].Band=-1;cursor=1;
                }
                while(cursor<k){
                    // Single shared ring frequently, otherwise arbitrary
                    // ordered partition into concentric rings (including 3+3).
                    int size=r.Next(100)<38?k-cursor:r.Next(1,k-cursor+1);
                    double phase=2*Math.PI*r.NextDouble(),tilt=r.Next(100)<45?0:r.NextDouble()*.95,longitude=r.NextDouble()*2*Math.PI;
                    for(int j=0;j<size;j++){
                        var c=nodes[children[cursor+j]];c.Band=band;c.TrackPhase=phase+2*Math.PI*j/size;c.Tilt=tilt;c.Longitude=longitude;
                    }
                    cursor+=size;band++;
                }
                nodes.Add(new Branch{Children=children,Mask=children.Aggregate(0,(mask,i)=>mask|nodes[i].Mask)});
                return nodes.Count-1;
            }
            int root=Split(0,n,0),used=0;
            void Own(int i){
                int available=nodes[i].Mask&~used;
                if(available==0)return;
                int slot=0;while((available&(1<<slot))==0)slot++;
                nodes[i].Owner=slot;used|=1<<slot;
            }
            void Populate(int i,bool required){
                var b=nodes[i];if(!required&&r.Next(100)<24)return;
                if(b.Leaf||r.Next(100)<(i==root?38:50)){Own(i);return;}
                for(int k=0;k<b.Children.Length;k++)Populate(b.Children[k],required&&k==0);
                if(i==root&&r.Next(100)<10)Own(i);
            }
            if(n==2&&mode==1)Own(root);
            else if(n==2&&mode==2){Own(0);Own(1);}
            else Populate(root,true);
            return new Architecture(n,nodes.ToArray(),1,1000,7);
        }
        void FitCircular(double[] mass,double[] radius,Func<int,double,double> fitPlanets,bool frozen){
            for(int i=0;i<Nodes.Length;i++){
                var b=Nodes[i];b.HasPlanets=b.Owner>=0;
                if(b.Leaf){b.Mass=Math.Max(.01,mass[i]);b.Extent=Math.Max(.001,radius[i]);b.Floor=b.Extent*1.17+.035;}
                else{
                    b.Mass=b.Children.Sum(c=>Nodes[c].Mass);
                    b.HasPlanets|=b.Children.Any(c=>Nodes[c].HasPlanets);
                    double edge=0,previousPeriod=0;
                    foreach(var band in b.Children.GroupBy(c=>Nodes[c].Band).OrderBy(g=>g.Key)){
                        int[] members=band.ToArray();double extent=members.Max(c=>Nodes[c].Extent);
                        if(band.Key<0){
                            if(members.Length!=1)throw new InvalidOperationException("Multiple central children");
                            var central=Nodes[members[0]];central.Track=0;central.TrackPeriod=0;
                            edge=Math.Max(edge,extent);previousPeriod=Math.Max(previousPeriod,central.Period*3);continue;
                        }
                        double track;
                        if(frozen)track=Nodes[members[0]].Track;
                        else{
                            track=Math.Max(.105,edge+1.35*extent+.075);
                            if(members.Length>1)track=Math.Max(track,(2.7*extent+.075)/(2*Math.Sin(Math.PI/members.Length)));
                            // Distinct rings cannot cross, even when inclined.
                            // The radial shells include the complete child
                            // envelopes, not just stellar discs.
                        }
                        double period=Math.Max(MinimumPeriod,Dynamics.Period(track,b.Mass)/Speed);
                        period=Math.Max(period,3*members.Max(c=>Nodes[c].Period));
                        period=Math.Max(period,previousPeriod*1.30);
                        foreach(int child in members){
                            var c=Nodes[child];c.Track=track;c.TrackPeriod=period;
                        }
                        edge=Math.Max(edge,track+extent);previousPeriod=period;
                    }
                    b.Axis=b.Children.Max(c=>Nodes[c].Track);
                    b.Period=previousPeriod;b.Extent=edge;b.Floor=edge*1.25+.075;
                }
                if(b.Owner>=0)b.Extent=Math.Max(b.Extent,fitPlanets(b.Owner,b.Floor));
            }
        }
        internal Point CircularOffset(int child,double phase){
            var c=Nodes[child];double x=c.Track*Math.Cos(phase),z=c.Track*Math.Sin(phase);
            double y=z*Math.Sin(c.Tilt);z*=Math.Cos(c.Tilt);
            double cos=Math.Cos(c.Longitude),sin=Math.Sin(c.Longitude);
            return new Point(x*cos-z*sin,y,x*sin+z*cos);
        }
        internal double TrackAngle(int child,double time){
            var c=Nodes[child];return c.TrackPeriod<=0?0:c.TrackPhase+2*Math.PI*(time%c.TrackPeriod)/c.TrackPeriod;
        }
        void MoveCircular(int i,double time,Point[] positions){
            var b=Nodes[i];if(b.Leaf)return;
            var center=positions[i];
            foreach(int child in b.Children){
                var p=CircularOffset(child,TrackAngle(child,time));
                positions[child]=new Point(center.X+p.X,center.Y+p.Y,center.Z+p.Z);
                MoveCircular(child,time,positions);
            }
        }
        internal static Architecture ExoticPlan(int n,Random r,int kind=0){
            if(kind==0)kind=r.Next(1,7);
            var t=Plan(n,r);
            if(kind<6){foreach(var node in t.Nodes)node.Owner=-1;t.Nodes[t.Root].Owner=0;}
            return new Architecture(n,t.Nodes,1,1000,kind);
        }
        internal string ExoticName=>new[]{"","Ring","Crossed planes","Compound","Choreography","Rosette","Hybrid","Circular"}[Exotic];
        // All paths have a synchronized circular projection plus a bounded
        // harmonic displacement. The weighted centre is removed at every pose.
        // No gravity integration, no accumulating errors or random near misses.
        Point Raw(int star,double phase){
            double a=phase+2*Math.PI*star/Count, c=Math.Cos(a),s=Math.Sin(a);
            double x=c,y=0,z=s;
            if(Exotic==2)y=.8*Math.Sin(a+2.39996323*star);
            if(Exotic==3){double h=(2*Count-1)*a;x+=.24*Math.Cos(h);z+=.24*Math.Sin(h);}
            if(Exotic==4){y=.65*Math.Sin(2*a+.35);z=s;}
            if(Exotic==5){double r=1+.20*Math.Cos(3*a);x*=r;z*=r;}
            // The choreography is a figure-eight in a vertical projection,
            // while its horizontal circular projection keeps all suns apart.
            double axis=Nodes[Root].Axis;
            return new Point(axis*x,axis*y,axis*z);
        }
        internal double ExoticPhase(double time)=>Nodes[Root].Phase+2*Math.PI*(time%Nodes[Root].Period)/Nodes[Root].Period;
        internal Point ExoticPoint(int node,double phase){
            if(node==Root)return default;
            var b=Nodes[node];double x=0,y=0,z=0;
            for(int i=0;i<Count;i++){
                double w=Nodes[i].Mass*((((b.Mask>>i)&1)!=0?1/b.Mass:0)-1/Nodes[Root].Mass);
                var p=Raw(i,phase);x+=p.X*w;y+=p.Y*w;z+=p.Z*w;
            }
            return new Point(x,y,z);
        }
        void FitExotic(double[] mass,double[] radius,Func<int,double,double> fitPlanets,bool frozen){
            for(int i=0;i<Nodes.Length;i++){
                var b=Nodes[i];b.Mass=b.Leaf?Math.Max(.01,mass[i]):Nodes[b.Left].Mass+Nodes[b.Right].Mass;
                b.HasPlanets=i==Root;b.Extent=0;
            }
            var root=Nodes[Root];
            // Reverse triangle inequality: for compound/rosette paths
            // subtract at most twice the bounded perturbation amplitude.
            double sep=2*Math.Sin(Math.PI/Count)-(Exotic==3?.48:Exotic==5?.40:0);
            if(!frozen)root.Axis=Math.Max(.15,(2.7*radius.Max()+.10)/sep);
            double bound=(Exotic==2?Math.Sqrt(1+.8*.8):Exotic==3?1.24:Exotic==4?Math.Sqrt(1+.65*.65):Exotic==5?1.20:1);
            root.Period=Math.Max(MinimumPeriod,Dynamics.Period(root.Axis,root.Mass)/Speed);
            double extent=0;
            for(int i=0;i<Count;i++){
                // p_i minus weighted centroid = sum_j w_j(p_i-p_j).
                double edge=2*bound*root.Axis*(1-Nodes[i].Mass/root.Mass)+radius[i];
                Nodes[i].Extent=radius[i];extent=Math.Max(extent,edge);
            }
            for(int i=Count;i<Root;i++){Nodes[i].Axis=root.Axis;Nodes[i].Period=root.Period;}
            root.Floor=Math.Max(root.Axis*2.8,extent*1.22+.08);
            root.Extent=Math.Max(extent,fitPlanets(0,root.Floor));
        }
        internal static Architecture Compact(int n,Random r,int mode,double[] mass,double[] radius,double[] lum,double span){
            // Estimate occupied planetary regions before generating the worlds.
            // Keep the first reasonably compact random layout; if the stars are
            // exceptional use the smallest safe candidate, not an unsafe cap.
            double target=Math.Max(42,Math.Max(radius.Max()*14,span*14));
            Architecture best=null;double score=double.MaxValue;
            int tries=n==2&&mode!=0?1:18;
            bool anchored=r.Next(100)<30;
            for(int i=0;i<tries;i++){
                var t=CircularPlan(n,r,mode,anchored);
                t.Fit(mass,radius,(slot,floor)=>Math.Max(floor,Math.Sqrt(Math.Max(.001,t.Light(slot,lum)))*1.3)+span);
                if(t.Extent<=target)return t;
                if(t.Extent<score){best=t;score=t.Extent;}
            }
            return best;
        }
        // Bound each stellar body's distance from the system centre through
        // the complete nesting chain. This excludes the outer planetary belt.
        internal double StellarDiameterBound()
        {
            if (Common) return 2 * Nodes[Root].Axis * 2.5;
            double Walk(int i, double offset)
            {
                var node = Nodes[i];
                if (node.Leaf) return offset;
                double max = 0;
                foreach (var child in node.ChildNodes)
                {
                    double distance = Circular ? Nodes[child].Track : node.Axis * (node.Mass - Nodes[child].Mass) / Math.Max(.01, node.Mass);
                    max = Math.Max(max, Walk(child, offset + distance));
                }
                return max;
            }
            return 2 * Walk(Root, 0);
        }
        // A category is chosen before testing any spatial fit. Fitting may
        // choose a smaller member of that family, never a different planet layout.
        internal static int RollPlanetLayout(Random r)
        {
            int roll = r.Next(100);
            return roll < 30 ? 0 : roll < 60 ? 1 : roll < 85 ? 2 : 3;
        }
        internal static Architecture AssignPlanetDomains(Architecture tree, int layout, Random r)
        {
            int n=tree.Count, root=tree.Root;
            var inner=Enumerable.Range(n,root-n).ToArray();
            var chosen=new List<int>();
            if(layout==0){
                chosen.Add(0);
                chosen.AddRange(Enumerable.Range(1,n-1).OrderBy(_=>r.Next()).Take(r.Next(1,n)));
            }else if(layout==3){chosen.Add(root);}
            else if(layout==1 && n>=4){
                var pairs=(from a in inner from b in inner where a<b && (tree.Nodes[a].Mask&tree.Nodes[b].Mask)==0 && ((tree.Nodes[a].Mask|tree.Nodes[b].Mask)&1)!=0 select new[]{a,b}).ToArray();
                if(pairs.Length==0)return null;
                chosen.AddRange(pairs[r.Next(pairs.Length)]);
            }else{
                // Triples cannot contain two disjoint multi-star branches;
                // a pair with an independent third star is their equivalent.
                if(inner.Length==0){
                    if(layout==1)return null;
                    chosen.Add(0);chosen.Add(root);
                }else{
                    int shared=inner[r.Next(inner.Length)];
                    chosen.Add(shared);
                    var outside=Enumerable.Range(0,n).Where(k=>(tree.Nodes[shared].Mask&(1<<k))==0).ToArray();
                    if(outside.Contains(0))chosen.Add(0);
                    else chosen.Add(outside[r.Next(outside.Length)]);
                    foreach(int k in outside)if(!chosen.Contains(k)&&r.Next(100)<40)chosen.Add(k);
                }
            }
            foreach(var node in tree.Nodes)node.Owner=-1;
            int used=0;
            // Owners of narrow domains first: an overlapping outer belt (if
            // present) uses another member, not the existing planet owner.
            foreach(int i in chosen.OrderBy(i=>i)){
                int available=tree.Nodes[i].Mask&~used;
                if(available==0)return null;
                int slot=0;while((available&(1<<slot))==0)slot++;
                tree.Nodes[i].Owner=slot;used|=1<<slot;
            }
            if((used&1)==0)return null;
            return new Architecture(n,tree.Nodes,tree.Speed,tree.MinimumPeriod,tree.Exotic);
        }
        internal static Architecture VariedCompact(int n, Random r, double[] mass, double[] radius)
        {
            int layout=RollPlanetLayout(r);
            bool binaryTree=r.Next(100)<28;
            bool anchored=!binaryTree&&r.Next(100)<42;
            bool allowFlatRing=!binaryTree&&!anchored&&r.Next(100)<28;
            Architecture best=null;
            double smallest=double.MaxValue;
            for(int attempt=0;attempt<128;attempt++){
                // A disjoint subsystem choice needs actual internal branches.
                // Try a binary partition late if a flat circular family cannot supply them.
                // Prefer the initially selected family. Only after several
                // tries, allow other *nonflat* families with the same domains.
                bool useTree=attempt<28?binaryTree:attempt%5==0;
                bool useAnchor=attempt<28?anchored:attempt%4==0;
                var t=useTree?Plan(n,r):CircularPlan(n,r,0,useAnchor);
                bool flat=t.Circular&&t.Nodes[t.Root].Children.Length==n&&t.Nodes[t.Root].Children.Select(c=>t.Nodes[c].Band).Distinct().Count()==1;
                if(flat&&!allowFlatRing)continue;
                t=AssignPlanetDomains(t,layout,r);
                if(t==null)continue;
                t.Fit(mass,radius,(slot,floor)=>Math.Max(2.35,floor+1.6)+.08);
                double size=t.StellarDiameterBound();
                // Allow a little extra space for independent belts.
                if(size<=18.5)return t;
                if(size<smallest){smallest=size;best=t;}
            }
            if(best!=null)return best;
            // The chosen category is never traded for an all-exterior belt.
            // This should be unreachable except pathological random streams.
            for(int i=0;i<256;i++){
                var t=AssignPlanetDomains(Plan(n,r),layout,r);
                if(t==null)continue;
                t.Fit(mass,radius,(slot,floor)=>Math.Max(2.35,floor+1.6)+.08);
                return t;
            }
            throw new InvalidOperationException("Unable to build requested planetary layout");
        }
        // Bottom-up fitting: an inner node's entire envelope (including planets)
        // is known before we choose the distance to the other branch. A parent
        // planet belt, if present, is moved outside both child subtrees.
        internal void Fit(double[] mass,double[] radius,Func<int,double,double> fitPlanets,bool frozen=false){
            if(Circular){FitCircular(mass,radius,fitPlanets,frozen);return;}
            if(Common){FitExotic(mass,radius,fitPlanets,frozen);return;}
            for(int i=0;i<Nodes.Length;i++){
                var b=Nodes[i];b.HasPlanets=b.Owner>=0;
                if(b.Leaf){b.Mass=Math.Max(.01,mass[i]);b.Extent=Math.Max(.001,radius[i]);b.Floor=b.Extent*1.17+.035;}
                else {
                    var a=Nodes[b.Left];var c=Nodes[b.Right];b.Mass=a.Mass+c.Mass;
                    if(!frozen){
                        double axis=1.28*(a.Extent+c.Extent)+.045;
                        axis=Math.Max(axis,3.8*Math.Max(a.Axis,c.Axis));
                        if(a.Leaf&&c.Leaf)axis=Math.Max(axis,2.1*(radius[b.Left]+radius[b.Right])+.075);
                        // Bound the zones more strongly when either branch has planets.
                        if(a.HasPlanets)axis=Math.Max(axis,a.Extent*(1.55+1.35*Math.Pow(b.Mass/a.Mass,1.0/3))+.09);
                        if(c.HasPlanets)axis=Math.Max(axis,c.Extent*(1.55+1.35*Math.Pow(b.Mass/c.Mass,1.0/3))+.09);
                        b.Axis=Math.Max(.105,axis);
                    }
                    double da=b.Axis*c.Mass/b.Mass,dc=b.Axis*a.Mass/b.Mass;
                    double stretch=Exotic==6?1.12:1;
                    b.Extent=Math.Max(stretch*da+a.Extent,stretch*dc+c.Extent);
                    // Circular hierarchical orbit approximation; preserve a larger
                    // exclusion region than the solid geometry alone requires.
                    b.Floor=Math.Max(2.8*b.Axis,b.Extent*1.12+.05);
                    b.Period=Math.Max(MinimumPeriod,Dynamics.Period(b.Axis,b.Mass)/Speed);
                    if(MinimumPeriod>=1000)b.Period=Math.Max(b.Period,3*Math.Max(a.Period,c.Period));
                    b.HasPlanets|=a.HasPlanets||c.HasPlanets;
                }
                if(b.Owner>=0)b.Extent=Math.Max(b.Extent,fitPlanets(b.Owner,b.Floor));
            }
        }
        internal void At(double time,Point[] positions){
            if(Circular){positions[Root]=default;MoveCircular(Root,time,positions);return;}
            if(Common){
                double phase=ExoticPhase(time),x=0,y=0,z=0;
                for(int i=0;i<Count;i++){var p=Raw(i,phase);positions[i]=p;double w=Nodes[i].Mass/Nodes[Root].Mass;x+=p.X*w;y+=p.Y*w;z+=p.Z*w;}
                for(int i=0;i<Count;i++){var p=positions[i];positions[i]=new Point(p.X-x,p.Y-y,p.Z-z);}
                for(int i=Count;i<Root;i++){var b=Nodes[i];var a=positions[b.Left];var c=positions[b.Right];double w=Nodes[b.Left].Mass/b.Mass;positions[i]=new Point(a.X*w+c.X*(1-w),a.Y*w+c.Y*(1-w),a.Z*w+c.Z*(1-w));}
                positions[Root]=default;return;
            }
            positions[Root]=default;Move(Root,time,positions);
        }
        void Move(int i,double time,Point[] positions){
            var b=Nodes[i];if(b.Leaf)return;
            var a=Nodes[b.Left];var c=Nodes[b.Right];
            double angle=b.Phase+2*Math.PI*(time%b.Period)/b.Period;
            var off=BranchOffset(i,angle);
            var p=positions[i];double left=c.Mass/b.Mass,right=a.Mass/b.Mass;
            positions[b.Left]=new Point(p.X-left*off.X,p.Y-left*off.Y,p.Z-left*off.Z);
            positions[b.Right]=new Point(p.X+right*off.X,p.Y+right*off.Y,p.Z+right*off.Z);
            Move(b.Left,time,positions);Move(b.Right,time,positions);
        }
        internal Point PositionAt(int node,double time){
            if(Common)return ExoticPoint(node,ExoticPhase(time));
            if(Circular){
                Point total=default;
                while(node!=Root){var off=CircularOffset(node,TrackAngle(node,time));total=new Point(total.X+off.X,total.Y+off.Y,total.Z+off.Z);node=ParentOf(node);}
                return total;
            }
            // No temporary arrays during logistics' future-trajectory queries.
            Point p=default;int i=Root;
            while(i!=node){
                var b=Nodes[i];var a=Nodes[b.Left];var c=Nodes[b.Right];
                double angle=b.Phase+2*Math.PI*(time%b.Period)/b.Period;
                bool inLeft=(a.Mask&Nodes[node].Mask)==Nodes[node].Mask;
                double r=(inLeft?-c.Mass:a.Mass)/b.Mass;
                var off=BranchOffset(i,angle);p=new Point(p.X+r*off.X,p.Y+r*off.Y,p.Z+r*off.Z);
                i=inLeft?b.Left:b.Right;
            }
            return p;
        }
        internal Point BranchOffset(int index,double a){
            var b=Nodes[index];double x=b.Axis*Math.Cos(a),z=b.Axis*Math.Sin(a);
            if(Exotic!=6)return new Point(x,0,z);
            // Tilt the whole relative path rigidly after adding harmonic
            // vertical motion. Length remains in [axis,1.12*axis].
            double y=.42*b.Axis*Math.Sin(2*a+b.Phase),inc=.3+.65*Math.Abs(Math.Sin(b.Phase));
            double yy=y*Math.Cos(inc)+z*Math.Sin(inc),zz=z*Math.Cos(inc)-y*Math.Sin(inc);
            double c=Math.Cos(b.Phase),s=Math.Sin(b.Phase);
            return new Point(x*c-zz*s,yy,x*s+zz*c);
        }
        internal Point ChildOffset(int parent,int child,double a){
            var b=Nodes[parent];var p=BranchOffset(parent,a);double w=child==b.Left?-Nodes[b.Right].Mass/b.Mass:Nodes[b.Left].Mass/b.Mass;
            return new Point(w*p.X,w*p.Y,w*p.Z);
        }
        internal int ParentOf(int child){for(int i=Count;i<Nodes.Length;i++)if(Circular?Array.IndexOf(Nodes[i].Children,child)>=0:Nodes[i].Left==child||Nodes[i].Right==child)return i;return -1;}
        internal double RadiusOfChild(int parent,int child)
        {
            if(Circular)return Nodes[child].Track;
            var b=Nodes[parent];return b.Axis*Nodes[child==b.Left?b.Right:b.Left].Mass/b.Mass;
        }
        internal string Topology(int i){var b=Nodes[i];return b.Leaf?((char)('A'+i)).ToString():Circular?"("+string.Join(" / ",b.Children.GroupBy(c=>Nodes[c].Band).Select(g=>string.Join("+",g.Select(Topology))))+")":"("+Topology(b.Left)+"+"+Topology(b.Right)+")";}
        internal double Light(int owner,double[] luminosities)
        {
            int node=Domain[owner];if(node<0)return 0;
            double sum=0;for(int i=0;i<Count;i++)if((Nodes[node].Mask&(1<<i))!=0)sum+=Math.Max(0,luminosities[i]);
            return sum;
        }
        // Mean incident inverse-square flux, averaged over relative orbital
        // azimuth. Includes real exterior sources, not arbitrary additive bonuses.
        internal double FluxAt(int owner,double orbit,double[] luminance,Point[] positions,bool solarBudget=false){
            var centre=positions[Domain[owner]];double flux=0,peak=0;
            for(int i=0;i<Count;i++){
                double d=Math.Sqrt(centre.D2(positions[i]));
                // Integral of 1/(a²+d²-2ad cos(theta)); soften the impossible
                // crossing limit for numerical safety (the fitter forbids it).
                double f=Math.Max(.000001,Math.Abs(orbit*orbit-d*d));
                if(Exotic>0){double dy=centre.Y-positions[i].Y;f=Math.Sqrt(f*f+4*orbit*orbit*dy*dy);}
                double contribution=Math.Max(0,luminance[i])/f;
                flux+=contribution;peak=Math.Max(peak,contribution);
            }
            return solarBudget?StellarFlux.SolarBudget(peak,flux):flux;
        }
    }
    internal static class OrbitTrace
    {
        internal static double Phase(double x,double z,double axis,double e,double peri){
            double c=Math.Cos(peri),s=Math.Sin(peri),minor=Math.Sqrt(Math.Max(.0001,1-e*e));
            return Math.Atan2((-x*s+z*c)/(axis*minor),(x*c+z*s)/axis+e);
        }
        internal static float FillAlpha(float radius,bool stellar){
            // Smooth only in radius. No angular phase, so the first and last
            // vertices of the closed fill have exactly the same colour.
            float t=Math.Max(0,Math.Min(1,(radius-.8666667f)/.1333333f));
            return (stellar?.018f:.065f)*t*t*(3-2*t);
        }
        internal static Point Offset(double axis,double e,double peri,double phase){
            double c=Math.Cos(peri),s=Math.Sin(peri),x=axis*(Math.Cos(phase)-e),z=axis*Math.Sqrt(Math.Max(.0001,1-e*e))*Math.Sin(phase);
            return new Point(x*c-z*s,0,x*s+z*c);
        }
    }
    internal static class StellarFlux
    {
        internal const double Minimum=.0025;
        internal static float Balance(float ratio)=>ratio>0&&ratio<1?(float)Math.Sqrt(ratio):ratio;
        internal static double Received(double luminosity,double distanceAU)=>Cosmos.Flux(luminosity,distanceAU);
        // Keep the entire received flux for thermal estimates. Only the static
        // gameplay solar multiplier (not actual irradiance) has diminishing
        // returns. One star is unchanged; four equal stars contribute 1.901
        // times one star instead of four times. No fixed secondary bonus.
        internal static double SolarBudget(double strongest,double total){
            if(strongest<=0||total<=0)return 0;
            return strongest*(1+.65*Math.Log(Math.Max(1,total/strongest)));
        }
        // Visual contrast only; the true luminosity and nearby companion
        // appearance are not changed by this remote flare multiplier.
        internal static float VisualAttenuation(double luminosity,double distanceLY,bool hyper)=>hyper?.40f:.60f;
    }
}
