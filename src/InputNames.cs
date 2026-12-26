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
            if(b.Count!=185 || !(b[0].operand is MethodInfo binding) ||
               (binding.Module.ModuleVersionId!=new Guid("519694a4-1fb9-4e17-80d8-aef00e54f6e0") &&
                binding.Module.ModuleVersionId!=new Guid("ff377c1d-be94-47a5-97c0-e210e8c3afe9")) ||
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
                if(!(b[i].operand is MethodInfo m) || Harmony.GetPatchInfo(m)?.Owners.Count>0)return false;
                if(i==19 || i==23){
                    if(m.DeclaringType.FullName!="UnityEngine.Input" ||
                       m.DeclaringType.Module.ModuleVersionId!=new Guid("aca03bea-0845-4082-bb80-2adf53969bfe") ||
                       m.Name!=(i==19?"GetKey":"GetKeyUp") || m.GetParameters()[0].ParameterType!=typeof(KeyCode))
                        return false;
                }else if(i==18 || i==22){
                    if(m.Name!="get_MainKey" || m.DeclaringType!=typeof(BepInEx.Configuration.KeyboardShortcut))return false;
                }else if(m.Module!=binding.Module ||
                    m.Name!=(i==33?"RequiresInspectionForFrame":"get_IsConsuming"))return false;
            }
            var reads=b.GetRange(17,8);
            reads[0].labels.AddRange(b[46].labels);
            b[46].labels.Clear();
            b.InsertRange(46,reads);
            b.RemoveRange(17,8);
            return true;
        }
        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions)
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
