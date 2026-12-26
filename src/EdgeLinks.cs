using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Link=System.Collections.Generic.KeyValuePair<UnityEngine.Vector3,UnityEngine.AI.NavMeshLinkInstance>;
using Edge=System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<UnityEngine.Vector3,UnityEngine.AI.NavMeshLinkInstance>>;

namespace OathforgePerformance
{
    // The game has already sampled the real physics and compared the ordered points.
    // Keep only link handles for exactly reproduced points on the same live edge.
    // The game still owns the handles, removal queue, new links and final list.
    internal static class EdgeLinks
    {
        internal static bool Installed, Enabled, Partial;
        internal static long Groups, Pending, Saved, Checked;
        internal static long Rebuilds, Examined, Matching, Complete, Kept, Reordered, Unknown, Rejected, Failures;
        const int Maximum=1024;
        // The stock link area, direction and ±0.1 offsets are constants at the checked site.
        internal struct Shape
        {
            internal Vector3 from,to,perpendicular;
            internal float width,cost;
            internal int agent;
            internal bool Same(Shape x)=>from.Equals(x.from) && to.Equals(x.to) &&
                perpendicular.Equals(x.perpendicular) && width==x.width && cost==x.cost && agent==x.agent;
        }
        sealed class Record
        {
            internal Shape shape;
            internal readonly Edge links=new Edge();
            internal int[] source;
            internal int cursor,requested;
        }
        static ConditionalWeakTable<Edge,Record> records=new ConditionalWeakTable<Edge,Record>();
        static readonly Dictionary<Vector3,int> index=new Dictionary<Vector3,int>();
        static readonly int[] order=new int[Maximum];
        static readonly int[] following=new int[Maximum];
        static readonly Edge unused=new Edge();
        static bool busy;
        static bool Finite(float f)=>f>=-float.MaxValue && f<=float.MaxValue;
        static bool Good(Vector3 p)=>Finite(p.x)&&Finite(p.y)&&Finite(p.z);
        static bool Solo()=>Player.m_localPlayer && ZNet.instance && ZNet.instance.IsServer() && !ZNet.IsOpenServer();

        // Build a stable multiset comparison. A ray can return the same world
        // point more than once, so match each occurrence exactly once in its
        // original order. New points always use the game’s original AddLink.
        // Vector3.Equals compares components exactly, unlike operator ==.
        internal static int Plan(Edge old,List<Vector3> next,int[] slots,int[] following,Dictionary<Vector3,int> map)
        {
            if(old==null || next==null || old.Count==0 || next.Count==0 ||
               old.Count>Maximum || next.Count>Maximum || slots.Length<next.Count || following.Length<old.Count)return -1;
            map.Clear();
            for(int i=old.Count-1;i>=0;i--){
                var point=old[i].Key;
                if(!Good(point))return -1;
                following[i]=map.TryGetValue(point,out int first) ? first : -1;
                map[point]=i;
            }
            int hits=0;
            for(int i=0;i<next.Count;i++){
                var point=next[i];
                if(!Good(point))return -1;
                if(!map.TryGetValue(point,out int n) || n<0){slots[i]=-1;continue;}
                map[point]=following[n];
                slots[i]=n;
                ++hits;
            }
            return hits;
        }

        static Shape Describe(Vector3 start,Vector3 end,Vector3 side,float step,float cost,int agent)=>
            new Shape{from=start,to=end,perpendicular=side,width=step,cost=cost,agent=agent};

        // Exact points only. Preserve the sequence of the remaining clear requests.
        // The game executes ClearLinks once and its original AddLink site still runs
        // for every new point. Each plan belongs to this invocation's local variable.
        internal static int Remainder(Edge old,int[] slots,int count,int[] taken,Edge output)
        {
            if(old==null || slots==null || taken==null || output==null || ReferenceEquals(output,old) ||
               count<1 || count>slots.Length || taken.Length<old.Count)return -1;
            Array.Clear(taken,0,old.Count);
            for(int i=0;i<count;i++){
                int j=slots[i];
                if(j==-1)continue;
                if(j<0 || j>=old.Count || taken[j]!=0)return -1;
                taken[j]=1;
            }
            output.Clear();
            for(int i=0;i<old.Count;i++)if(taken[i]==0)output.Add(old[i]);
            return output.Count;
        }

        static bool Keep(Record plan,ref NavMeshLinkInstance link)
        {
            if(plan==null)return false;
            int source=plan.source[plan.cursor++];
            if(source<0)return false;
            link=plan.links[source].Value;
            ++Saved;
            return true;
        }

