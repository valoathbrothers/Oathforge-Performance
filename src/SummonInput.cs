using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    // A supported extra check for the optional MagicPlugin. On a frame
    // without its primary key edge none of the characters can qualify.
    // Pressing any configured primary key keeps the full original query,
    // including the modifier, ownership and player input checks.
    internal static class SummonInput
    {
        internal static bool Enabled,Installed;
        // If Harmony regenerates this method, verify the new owners on
        // the very next eligible call, even in the middle of a session.
        internal static volatile bool NeedsReview=true;
        internal static bool Measure=false;
        internal static long Ticks;
        static long entered;
        internal static long Calls,Skipped,Sampled,Pressed,Bypass,Resumed,Conflicts;
        internal static int Main;
        internal static MethodInfo Target;
        internal static FieldInfo Binding;
        internal static Type Backend;
        internal static MethodInfo[] Required;
        static MethodInfo[] filters;
        internal static bool Idle(KeyCode key,Func<KeyCode,bool> down)
            =>key==KeyCode.None || ((int)key>0 && (int)key<330 && !down(key));
        static readonly Func<KeyCode,bool> Edge=key=>UnityInput.Current.GetKeyDown(key);

        internal static MethodInfo Ownership;
        // This exact backpack prefix only substitutes an owner result for
        // proxy containers with no ZDO. The original character filter requires
        // a valid ZDO before it asks for ownership. Keep that filter intact
        // whenever a shortcut press is possible. Do not patch ownership.
        internal static bool OwnerHook()
        {
            if(Ownership==null)return false;
            var h=Harmony.GetPatchInfo(Ownership);
            if(h==null || h.Owners.Count==0)return true;
            if(h.Owners.Count!=1 || h.Prefixes.Count!=1 || h.Transpilers.Count!=0 || h.ILManipulators.Count!=0 ||
               h.Postfixes.Count!=0 || h.Finalizers.Count!=0)return false;
            var method=h.Prefixes[0].PatchMethod;
            if(method==null || method.Module.ModuleVersionId!=new Guid("b564285b-f97a-48ae-9e19-7f1ecc86165d") ||
               method.DeclaringType?.FullName!="AdventureBackpacks.Patches.ContainerPatches+ZNetViewIsOwnerPatch" ||
               method.Name!="Prefix" || method.ReturnType!=typeof(bool) || !method.IsStatic)return false;
            if(!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("vapok.mods.adventurebackpacks",out var plugin) ||
               plugin.Metadata.Version.ToString()!="2.4.12" || plugin.Instance==null ||
               plugin.Instance.GetType().Assembly!=method.Module.Assembly)return false;
            var args=method.GetParameters();
            return args.Length==2 && args[0].ParameterType==typeof(ZNetView) &&
                args[1].ParameterType==typeof(bool).MakeByRefType() && !(Harmony.GetPatchInfo(method)?.Owners.Count>0);
        }
        static bool Clean()
        {
            var info=Harmony.GetPatchInfo(Target);
            if(info==null || info.Owners.Count!=1 || info.Owners[0]!=Plugin.Id ||
               info.Transpilers.Count!=1 || info.Transpilers[0].owner!=Plugin.Id ||
               !Equals(info.Transpilers[0].PatchMethod,typeof(SummonInput).GetMethod(nameof(Rewrite),BindingFlags.NonPublic|BindingFlags.Static)) ||
               info.ILManipulators.Count!=0 || info.Prefixes.Count+info.Postfixes.Count+info.Finalizers.Count!=0)return false;
            foreach(var method in Required)
                if(Harmony.GetPatchInfo(method)?.Owners.Count>0)return false;
            if(filters==null || !OwnerHook())return false;
            foreach(var fn in filters)
                if(Harmony.GetPatchInfo(fn)?.Owners.Count>0)return false;
            return true;
        }
        static bool Disable()
        {
            Enabled=false;
            ++Conflicts;
            return false;
        }
        static bool Quiet(ConfigEntry<KeyboardShortcut> live)
        {
            if(Measure)entered=System.Diagnostics.Stopwatch.GetTimestamp();
            ++Calls;
            if(!Enabled || !Installed || Conflicts!=0)return false;
            if(System.Threading.Thread.CurrentThread.ManagedThreadId!=Main){++Bypass;return false;}
            try{
                if(live==null || !Player.m_localPlayer || !ZNet.instance || !ZNet.instance.IsServer() ||
                   ZNet.IsOpenServer() ||
                   UnityInput.Current.GetType()!=Backend){++Bypass;return false;}
                if(NeedsReview || (Calls & 4095)==0){
                    NeedsReview=false;
                    if(!Clean())return Disable();
                }
                var key=live.Value;
                if(!Idle(key.MainKey,Edge)){++Pressed;return false;}
                if(Sampled<32 || (Calls & 255)==0){
                    // Check the actual binding and leave the whole original path
                    // in place on each sampled frame, independent of the result.
                    if(key.IsDown())return Disable();
                    ++Sampled;
                    return false;
                }
                ++Skipped;
                return true;
            }catch(Exception){return Disable();}
        }
        static void Resume()
        {
            ++Resumed;
            if(Measure)Ticks+=System.Diagnostics.Stopwatch.GetTimestamp()-entered;
        }
        internal static void Clear(){
            Enabled=Installed=Measure=false;NeedsReview=true;
            Ownership=null;Target=null;Binding=null;Required=null;Backend=null;filters=null;
        }
        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> code,ILGenerator generator)
        {
            Installed=false;NeedsReview=true;
            const BindingFlags declared=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
            var b=new List<CodeInstruction>(code);
            // Harmony normalizes short branches. Check both encodings and
            // verify each destination. This build has one guarded scan followed by an independent
            // saddle section. Both branches join before its first instruction.
            if(b.Count!=215 || Target==null || Binding==null || generator==null ||
               (b[8].opcode!=OpCodes.Brtrue && b[8].opcode!=OpCodes.Brtrue_S) || !(b[8].operand is Label start) ||
               b[9].opcode!=OpCodes.Ret || b[10].labels.Count!=1 || !b[10].labels.Contains(start) ||
               b[10].blocks.Count!=0 || !b[10].Calls(typeof(Character).GetMethod("GetAllCharacters",declared,null,Type.EmptyTypes,null)) ||
               !(b[16].operand is MethodInfo first) || first.Name!="<Update>b__22_0" ||
               !(b[28].operand is MethodInfo second) || second.Name!="<Update>b__1" ||
               !(b[40].operand is MethodInfo getter) || getter.Name!="<Update>b__22_2" ||
               !(b[20].operand is MethodInfo filter) || filter.Name!="Where" || !b[34].Calls(filter) ||
               !(b[44].operand is MethodInfo select) || select.Name!="Select" ||
               b[47].blocks.Count==0 || b[60].blocks.Count==0 || b[64].opcode!=OpCodes.Endfinally ||
               !(b[55].operand is MethodInfo action) || action.Name!="UnSummon" ||
               (b[59].opcode!=OpCodes.Leave && b[59].opcode!=OpCodes.Leave_S) || !(b[59].operand is Label done) ||
               b[65].blocks.Count!=0 || b[65].labels.Count!=1 || !b[65].labels.Contains(done) ||
               b[65].opcode!=OpCodes.Ldloc_0 || !Equals(b[66].operand,b[6].operand) ||
               !(b[67].operand is MethodInfo riding) || riding.Name!="GetDoodadController")return b;
            foreach(var fn in new[]{first,second,getter})
                if(fn.Module!=Target.Module || Harmony.GetPatchInfo(fn)?.Owners.Count>0)return b;
            filters=new[]{first,second,getter};
            var at=new CodeInstruction(OpCodes.Ldsfld,Binding);
            at.labels.AddRange(b[10].labels);b[10].labels.Clear();
            var join=new CodeInstruction(OpCodes.Call,typeof(SummonInput).GetMethod(nameof(Resume),declared));
            join.labels.AddRange(b[65].labels);b[65].labels.Clear();
            b.Insert(65,join);
            b.InsertRange(10,new[]{at,new CodeInstruction(OpCodes.Call,typeof(SummonInput).GetMethod(nameof(Quiet),declared)),
                new CodeInstruction(OpCodes.Brtrue,done)});
            Installed=true;
            return b;
        }
    }
}
