using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;

namespace OathforgePerformance
{
    // Only the two verified versions of the Boats and Carts binding helpers reach
    // Install. Each target gets a one-use patch handoff. Never skip code emitted
    // by somebody else's later rebuild, even under our own owner name.
    internal static class LegacyGuard
    {
        private sealed class Slot
        {
            internal MethodInfo target,compare,main,modifiers;
            internal volatile bool written,retired,open;
            internal bool Clear()
            {
                try
                {
                    if(!retired && Harmony.GetPatchInfo(compare)==null &&
                       Harmony.GetPatchInfo(main)==null && Harmony.GetPatchInfo(modifiers)==null)return true;
                }
                catch(Exception){}
                retired=true;
                return false;
            }
        }
        private static readonly Slot[] slots=new Slot[2];
        [ThreadStatic] private static Slot pending;
        private static MethodInfo Method(string name)
        {
            return typeof(LegacyGuard).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static);
        }
        private static bool Sole(Patches info,MethodInfo patch)
        {
            if(info==null || info.Prefixes.Count!=0 || info.Postfixes.Count!=0 ||
               info.Finalizers.Count!=0 || info.ILManipulators.Count!=0 || info.Transpilers.Count!=1)return false;
            var p=info.Transpilers[0];
            return p.owner==Plugin.Id && p.PatchMethod==patch && p.priority==400 &&
                   !p.wrapTryCatch && p.before?.Length==0 && p.after?.Length==0;
        }
        internal static bool Install(MethodInfo target,MethodInfo comparator,MethodInfo mainKey,MethodInfo modifiers,Harmony owner)
        {
            if(owner==null || owner.Id!=Plugin.Id || target==null || comparator==null ||
               mainKey==null || modifiers==null || !target.IsStatic || target.IsGenericMethod ||
               target.ReturnType!=typeof(KeyboardShortcut) || target.GetParameters().Length!=1 ||
               target.GetParameters()[0].ParameterType!=typeof(KeyboardShortcut) ||
               pending!=null || Harmony.GetPatchInfo(target)!=null)return false;
            var item=new Slot{target=target,compare=comparator,main=mainKey,modifiers=modifiers};
            if(!item.Clear())return false;
            lock(slots)
            {
                if(slots[1]!=null || slots[0]?.target==target)return false;
                slots[slots[0]==null?0:1]=item;
            }
            var patch=Method(nameof(Rewrite));
            pending=item;
            try
            {
                owner.Patch(target,transpiler:new HarmonyMethod(patch));
                if(!item.written || !item.Clear() || !Sole(Harmony.GetPatchInfo(target),patch))return false;
                item.open=true;
                return !item.retired;
            }
            finally
            {
                pending=null;
                if(!item.open)item.retired=true;
            }
        }
        private static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator, MethodBase __originalMethod)
        {
            Slot item;
            bool first;
            lock(slots)
            {
                first=slots[0]?.target==__originalMethod;
                item=first?slots[0]:slots[1];
                if(item==null || item.target!=__originalMethod)return instructions;
                if(pending!=item || item.written || item.retired)
                {
                    item.retired=true;
                    return instructions;
                }
                item.written=true;
            }
            // Preserve the complete incoming method as the fall-through. On a
            // rebuild subsequent patches receive an unmodified instruction stream.
            var body=new List<CodeInstruction>(instructions);
            var hooks=Harmony.GetPatchInfo(item.target);
            if(body.Count==0 || body[0].blocks.Count!=0 || !item.Clear() ||
               !Sole(hooks,Method(nameof(Rewrite))))
            {
                item.retired=true;
                return body;
            }
            var value=generator.DeclareLocal(typeof(KeyboardShortcut));
            var original=generator.DefineLabel();
            body[0].labels.Add(original);
            body.InsertRange(0,new[]{
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldloca,value),
                new CodeInstruction(OpCodes.Call,Method(first?nameof(Fast0):nameof(Fast1))),
                new CodeInstruction(OpCodes.Brtrue,original),
                new CodeInstruction(OpCodes.Ldloc,value),
                new CodeInstruction(OpCodes.Ret)
            });
            return body;
        }
        private static bool Fast0(KeyboardShortcut value,ref KeyboardShortcut result)=>Fast(slots[0],value,ref result);
        private static bool Fast1(KeyboardShortcut value,ref KeyboardShortcut result)=>Fast(slots[1],value,ref result);
        private static bool Fast(Slot slot,KeyboardShortcut value,ref KeyboardShortcut result)
        {
            return slot==null || !slot.open || !slot.Clear() || Plugin.Legacy(value,ref result);
        }
        internal static void Stop()
        {
            lock(slots)foreach(var item in slots)if(item!=null)item.retired=true;
        }
    }
}
