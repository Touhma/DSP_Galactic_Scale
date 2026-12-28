using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Reflection;
using GalacticScale;
using HarmonyLib;
using UnityEngine;

namespace GalacticScale.MultiStar
{
    [HarmonyPatch(typeof(UIStarDetail),"OnStarDataSet")]
    internal static class StarDetails
    {
        static readonly MethodInfo entry=PrivateUi.Method(typeof(UIStarDetail),"GetEntry"),size=PrivateUi.Method(typeof(UIStarDetail),"SetResCount");
        static readonly MethodInfo info=PrivateUi.Method(typeof(UIResAmountEntry),"SetInfo"),observed=PrivateUi.Method(typeof(UIResAmountEntry),"SetObserved");
        static readonly PropertyInfo value=typeof(UIResAmountEntry).GetProperty("valueString",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
        static readonly FieldInfo valueField=PrivateUi.Field(typeof(UIResAmountEntry),"valueString");
        static bool failed;
        sealed class Added { internal readonly List<object> Rows=new List<object>(); }
        static readonly ConditionalWeakTable<UIStarDetail,Added> added=new ConditionalWeakTable<UIStarDetail,Added>();
        static readonly FieldInfo entriesField=PrivateUi.Field(typeof(UIStarDetail),"entries"),poolField=PrivateUi.Field(typeof(UIStarDetail),"pool");
        static readonly MethodInfo empty=PrivateUi.Method(typeof(UIResAmountEntry),"SetEmpty");
        [HarmonyPriority(Priority.First)]
        static void Prefix(UIStarDetail __instance){
            if(!added.TryGetValue(__instance,out var state))return;
            try{
                var entries=entriesField.GetValue(__instance) as IList;var pool=poolField.GetValue(__instance) as IList;
                if(entries==null||pool==null)return;
                foreach(var row in state.Rows)if(entries.Contains(row)){
                    // A row may occur twice if another patch has re-entered the detail builder.
                    while(entries.Contains(row))entries.Remove(row);
                    empty?.Invoke(row,null);if(!pool.Contains(row))pool.Add(row);
                }
                state.Rows.Clear();
            }catch(Exception e){MultiLog.Warn("MultiStar star details cleanup: "+e);}
        }
        [HarmonyPriority(Priority.Last)]
        static void Postfix(UIStarDetail __instance,StarData ____star){
            if(failed||____star==null)return;
            var group=Systems.Read(____star.galaxy)?.Find(____star.index);if(group==null)return;
            try{
                if(entry==null||size==null||info==null||observed==null||(value==null&&valueField==null))return;
                var entries=entriesField?.GetValue(__instance) as IList;if(entries==null)return;
                var state=added.GetValue(__instance,_=>new Added());
                // Both the native and GS detail builders can invoke OnStarDataSet.
                if(state.Rows.Count>0&&state.Rows.Exists(row=>entries.Contains(row)))return;
                state.Rows.Clear();
                int slot=group.Slot(____star.index);if(slot<0)return;
                void Add(string label,string result,string description){
                    var row=entry.Invoke(__instance,null);if(row==null)return;
                    info.Invoke(row,new object[]{entries.Count,label,null,description,false,false,""});
                    if(value!=null)value.SetValue(row,result,null);else valueField.SetValue(row,result);
                    PrivateUi.Field(typeof(UIResAmountEntry),"refId")?.SetValue(row,0);
                    observed.Invoke(row,new object[]{true});if(!entries.Contains(row))entries.Add(row);state.Rows.Add(row);
                }
                Add("Companions",(group.Ids.Length-1).ToString(),"Members of the same multiple-star system.");
                if(group.Motion.Exotic>0&&!group.Motion.Circular)Add("Exotic orbit",group.Motion.ExoticName,"Experimental periodic path, not a gravity simulation.");
                if(group.Motion.Common){
                    Add("Shared period",group.Motion.Nodes[group.Motion.Root].Period.ToString("0")+" s","Full orbital cycle.");
                    Add("Current radius",Math.Sqrt(group.Motion.PositionAt(slot,group.Time).R2).ToString("0.00")+" AU","Current distance from the shared barycenter.");
                    size.Invoke(__instance,new object[]{entries.Count});return;
                }
                int child=slot,parent=group.Motion.ParentOf(child),level=0;bool first=true;
                while(parent>=0){
                    var branch=group.Motion.Nodes[parent];string name=group.Motion.Topology(parent);
                    if(group.Motion.Circular&&group.Motion.Nodes[child].TrackPeriod<=0)
                        Add(first?"Local period":"Outer period "+level,"Center (no orbit)","This body or subgroup occupies the architecture center.");
                    else Add(first?"Local period":"Outer period "+level,(group.Motion.Circular?group.Motion.Nodes[child].TrackPeriod:branch.Period).ToString("0")+" s","One full revolution about the orbital center "+name+". ω = 2π/T.");
                    Add(first?"Local radius":"Outer radius "+level,group.Motion.RadiusOfChild(parent,child).ToString("0.00")+" AU","Distance from this member or subgroup to the orbital center "+name+".");
                    child=parent;parent=group.Motion.ParentOf(child);first=false;level++;
                }
                size.Invoke(__instance,new object[]{entries.Count});
            }catch(Exception e){failed=true;MultiLog.Warn("MultiStar star details disabled: "+e);}
        }
    }
}
