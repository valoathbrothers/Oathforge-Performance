using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    // Test only on a closed local server. Split a burst of distant creations,
    // then let the game rescan the live scene on the following frame. Never
    // queue a ZDO or change the world's simulation radius, order or distance.
    internal static class Wave
    {
        const int Batch=56, Minimum=64;
        const float Range=96f;
        internal static bool Installed,Hook,Enabled,VerifiedSort;
        internal static int Sorts;
        static readonly Comparison<ZDO> Comparison=Compare;
        internal static int Priority(int a,int b,float left,float right)
            =>a!=b ? (b>a ? 1 : -1) : left>right ? 1 : left<right ? -1 : 0;
        static int Compare(ZDO a,ZDO b)
            => Priority((int)a.Type,(int)b.Type,a.m_tempSortValue,b.m_tempSortValue);
        // Use the same sort implementation and preserve equal comparisons.
        // Reading the type once avoids boxing an enum for different priorities.
        internal static void Sort(List<ZDO> items,Comparison<ZDO> original)
        {
            if(!Installed || !Enabled || !VerifiedSort || items.Count<2){items.Sort(original);return;}
            ++Sorts;items.Sort(Comparison);
        }
        internal static long Splits,Followups,Deferred,Nearby,Errors;
        [ThreadStatic] static ZNetScene owner;
        [ThreadStatic] static int frame,previous,settleFrame;
        [ThreadStatic] static int reduced;

        [ThreadStatic] static long epoch;
        [ThreadStatic] static int budget;
        internal static int Early;
        internal static bool Timed=true,Edge=true;
        internal static int Boundaries,Settling;
        internal static int Allowance(bool edge,bool first,bool settle)
            => first ? (edge ? 1 : 3) : settle ? (edge ? 2 : 5) : 13;
        static readonly long clock=System.Diagnostics.Stopwatch.Frequency;
        internal static bool Due(int made,int limit,long ticks,long frequency,int ms)
            =>made>=3 && made<limit && ticks>=0 && frequency>0 && ms>0 &&
              ticks*1000L>=ms*frequency;
        internal static int Adjust(int limit,int made)
        {
            // Count complete game-created objects. No partial work is visible.
            if(!Timed || ReferenceEquals(owner,null) || made<3 || made>=limit || !Enabled)return limit;
            long elapsed=System.Diagnostics.Stopwatch.GetTimestamp()-epoch;
            if(Due(made,limit,elapsed,clock,budget)){
                ++Early;
                return reduced=made;
            }
            return limit;
        }
        internal static int Limit(int current,int gameLimit,int pending,bool local,bool distant)
        {
            if(!local || !distant || current!=100 || gameLimit!=100 || pending<Minimum || pending>5000)return current;
            return Batch;
        }
        internal static bool Far(float square)=>square>=Range*Range && square<float.PositiveInfinity;
        static bool CanRun(){
            var p=Player.m_localPlayer;
            return p && !p.IsTeleporting() && !p.IsDead() && !p.IsAttached() && ZNet.instance &&
                ZNet.instance.IsServer() && !ZNet.IsOpenServer();
        }
        internal static int Choose(int limit,ZNetScene scene,List<ZDO> pending,int raw)
        {
            owner=null;
            if(!Enabled || !Installed || pending==null || Limit(limit,raw,pending.Count,true,true)==limit)return limit;
            try{
                if(!CanRun())return limit;
                for(int i=0;i<pending.Count;i++){
                    var z=pending[i];
                    if(z==null || !Far(z.m_tempSortValue)){++Nearby;return limit;}
                }
                frame=Time.frameCount;
                bool newSector=frame!=previous+1;
                previous=frame;
                bool first=newSector && pending.Count>=700;
                if(first)settleFrame=frame+1;
                if(Timed){
                    epoch=System.Diagnostics.Stopwatch.GetTimestamp();
                    // Avoid stacking the first burst onto retirement and the next
                    // one onto terrain work. Keep the same later budget.
                    bool settling=frame==settleFrame;
                    budget=Allowance(Edge,first,settling);
                    if(Edge && first)++Boundaries;
                    else if(Edge && settling)++Settling;
                    reduced=Math.Min(pending.Count,96);
                }else reduced=first ? 24 : Batch;
                owner=scene;
                ++Splits;
                return reduced;
            }
            catch(Exception){++Errors;Enabled=false;owner=null;return limit;}
        }
        [ThreadStatic] static long farStart;
        [ThreadStatic] static int priorFar,farBudget;
        internal static int FarSlices,FarFaults;
        internal static bool FarHook;
        // Distant-only scenes can reach this loop without entering the sorted
        // near pass. Confirm each pending object is distant before a short
        // follow-up. Keep the original limit on any failed precondition.
        static int DistantLimit(int maximum,int made,List<ZDO> current,ref float timer)
        {
            if(!Enabled || !Timed || !Installed || maximum!=100 || farStart==0 || made%4!=0 ||
               made>=maximum || timer!=0f || current==null || current.Count>30000)return maximum;
            try{
                if(farBudget==0){
                    int tick=Time.frameCount;
                    farBudget=priorFar==tick-1 ? 10 : Edge ? 1 : 3;
                    priorFar=tick;
                }
                if(!Due(made,maximum,System.Diagnostics.Stopwatch.GetTimestamp()-farStart,clock,farBudget))return maximum;
                farStart=0;
                if(!CanRun())return maximum;
                var origin=ZNet.instance.GetReferencePosition();
                int pending=0;
                for(int i=0;i<current.Count;i++){
                    var item=current[i];
                    if(item==null)return maximum;
                    if(item.Created)continue;
                    if(!item.Distant || !Far(Utils.DistanceSqr(origin,item.GetPosition())))return maximum;
                    ++pending;
                }
                if(pending!=0){
                    timer=1f/30f;
                    ++FarSlices;
                    return made-1;
                }
            }
            catch(Exception){++FarFaults;Timed=false;}
            return maximum;
        }
        internal static IEnumerable<CodeInstruction> Distant(IEnumerable<CodeInstruction> instructions)
        {
            var b=new List<CodeInstruction>(instructions);
            FarHook=false;
            if(b.Count!=65 || !b[13].Calls(AccessTools.PropertyGetter(typeof(ZDO),"Created")) ||
                !b[17].Calls(AccessTools.DeclaredMethod(typeof(ZNetScene),"CreateObject")) ||
                b[27].opcode!=OpCodes.Ldarg_3 || b[28].opcode!=OpCodes.Ldind_I4 ||
                b[29].opcode!=OpCodes.Ldarg_2 || (b[30].opcode!=OpCodes.Ble_S && b[30].opcode!=OpCodes.Ble) ||
                b[30].labels.Count!=0 || b[30].blocks.Count!=0)return b;
            b.InsertRange(30,new[]{new CodeInstruction(OpCodes.Ldarg_3),new CodeInstruction(OpCodes.Ldind_I4),
                new CodeInstruction(OpCodes.Ldarg_1),new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldflda,AccessTools.DeclaredField(typeof(ZNetScene),"m_createDestroyTimer")),
                new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(Wave),nameof(DistantLimit)))});
            FarHook=true;
            return b;
        }
        internal static void Resume(ZNetScene __instance, ref int maxCreatedPerFrame, ref int created,ref float ___m_createDestroyTimer)
        {
            farBudget=0;
            farStart=Timed && Enabled && maxCreatedPerFrame==100 ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            if(!ReferenceEquals(owner,__instance))return;
            owner=null;
            if(!Enabled || frame!=Time.frameCount || maxCreatedPerFrame!=100 || created<reduced)return;
            // The existing near loop consumed this slice. The original distant
            // loop uses the same cap. Re-arm only if the timer was reset.
            if(___m_createDestroyTimer!=0f){++Deferred;return;}
            maxCreatedPerFrame=reduced;
            ___m_createDestroyTimer=1f/30f;
            ++Followups;
        }
        internal static void Clear(){Enabled=Installed=false;owner=null;}
    }
}