        // The original game only appends valid new links. Check all retained links,
        // in order, before replacing the old edge snapshot. Missing new entries are
        // permitted only for links the game declined to append.
        static bool Consistent(Record plan,Edge after)
        {
            if(plan.cursor!=plan.requested || after.Count>plan.cursor)return false;
            int scan=0;
            for(int i=0;i<plan.cursor;i++){
                int source=plan.source[i];
                if(source<0)continue;
                var before=plan.links[source];
                while(scan<after.Count && !after[scan].Value.Equals(before.Value))++scan;
                if(scan>=after.Count || !after[scan++].Key.Equals(before.Key))return false;
            }
            return true;
        }

        static bool TryOrder(Edge edge,List<Vector3> requested,Vector3 start,Vector3 end,Vector3 side,float step,float cost,int agent,out Record plan)
        {
            plan=null;
            if(!Installed || busy || edge==null || requested==null || Failures!=0)return false;
            ++Rebuilds;
            if(edge.Count==0 || requested.Count==0)return false;
            busy=true;
            try{
                if(!Solo() || !records.TryGetValue(edge,out var record) ||
                    !record.shape.Same(Describe(start,end,side,step,cost,agent)) ||
                    edge.Count!=record.links.Count){++Unknown;return false;}
                var saved=record.links;
                for(int i=0;i<edge.Count;i++){
                    if(!edge[i].Key.Equals(saved[i].Key) || !edge[i].Value.Equals(saved[i].Value)){
                        ++Rejected;
                        return false;
                    }
                }
                Examined+=edge.Count;
                int hits=Plan(edge,requested,order,following,index);
                if(hits<0){++Rejected;return false;}
                Matching+=hits;
                bool whole=hits==edge.Count && hits==requested.Count;
                if(whole)++Complete;
                if(!Enabled || (!whole && (!Partial || hits<4)))return false;
                for(int i=0;i<edge.Count;i++){
                    var link=edge[i].Value;
                    if(!NavMesh.IsLinkValid(link) || !NavMesh.IsLinkActive(link) || NavMesh.IsLinkOccupied(link) ||
                       !ReferenceEquals(NavMesh.GetLinkOwner(link),null)){
                        ++Rejected;
                        return false;
                    }
                }
                for(int i=0;i<requested.Count;i++){
                    if(order[i]>=0 && !saved[order[i]].Key.Equals(requested[i])){++Rejected;return false;}
                }
                if(!whole){
                    int remain=Remainder(saved,order,requested.Count,following,unused);
                    if(remain<0 || remain+hits!=edge.Count){++Rejected;return false;}
                    if(record.source==null || record.source.Length<requested.Count)record.source=new int[requested.Count];
                    Array.Copy(order,record.source,requested.Count);
                    record.cursor=0;
                    record.requested=requested.Count;
                    // All validations and allocations precede the commit. The existing
                    // list retains its backing array. The game queues only old points.
                    edge.Clear();
                    edge.AddRange(unused);
                    plan=record;
                    ++Groups;Pending+=hits;
                    return false;
                }
                // Single main-thread operation on the original edge list. No callbacks
                // between the final validation, the reorder and the fresh snapshot.
                for(int i=0;i<edge.Count;i++)edge[i]=saved[order[i]];
                ++Reordered;Kept+=edge.Count;
                return true;
            }catch(Exception){++Failures;Enabled=false;return false;}
            finally{unused.Clear();index.Clear();busy=false;}
        }

        static void Observe(Edge edge,Vector3 start,Vector3 end,Vector3 side,float step,float cost,int agent,Record plan)
        {
            if(plan!=null){
                if(!Consistent(plan,edge)){++Failures;Enabled=false;return;}
                ++Checked;
            }
            if(edge==null || !Installed || Failures!=0 || busy)return;
            try{
                if(edge.Count<1 || edge.Count>Maximum || step<=0 || !Finite(step) || !Finite(cost) ||
                   !Good(start) || !Good(end) || !Good(side) || !Solo()){records.Remove(edge);return;}
                if(!records.TryGetValue(edge,out var record)){record=new Record();records.Add(edge,record);}
                record.links.Clear();
                record.links.AddRange(edge);
                record.shape=Describe(start,end,side,step,cost,agent);
            }catch(Exception){++Failures;Enabled=false;}
        }

