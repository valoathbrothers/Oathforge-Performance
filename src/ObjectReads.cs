using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    // Use the game's current per-type object store on every call.
    // Keep the native value lookup, including its full default and out semantics.
    // No data or identifiers are retained, and no write path is patched.
    internal static class ObjectReads
    {
        internal static bool Enabled,Applied;
        internal static int Installed;
        [ThreadStatic] internal static long Values,Outputs;
        internal static T Value<T>(Dictionary<ZDOID,BinarySearchDictionary<int,T>> source,ZDOID id,int key,T fallback)
        {
            ++Values;
            if(source.TryGetValue(id,out var row))return row.GetValueOrDefault(key,fallback);
            return fallback;
        }

        internal static bool Output<T>(Dictionary<ZDOID,BinarySearchDictionary<int,T>> source,ZDOID id,int key,out T result)
        {
            ++Outputs;
            if(source.TryGetValue(id,out var row))return row.TryGetValue(key,out result);
            result=default(T);
            return false;
        }

        internal static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions,ILGenerator generator)
        {
            Applied=false;
            var b=new List<CodeInstruction>(instructions);
            if(b.Count!=6 || b[0].opcode!=OpCodes.Ldsfld || !(b[0].operand is FieldInfo store) ||
               store.DeclaringType!=typeof(ZDOExtraData) ||
               b[1].opcode!=OpCodes.Ldarg_0 || b[2].opcode!=OpCodes.Ldarg_1 || b[3].opcode!=OpCodes.Ldarg_2 ||
               b[4].opcode!=OpCodes.Call || !(b[4].operand is MethodInfo original) ||
               original.DeclaringType!=typeof(ZDOHelper) || !original.IsGenericMethod || b[5].opcode!=OpCodes.Ret)
                return b;
            bool output=original.Name=="GetValue";
            if(!output && original.Name!="GetValueOrDefault")return b;
            var arguments=original.GetGenericArguments();
            if(arguments.Length!=1)return b;
            var method=AccessTools.DeclaredMethod(typeof(ObjectReads), output?nameof(Output):nameof(Value)).MakeGenericMethod(arguments);
            var a=original.GetParameters();
            var m=method.GetParameters();
            if(original.ReturnType!=method.ReturnType || a.Length!=4 || store.FieldType!=m[0].ParameterType)return b;
            for(int i=0;i<4;i++)if(a[i].ParameterType!=m[i].ParameterType || a[i].IsOut!=m[i].IsOut)return b;
            if(b[4].labels.Count!=0 || b[4].blocks.Count!=0)return b;
            var originalCall=generator.DefineLabel();
            b[4].labels.Add(originalCall);
            b.InsertRange(4,new[]{
                new CodeInstruction(OpCodes.Ldsfld,AccessTools.DeclaredField(typeof(ObjectReads),nameof(Enabled))),
                new CodeInstruction(OpCodes.Brfalse,originalCall),
                new CodeInstruction(OpCodes.Call,method),
                new CodeInstruction(OpCodes.Ret)
            });
            Applied=true;
            return b;
        }
    }
}
