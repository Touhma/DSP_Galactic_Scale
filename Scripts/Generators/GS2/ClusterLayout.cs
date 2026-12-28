using System;
using System.Collections.Generic;

namespace GalacticScale.Generators
{
    internal static class ClusterLayout
    {
        internal static void Apply(GSStars stars, int seed, int shape, int diameter, double gap, bool core)
        {
            var hosts = new List<GSStar>();
            var radii = new List<double>();
            var model = MultiStar.Systems.Read(GSSettings.Instance);
            var groups = new HashSet<MultiStar.Group>();
            double coreExtent=0;
            for (int i = 0; i < stars.Count; i++)
            {
                var star = stars[i];
                // The central object now generates normal planets. Keep it
                // at the origin and reserve its actual occupied radius.
                if(star.genData.Get("josefCentralBlackHole",false)){
                    star.position=VectorLF3.zero;
                    coreExtent=Math.Max(star.RadiusLY,star.SystemRadius/60d);
                    continue;
                }
                var group = model?.Find(i);
                if (group != null)
                {
                    if (!groups.Add(group)) continue;
                    group.Compact(GS2.Random.Mix(GSSettings.Seed, group.Ids[0], 99173));
                    hosts.Add(stars[group.Ids[0]]);
                    radii.Add((group.Motion.Extent + 2.25) / 60d);
                    continue;
                }
                if (star.Decorative)
                {
                    // A native binary companion is relative to its primary.

                    continue;
                }
                hosts.Add(star);
                var radius = Math.Max(star.RadiusLY, star.SystemRadius / 60d);
                if (!string.IsNullOrEmpty(star.BinaryCompanion))
                    radius = Math.Max(radius, star.genData.Get("binaryOffset", 0f) + .05);
                radii.Add(radius);
            }

            var arms = shape == 5 ? -1 : shape == 1 ? 0 : (shape - 1) * 2;
            var points = Generate(seed, hosts.Count, arms, diameter, gap, core, radii.ToArray(), coreExtent);
            for (var i = 0; i < hosts.Count; i++) hosts[i].position = points[i];
        }