        internal static void Clear()
        {
            Partial=Enabled=Installed=false;
            records=new ConditionalWeakTable<Edge,Record>();
            index.Clear();
        }

        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions,ILGenerator generator)
        {
            Installed=false;
            var b=new List<CodeInstruction>(instructions);
            var type=typeof(Pathfinding);
            var points=AccessTools.DeclaredField(type,"tempStitchPoints");
            var cost=AccessTools.DeclaredField(type,"m_linkCost");
            if(b.Count!=118 || points?.FieldType!=typeof(List<Vector3>) || cost?.FieldType!=typeof(float) ||
               !Equals(b[48].operand,points) || b[49].opcode!=OpCodes.Ldarg_1 ||
               !b[50].Calls(AccessTools.DeclaredMethod(type,"CompareLinks")) ||
               (b[51].opcode!=OpCodes.Brfalse && b[51].opcode!=OpCodes.Brfalse_S) ||
               b[52].opcode!=OpCodes.Ret || b[53].opcode!=OpCodes.Ldarg_0 || b[54].opcode!=OpCodes.Ldarg_1 ||
               b[53].blocks.Count!=0 || b[53].labels.Count!=1 || !Equals(b[53].labels[0],b[51].operand) ||
               !b[55].Calls(AccessTools.DeclaredMethod(type,"ClearLinks",new[]{typeof(Edge)})) ||
               !Equals(b[57].operand,points) || b[68].opcode!=OpCodes.Ldloc_1 || !Equals(b[69].operand,.1f) ||
               b[75].opcode!=OpCodes.Ldloc_1 || !Equals(b[76].operand,.1f) ||
               b[81].opcode!=OpCodes.Ldarg_S || !Equals(b[85].operand,cost) || b[88].opcode!=OpCodes.Ldc_I4_1 ||
               b[91].opcode!=OpCodes.Ldarg_S || b[92].opcode!=OpCodes.Ldflda ||
               !(b[92].operand is FieldInfo field) || field.FieldType!=typeof(NavMeshBuildSettings) ||
               !b[93].Calls(AccessTools.PropertyGetter(typeof(NavMeshBuildSettings),"agentTypeID")) ||
               b[96].opcode!=OpCodes.Ldc_I4_2 ||
               !b[99].Calls(AccessTools.DeclaredMethod(typeof(NavMesh),"AddLink",new[]{typeof(NavMeshLinkData)})) ||
               b[98].opcode!=OpCodes.Ldloc_S || b[98].labels.Count!=0 || b[98].blocks.Count!=0 ||
               b[100].opcode!=OpCodes.Stloc_S || b[101].opcode!=OpCodes.Ldloca_S ||
               !Equals(b[100].operand,b[101].operand) || b[101].blocks.Count!=0 ||
               !b[102].Calls(AccessTools.PropertyGetter(typeof(NavMeshLinkInstance),"valid")) ||
               !b[108].Calls(typeof(Edge).GetMethod("Add")) ||
               b[116].opcode!=OpCodes.Endfinally || b[117].opcode!=OpCodes.Ret || b[117].blocks.Count!=0)return b;
            var plan=generator.DeclareLocal(typeof(Record));
            List<CodeInstruction> Call(bool check){
                var list=new List<CodeInstruction>{new CodeInstruction(OpCodes.Ldarg_1)};
                if(check){
                    list.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    list.Add(new CodeInstruction(OpCodes.Ldfld,points));
                }
                list.Add(new CodeInstruction(OpCodes.Ldarg_2));
                list.Add(new CodeInstruction(OpCodes.Ldarg_3));
                foreach(int at in new[]{68,81,84,85,91,92,93})
                    list.Add(new CodeInstruction(b[at].opcode,b[at].operand));
                list.Add(new CodeInstruction(check?OpCodes.Ldloca:OpCodes.Ldloc,plan));
                list.Add(new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(EdgeLinks),
                    check?nameof(TryOrder):nameof(Observe))));
                return list;
            }
            var finish=Call(false);
            var start=Call(true);
            var reuse=generator.DefineLabel();
            finish[0].labels.AddRange(b[117].labels);
            finish[0].labels.Add(reuse);
            b[117].labels.Clear();
            start[0].labels.AddRange(b[53].labels);
            b[53].labels.Clear();
            start.Add(new CodeInstruction(OpCodes.Brtrue,reuse));
            b.InsertRange(117,finish);
            var valid=generator.DefineLabel();
            b[101].labels.Add(valid);
            b.InsertRange(98,new[]{
                new CodeInstruction(OpCodes.Ldloc,plan),
                new CodeInstruction(b[101].opcode,b[101].operand),
                new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(EdgeLinks),nameof(Keep))),
                new CodeInstruction(OpCodes.Brtrue,valid)
            });
            b.InsertRange(53,start);
            Installed=true;
            return b;
        }
    }
}
