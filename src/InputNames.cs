using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    public static class InputNames
    {
        static readonly Guid Boat=new Guid("519694a4-1fb9-4e17-80d8-aef00e54f6e0");
        static readonly Guid Cart=new Guid("ff377c1d-be94-47a5-97c0-e210e8c3afe9");
        static readonly HashSet<MethodBase> changed=new HashSet<MethodBase>();
        // Two shortcuts can alternate on every query. Never cache a button state or a binding.
        [ThreadStatic] private static KeyCode first, second;
        [ThreadStatic] private static string a, b;
        internal static int Replaced,Deferred;
        internal static long Calls, Reused;
        public static string Get(ref KeyCode key)
        {
            ++Calls;
            if (first == key && a != null) { ++Reused; return a; }
            if (second == key && b != null) { ++Reused; return b; }
            var name = key.ToString();
            second=first; b=a; first=key; a=name;
            return name;
        }

        // Only move the two reads whose results the idle branch never uses.
        // A key press, active consumption or release-frame inspection still
        // reaches both calls before any eligibility or binding code runs.
        internal static bool DeferIdleReads(List<CodeInstruction> b)
        {
            if(b==null || b.Count!=185 || !(b[0].operand is MethodInfo binding) ||
               (binding.Module.ModuleVersionId!=Boat && binding.Module.ModuleVersionId!=Cart) ||
               typeof(BepInEx.Configuration.KeyboardShortcut).Module.ModuleVersionId!=new Guid("fca32019-e8e4-4f4f-9f48-9fcb90a6b753") ||
               Harmony.GetPatchInfo(binding)?.Owners.Count>0 ||
               b[17].opcode!=OpCodes.Ldloca_S || b[20].opcode!=OpCodes.Stloc_3 ||
               b[21].opcode!=OpCodes.Ldloca_S || b[24].opcode!=OpCodes.Stloc_S ||
               b[44].opcode!=OpCodes.Ldc_I4_0 || b[45].opcode!=OpCodes.Ret || b[46].labels.Count==0)
                return false;
            foreach(int i in new[]{39,41,43})
                if((b[i].opcode!=OpCodes.Brtrue && b[i].opcode!=OpCodes.Brtrue_S) ||
                    !(b[i].operand is Label target) || !b[46].labels.Contains(target))return false;
            for(int i=17;i<=46;i++)
                if(b[i].blocks.Count!=0 || (i<46 && b[i].labels.Count!=0))return false;
            foreach(int i in new[]{18,19,22,23,33,36}){
                if(!(b[i].operand is MethodInfo m) || m.IsGenericMethod || Harmony.GetPatchInfo(m)?.Owners.Count>0)return false;
                if(i==19 || i==23){
                    if(b[i].opcode!=OpCodes.Call || !m.IsStatic || m.ReturnType!=typeof(bool) ||
                       m.DeclaringType?.FullName!="UnityEngine.Input" ||
                       m.DeclaringType.Module.ModuleVersionId!=new Guid("aca03bea-0845-4082-bb80-2adf53969bfe") ||
                       m.Name!=(i==19?"GetKey":"GetKeyUp") || m.GetParameters().Length!=1 ||
                       m.GetParameters()[0].ParameterType!=typeof(KeyCode))
                        return false;
                }else if(i==18 || i==22){
                    if(b[i].opcode!=OpCodes.Call || m.IsStatic || m.ReturnType!=typeof(KeyCode) ||
                       m.GetParameters().Length!=0 || m.Name!="get_MainKey" ||
                       m.DeclaringType!=typeof(BepInEx.Configuration.KeyboardShortcut))return false;
                }else if(m.Module!=binding.Module || m.ReturnType!=typeof(bool) ||
                    m.Name!=(i==33?"RequiresInspectionForFrame":"get_IsConsuming"))return false;
            }
            var reads=b.GetRange(17,8);
            reads[0].labels.AddRange(b[46].labels);
            b[46].labels.Clear();
            b.InsertRange(46,reads);
            b.RemoveRange(17,8);
            return true;
        }
        // InstallNames verifies the plugin version and owner before patching.
        // A later Harmony rebuild has a different set of participants. Leave
        // the original input polling order intact until the next clean launch.
        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod)
        {
            Replaced=0;
            if(!(__originalMethod is MethodInfo target) || !target.IsStatic || target.IsGenericMethod ||
               target.Name!="TrySuppress" || target.ReturnType!=typeof(bool))return instructions;
            var args=target.GetParameters();
            if(args.Length!=2 || args[0].ParameterType!=typeof(string))return instructions;
            var id=target.Module.ModuleVersionId;
            var type=target.DeclaringType?.FullName;
            bool boat=type=="TeleportBoats.BoatShortcutInput" &&
                (id==Boat || id==new Guid("627a3286-5f57-42a8-b7c0-413fa9a54f0d"));
            bool cart=type=="TeleportCarts.CartShortcutInput" &&
                (id==Cart || id==new Guid("79322d0e-2ef8-47d4-97fd-867d70c3873d"));
            if(!boat && !cart)return instructions;
            lock(changed){if(!changed.Add(target))return instructions;}
            return RewriteBody(instructions);
        }

        internal static IEnumerable<CodeInstruction> RewriteBody(IEnumerable<CodeInstruction> instructions)
        {
            var body=new List<CodeInstruction>(instructions);
            var targets=new List<int>();
            var format=typeof(object).GetMethod("ToString",Type.EmptyTypes);
            for(int i=0;i+1<body.Count;i++)
            {
                if(body[i].opcode==OpCodes.Constrained && Equals(body[i].operand,typeof(KeyCode))
                    && body[i+1].opcode==OpCodes.Callvirt && Equals(body[i+1].operand,format)
                    && body[i+1].labels.Count==0 && body[i+1].blocks.Count==0)
                    targets.Add(i);
            }
            Replaced=0;
            if(targets.Count!=3) return body;
            var replacement=typeof(InputNames).GetMethod(nameof(Get),BindingFlags.Static|BindingFlags.Public);
            foreach(int i in targets)
            {
                // Keep labels, exception boundaries and the original managed pointer on the stack.
                body[i].opcode=OpCodes.Nop; body[i].operand=null;
                body[i+1].opcode=OpCodes.Call; body[i+1].operand=replacement;
            }
            Replaced=targets.Count;
            if(DeferIdleReads(body))++Deferred;
            return body;
        }
    }
}