        internal static VectorLF3[] Generate(int seed, int count, int arms, int diameter, double gap, bool core, double[] radii = null, double coreExtent = 0)
        {
            if (count == 0) return Array.Empty<VectorLF3>();
            gap = Math.Max(.1, gap);
            var points = new VectorLF3[count];
            var acceptedGaps = new double[count];
            var random = new System.Random(seed);
            double turn = random.NextDouble() * 2 * Math.PI;
            // Original Orbis spiral geometry, sampled once per SYSTEM centre.
            // Keep the TEST4 local clearance resolver rather than scaling every
            // system when a single large group needs additional clearance.
            var rng = new System.Random(unchecked(seed ^ (34975 + count * 13 + arms * 71)));
            var radius = Math.Max(diameter * .5, gap * (arms > 0 ? Math.Sqrt(count) * 1.05 : arms == -1 ? Math.Pow(count, 1.0 / 3) * .85 : Math.Sqrt(count) * .85));
            // Small, stratified central bulge, taking only the innermost 8%
            // of disk/spiral systems (5% of sphere systems). The rest retain
            // exactly their original samples and the same nominal radius.
            int bulgeCount=count>=8?Math.Max(1,(int)Math.Round(count*(arms==-1?.05:.08))):0;
            var bulgeRng=new System.Random(unchecked(seed^0x42179));
            for (var i = 0; i < count; i++)
            {
                var arm = arms <= 0 ? 0 : i % arms;
                int total = arms <= 0 ? count : (count + arms - 1 - arm) / arms;
                double r, angle, height;
                bool diffuse = arms > 0 && (GS2.Random.Mix(seed, i, 2841) & int.MaxValue) % 100 < (arms == 6 ? 7 : 10);
                if (arms > 0 && !diffuse)
                {
                    var rank = i / arms;
                    double u = (rank + .5 + (rng.NextDouble() - .5) * Math.Min(.96, total * .35)) / total;
                    u = Math.Max(.002, Math.Min(.998, u));
                    r = .08 + .90 * Math.Pow(u, .79);
                    angle = turn + arm * (2 * Math.PI / arms) + (arms == 2 ? 4.7 : arms == 4 ? 3.5 : 2.7) * Math.Pow(r, .76);
                    angle += (rng.NextDouble() + rng.NextDouble() - 1) * (arms == 6 ? (.135 + .022 / r) : (.23 + .040 / r));
                    height = (rng.NextDouble() + rng.NextDouble() - 1) * (arms == 6 ? (.035 + .03 * (1-r)) : (.055 + .055 * (1-r)));
                }
                else if (diffuse)
                {
                    angle = 2 * Math.PI * rng.NextDouble();
                    r = Math.Sqrt(rng.NextDouble());
                    height = .07 * (rng.NextDouble() + rng.NextDouble() + rng.NextDouble() - 1.5);
                }
                else
                {
                    double u = (i + .5) / count;
                    angle = turn + i * 2.399963229728653;
                    r = arms == -1 ? Math.Pow(u, 1.0 / 3) : Math.Sqrt(u);
                    height = arms == -1 ? r * (2 * ((i * .618033988749895) % 1) - 1) : (rng.NextDouble() - .5) * .06;
                    if (arms == -1) r = Math.Sqrt(Math.Max(0, r*r - height*height));
                }
                if(i<bulgeCount){
                    double u=(i+.25+.25*bulgeRng.NextDouble())/bulgeCount;
                    angle=turn+i*2.399963229728653+(bulgeRng.NextDouble()-.5)*.24;
                    if(arms==-1){
                        double distance=.015+.34*Math.Pow(u,1d/3d);
                        double cos=2*bulgeRng.NextDouble()-1;
                        height=distance*cos;r=distance*Math.Sqrt(1-cos*cos);
                    }else{
                        r=.012+.18*Math.Sqrt(u);
                        height=.035*(bulgeRng.NextDouble()+bulgeRng.NextDouble()-1);
                    }
                }
                var anchor = new VectorLF3(radius * r * Math.Cos(angle), radius * height, radius * r * Math.Sin(angle));
                var candidate = anchor;
                // Resolve only the conflicting system. Never rescale the entire
                // galaxy because one unusually large planetary system was rolled.
                for (int trial = 0; !Clear(points, acceptedGaps, i, candidate, gap, radius, core, radii, coreExtent); trial++)
                {
                    var offset = LocalGap(anchor.magnitude, radius, gap) * .22 * Math.Sqrt(trial + 1);
                    var theta = turn + trial * 2.399963229728653;
                    var y = arms == -1 ? offset * Math.Sin(trial * .73) * .5 : arms > 0 ? offset * Math.Sin(trial * .73) * .2 : 0;
                    candidate = new VectorLF3(anchor.x + Math.Cos(theta)*offset, anchor.y + y, anchor.z + Math.Sin(theta)*offset);
                    if (trial > 4096)
                    {
                        double distance = Math.Max(Math.Max(radius, anchor.magnitude), core ? coreExtent+(radii==null?0:radii[i])+.05 : 0) + gap;
                        for (int j = 0; j < i; j++) distance = Math.Max(distance, points[j].magnitude + Math.Max(gap, radii == null ? 0 : radii[i] + radii[j] + .05));
                        candidate = new VectorLF3(distance * Math.Cos(angle), 0, distance * Math.Sin(angle));
                        if (Clear(points, acceptedGaps, i, candidate, gap, radius, core, radii, coreExtent)) break;
                    }
                }
                points[i] = candidate;
                acceptedGaps[i]=LocalGap(candidate.magnitude,radius,gap);
            }
            return points;
        }

        internal static double LocalGap(double distance, double radius, double gap)
        {
            // Smooth transition: only the inner 27% of the radius permits
            // closer centres. At the outer edge the original gap is exact.
            double t=Math.Max(0,Math.Min(1,distance/Math.Max(.01,radius*.27)));
            return gap*(.45+.55*t*t*(3-2*t));
        }
        private static bool Clear(VectorLF3[] points, double[] acceptedGaps, int count, VectorLF3 candidate, double gap, double radius, bool core, double[] radii,double coreExtent)
        {
            double local=LocalGap(candidate.magnitude,radius,gap);
            double extent=radii==null?0:radii[count];
            double coreMinimum=core?Math.Max(local,coreExtent+extent+.05):.00001;
            if(candidate.sqrMagnitude<coreMinimum*coreMinimum)return false;
            for(int j=0;j<count;j++){
                double minimum=Math.Max(local,acceptedGaps[j]);
                double required=radii==null?0:extent+radii[j]+.05;
                double separation=Math.Max(minimum,required);
                if((candidate-points[j]).sqrMagnitude<separation*separation)return false;
            }
            return true;
        }

    }
}
