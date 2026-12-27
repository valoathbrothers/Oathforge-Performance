using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    // Temporary collection only. Never keep equipment, renderers, LODs or a
    // player between calls. Preserve the original traversal, filtering and
    // SetLODs call even if the renderer list is identical.
    internal static class EquipmentLists
    {
        sealed class Work:List<Renderer>
        {
            internal bool Sample;
            internal int Revision;
            internal LODGroup LastGroup;
            internal LOD[] LastLevels;
        }
        internal static bool Clients;
        internal static long NestedReads,ClientReads;
        internal static bool AllowScene(bool onlineEnabled,bool server,bool open) =>
            onlineEnabled || (server && !open);
        // The game's inner filter may visit several children of one LODGroup.
        // Reuse only within a single read-only traversal, never across refreshes.
        static LOD[] Nested(LODGroup group,List<Renderer> list)
        {
            if(!(list is Work w) || !CanReuse(Enabled,Installed,NeedsReview,w.Revision,revision))
                return group.GetLODs();
            if(ReferenceEquals(w.LastGroup,group) && w.LastLevels!=null && !w.Sample){
                ++NestedReads;
                return w.LastLevels;
            }
            w.LastGroup=group;
            return w.LastLevels=group.GetLODs();
        }

        [ThreadStatic] static Work spare;
        internal static bool Enabled,Installed;
        internal static volatile bool NeedsReview=true;
        static int revision;
        internal static MethodInfo Target;
        internal static int Main;
        internal static MethodInfo[] Required;
        internal static long Calls,Finished,Reused,Verified,Same,Fresh,Bypass,Failures,Seen,Checked;
        internal static bool Measure=false;
        internal static long Ticks;
        [ThreadStatic] static long entered;

        internal static bool Equal<T>(List<T> members,T[] other) where T:class
        {
            if(other==null || members.Count!=other.Length)return false;
            for(int i=0;i<members.Count;++i)if(!ReferenceEquals(members[i],other[i]))return false;
            return true;
        }

        internal static bool OwnTarget(Patches info) =>
            info!=null && info.Transpilers.Count==1 && info.Transpilers[0].owner==Plugin.Id &&
            Equals(info.Transpilers[0].PatchMethod,typeof(EquipmentLists).GetMethod(nameof(Rewrite),BindingFlags.NonPublic|BindingFlags.Static)) &&
            info.Prefixes.Count+info.Postfixes.Count+info.Finalizers.Count+info.ILManipulators.Count==0;
        internal static bool Clean()
        {
            if(!OwnTarget(Harmony.GetPatchInfo(Target)))return false;
            foreach(var m in Required)if(Harmony.GetPatchInfo(m)?.Owners.Count>0)return false;
            return true;
        }
        static void Disable()
        {
            ++Failures;
            Enabled=false;
            spare=null;
        }
        static List<Renderer> Take(GameObject source)
        {
            if(Measure)entered=System.Diagnostics.Stopwatch.GetTimestamp();
            ++Calls;
            if(Enabled && Installed && Failures==0 &&
               System.Threading.Thread.CurrentThread.ManagedThreadId==Main &&
               source && Player.m_localPlayer && ZNet.instance){
                bool server=ZNet.instance.IsServer(),open=server && ZNet.IsOpenServer();
                if(!AllowScene(Clients,server,open)){
                    ++Bypass;
                    return new List<Renderer>(source.GetComponentsInChildren<Renderer>());
                }
                try{
                    bool verify=NeedsReview || (Calls & 4095)==0;
                    if(verify)NeedsReview=false;
                    if(verify && !Clean()){
                        Disable();
                    }else{
                        var work=spare;
                        spare=null;
                        if(work==null)work=new Work();
                        else ++Reused;
                        if(!server || open)++ClientReads;
                        work.Revision=revision;
                        work.Sample=Verified<32 || (Calls & 127)==0;
                        source.GetComponentsInChildren(false,work);
                        if(!work.Sample)return work;
                        var direct=source.GetComponentsInChildren<Renderer>();
                        if(Equal(work,direct)){++Verified;return work;}
                        Disable();
                        ++Bypass;
                        return new List<Renderer>(direct);
                    }
                }catch(Exception){Disable();}
            }
            ++Bypass;
            return new List<Renderer>(source.GetComponentsInChildren<Renderer>());
        }
        internal static bool CanReuse(bool enabled,bool installed,bool pending,int start,int current)=>
            enabled && installed && !pending && start==current;
        static Renderer[] Publish(List<Renderer> result,LOD[] levels)
        {
            Renderer[] current;
            if(result is Work buffer){
                Seen+=result.Count;
                // The original code has already loaded the address of levels[0].
                // Only reuse that exact array when every reference is the same.
                // If processing was disabled or re-patched while the
                // game filtered the list, preserve its usual fresh copy.
                var prior=levels[0].renderers;
                bool same=CanReuse(Enabled,Installed,NeedsReview,buffer.Revision,revision) &&
                    Equal(result,prior);
                current=same ? prior : result.ToArray();
                if(buffer.Sample){
                    var check=result.ToArray();
                    if(!Equal(result,current) || !Equal(result,check)){
                        Disable();
                        current=check;
                        same=false;
                    }
                    ++Checked;
                }
                if(same)++Same;else ++Fresh;
                buffer.Clear();
                buffer.LastGroup=null;
                buffer.LastLevels=null;
                if(spare==null && buffer.Capacity<=512 &&
                    CanReuse(Enabled,Installed,NeedsReview,buffer.Revision,revision))spare=buffer;
            }else current=result.ToArray();
            ++Finished;
            if(Measure)Ticks+=System.Diagnostics.Stopwatch.GetTimestamp()-entered;
            return current;
        }
        internal static void Clear()
        {
            Enabled=Installed=Measure=Clients=false;NeedsReview=true;++revision;
            spare=null;
            Required=null;
            Target=null;
        }
        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> code)
        {
            Installed=false;NeedsReview=true;++revision;
            var b=new List<CodeInstruction>(code);
            var renderers=typeof(List<Renderer>);
            if(b.Count!=80 ||
                b[7].opcode!=OpCodes.Ldfld || !(b[7].operand is FieldInfo vf) || vf.Name!="m_visual" ||
                vf.DeclaringType!=typeof(VisEquipment) || vf.FieldType!=typeof(GameObject) ||
                b[8].opcode!=OpCodes.Callvirt || !(b[8].operand is MethodInfo fetch) ||
                fetch.DeclaringType!=typeof(GameObject) || fetch.Name!="GetComponentsInChildren" ||
                fetch.GetParameters().Length!=0 || fetch.ReturnType!=typeof(Renderer[]) ||
                b[9].opcode!=OpCodes.Newobj ||
                !Equals(b[9].operand,renderers.GetConstructor(new[]{typeof(IEnumerable<Renderer>)})) ||
                b[10].opcode!=OpCodes.Stloc_0 || !(b[22].operand is MethodInfo parent) ||
                parent.Name!="GetComponentInParent" || parent.ReturnType!=typeof(LODGroup) ||
                !b[32].Calls(typeof(LODGroup).GetMethod("GetLODs")) ||
                !(b[42].operand is MethodInfo find) || find.DeclaringType!=typeof(Array) || find.Name!="IndexOf" ||
                !b[47].Calls(renderers.GetMethod("RemoveAt")) ||
                !b[67].Calls(typeof(LODGroup).GetMethod("GetLODs")) ||
                b[68].opcode!=OpCodes.Stloc_1 || b[69].opcode!=OpCodes.Ldloc_1 || b[70].opcode!=OpCodes.Ldc_I4_0 ||
                b[71].opcode!=OpCodes.Ldelema || !Equals(b[71].operand,typeof(LOD)) ||
                b[72].opcode!=OpCodes.Ldloc_0 || !b[73].Calls(renderers.GetMethod("ToArray")) ||
                b[74].opcode!=OpCodes.Stfld || !Equals(b[74].operand,typeof(LOD).GetField("renderers")) ||
                !b[78].Calls(typeof(LODGroup).GetMethod("SetLODs")) || b[79].opcode!=OpCodes.Ret)return b;
            foreach(var i in new[]{8,9,32,72,73,74})if(b[i].labels.Count!=0 || b[i].blocks.Count!=0)return b;
            const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Static;
            b[8]=new CodeInstruction(OpCodes.Call,typeof(EquipmentLists).GetMethod(nameof(Take),flags));
            b[9]=new CodeInstruction(OpCodes.Nop);
            b[73]=new CodeInstruction(OpCodes.Call,typeof(EquipmentLists).GetMethod(nameof(Publish),flags));
            b.Insert(73,new CodeInstruction(OpCodes.Ldloc_1));
            b[32]=new CodeInstruction(OpCodes.Call,typeof(EquipmentLists).GetMethod(nameof(Nested),flags));
            b.Insert(32,new CodeInstruction(OpCodes.Ldloc_0));
            Installed=true;
            return b;
        }
    }
}
