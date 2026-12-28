using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    // The recognized hook removes itself from one ordered list on teardown.
    // Keep the same list and order. No cache of objects or lifetime changes.
    internal static class OrderedRemoval
    {
        internal static bool Enabled,Installed,Buffer=true;
        internal static long Calls,Fast,Original,Entries,ArrayScans,ArrayFailures;
        internal static int Maximum;
        // Read the backing array only for this call. List<T> still performs
        // its own ordered removal, versioning and reference clearing.
        static class Storage<T> where T : class
        {
            internal static readonly FieldInfo Items=typeof(List<T>).GetField("_items",BindingFlags.Instance|BindingFlags.NonPublic);
        }
        internal static int First<T>(List<T> items,T target) where T:class
        {
            int count=items.Count;
            object[] data=null;
            if(Buffer && count>=16 && ArrayFailures==0){
                try{data=Storage<T>.Items?.GetValue(items) as object[];}
                catch(Exception){++ArrayFailures;}
            }
            if(data!=null && data.Length>=count){
                ++ArrayScans;
                // Compare in the original order, including duplicates and the short tail.
                // Do not call Unity equality or retain the list between removals.
                int i=0;
                for(;i<=count-4;i+=4){
                    if(ReferenceEquals(data[i],target))return i;
                    if(ReferenceEquals(data[i+1],target))return i+1;
                    if(ReferenceEquals(data[i+2],target))return i+2;
                    if(ReferenceEquals(data[i+3],target))return i+3;
                }
                for(;i<count;i++)if(ReferenceEquals(data[i],target))return i;
                return -1;
            }
            for(int i=0;i<count;i++)if(ReferenceEquals(items[i],target))return i;
            return -1;
        }
        static bool Release<T>(List<T> items,T self) where T:MonoBehaviour
        {
            ++Calls;
            int size=items.Count;
            if(size>Maximum)Maximum=size;
            if(Enabled && size>=16 && !ReferenceEquals(self,null)){
                int index=First(items,self);
                if(index>=0){
                    items.RemoveAt(index);
                    ++Fast;Entries+=index+1;
                    return true;
                }
            }
            ++Original;return items.Remove(self);
        }
        internal static IEnumerable<CodeInstruction> Rewrite(MethodBase __originalMethod,IEnumerable<CodeInstruction> instructions)
        {
            Installed=false;
            var body=new List<CodeInstruction>(instructions);
            var item=__originalMethod.DeclaringType;
            if(item==null || item.BaseType!=typeof(MonoBehaviour) || item.FullName!="Seasonality.RandomColors" ||
               __originalMethod.Name!="OnDestroy" || body.Count!=6 ||
               body[0].opcode!=OpCodes.Nop || body[1].opcode!=OpCodes.Ldsfld ||
               !(body[1].operand is FieldInfo list) || list.DeclaringType!=item || list.Name!="m_instances" ||
               list.FieldType!=typeof(List<>).MakeGenericType(item) || body[2].opcode!=OpCodes.Ldarg_0 ||
               !body[3].Calls(list.FieldType.GetMethod("Remove",new[]{item})) ||
               body[4].opcode!=OpCodes.Pop || body[5].opcode!=OpCodes.Ret)return body;
            body[3].opcode=OpCodes.Call;
            body[3].operand=AccessTools.DeclaredMethod(typeof(OrderedRemoval),nameof(Release)).MakeGenericMethod(item);
            Installed=true;
            return body;
        }
    }
}
