using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    // Only list preparation. No persistent object membership, visibility, queue or network state.
    internal static class SceneWork
    {
        internal static bool Enabled, NearInstalled, DistantInstalled, RoomInstalled;
        internal static long NearScans, NearRead, DistantScans, DistantRead, RoomScans, RoomComponents;
        static MethodInfo Helper(string name)=>AccessTools.DeclaredMethod(typeof(SceneWork),name);

        internal static bool SelectNear(List<ZDO> source, List<ZDO> pending, Vector3 position)
        {
            if(!Enabled || source==null || pending==null || source==pending || pending.Count!=0)return false;
            int count=source.Count;
            for(int i=0;i<count;i++){
                var item=source[i];
                if(item.Created)continue;
                item.m_tempSortValue=Utils.DistanceSqr(position,item.GetPosition());
                pending.Add(item);
            }
            NearRead+=count;
            ++NearScans;
            return true;
        }

        internal static bool SelectDistant(List<ZDO> source,List<ZDO> retained)
        {
            if(!Enabled || source==null || retained==null || source==retained)return false;
            int count=source.Count;
            for(int i=0;i<count;i++){
                var item=source[i];
                if(item.Distant)retained.Add(item);
            }
            DistantRead+=count;
            ++DistantScans;
            return true;
        }

        // Branch around a complete enumeration including its finally. All branches
        // originate and land outside exception blocks. Original loops remain for the control.
        internal static IEnumerable<CodeInstruction> Near(IEnumerable<CodeInstruction> instructions,ILGenerator generator)
        {
            Wave.VerifiedSort=Wave.Hook=NearInstalled=false;
            var b=new List<CodeInstruction>(instructions);
            var field=AccessTools.DeclaredField(typeof(ZNetScene),"m_tempCurrentObjects2");
            if(b.Count!=111 || field?.FieldType!=typeof(List<ZDO>) ||
               !Equals(b[5].operand,field) || !Equals(b[27].operand,field) ||
               b[10].opcode!=OpCodes.Ldarg_1 || b[10].blocks.Count!=0 ||
               !b[11].Calls(typeof(List<ZDO>).GetMethod("GetEnumerator")) ||
               !b[18].Calls(AccessTools.PropertyGetter(typeof(ZDO),"Created")) ||
               !b[23].Calls(AccessTools.DeclaredMethod(typeof(ZDO),"GetPosition",Type.EmptyTypes)) ||
               !b[24].Calls(AccessTools.DeclaredMethod(typeof(Utils),"DistanceSqr",new[]{typeof(Vector3),typeof(Vector3)})) ||
               !Equals(b[25].operand,AccessTools.Field(typeof(ZDO),"m_tempSortValue")) ||
               b[37].opcode!=OpCodes.Endfinally || b[38].opcode!=OpCodes.Ldarg_0)return b;
            if(b[44].Calls(AccessTools.DeclaredMethod(typeof(Mathf),"Max",new[]{typeof(int),typeof(int)})) &&
               b[45].opcode==OpCodes.Stloc_1 && b[45].blocks.Count==0 && b[45].labels.Count==0){
                Wave.Hook=true;
                if(b[48].opcode==OpCodes.Ldnull && b[49].opcode==OpCodes.Ldftn &&
                   Equals(b[49].operand,AccessTools.DeclaredMethod(typeof(ZNetScene),"ZDOCompare")) &&
                   b[50].opcode==OpCodes.Newobj && b[51].Calls(typeof(List<ZDO>).GetMethod("Sort",new[]{typeof(Comparison<ZDO>)}))){
                    b[51].opcode=OpCodes.Call;
                    b[51].operand=AccessTools.DeclaredMethod(typeof(Wave),nameof(Wave.Sort));
                    Wave.VerifiedSort=true;
                }
                if(!b[69].Calls(AccessTools.DeclaredMethod(typeof(ZNetScene),"CreateObject")) ||
                    b[79].opcode!=OpCodes.Ldarg_3 || b[80].opcode!=OpCodes.Ldind_I4 ||
                    b[81].opcode!=OpCodes.Ldloc_1 || (b[82].opcode!=OpCodes.Blt_S && b[82].opcode!=OpCodes.Blt) ||
                    b[82].labels.Count!=0 || b[82].blocks.Count!=0){
                    Wave.Hook=false;
                }else{
                    b.InsertRange(82,new[]{new CodeInstruction(OpCodes.Ldarg_3),new CodeInstruction(OpCodes.Ldind_I4),
                        new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(Wave),nameof(Wave.Adjust)))});
                }
                b.InsertRange(45,new[]{new CodeInstruction(OpCodes.Ldarg_0),new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld,field),new CodeInstruction(OpCodes.Ldarg_2),
                    new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(Wave),nameof(Wave.Choose)))});
            }
            var end=generator.DefineLabel();
            b[38].labels.Add(end);
            b.InsertRange(10,new[]{new CodeInstruction(OpCodes.Ldarg_1),new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldfld,field),new CodeInstruction(OpCodes.Ldloc_0),
                new CodeInstruction(OpCodes.Call,Helper(nameof(SelectNear))),new CodeInstruction(OpCodes.Brtrue,end)});
            NearInstalled=true;
            return b;
        }

        internal static IEnumerable<CodeInstruction> Distant(IEnumerable<CodeInstruction> instructions,ILGenerator generator)
        {
            DistantInstalled=false;
            var b=new List<CodeInstruction>(instructions);
            if(b.Count!=43 || b[17].opcode!=OpCodes.Ldloc_1 || b[17].blocks.Count!=0 ||
               !b[18].Calls(typeof(List<ZDO>).GetMethod("GetEnumerator")) ||
               !b[25].Calls(AccessTools.PropertyGetter(typeof(ZDO),"Distant")) ||
               b[27].opcode!=OpCodes.Ldarg_2 || !b[29].Calls(typeof(List<ZDO>).GetMethod("Add")) ||
               b[37].opcode!=OpCodes.Endfinally || b[38].opcode!=OpCodes.Ldarg_3)return b;
            var end=generator.DefineLabel();
            b[38].labels.Add(end);
            var first=new CodeInstruction(OpCodes.Ldloc_1);
            first.labels.AddRange(b[17].labels);
            b[17].labels.Clear();
            b.InsertRange(17,new[]{first,new CodeInstruction(OpCodes.Ldarg_2),
                new CodeInstruction(OpCodes.Call,Helper(nameof(SelectDistant))),new CodeInstruction(OpCodes.Brtrue,end)});
            DistantInstalled=true;
            return b;
        }

        // A room may change between spawns. Only empty scratch storage survives a query.
        static class Scratch<T> where T:Component
        {
            [ThreadStatic] internal static List<T> Items;
            [ThreadStatic] internal static bool Busy;
        }
        internal static T[] Components<T>(GameObject root) where T:Component
        {
            if(!Enabled || Scratch<T>.Busy || !root)return Utils.GetEnabledComponentsInChildren<T>(root);
            Scratch<T>.Busy=true;
            var items=Scratch<T>.Items??(Scratch<T>.Items=new List<T>(16));
            try{
                root.GetComponentsInChildren<T>(false,items);
                int n=items.Count;
                if(n==0){++RoomScans;return Array.Empty<T>();}
                int keep=0;
                var transform=root.transform;
                bool active=root.activeInHierarchy;
                for(int i=0;i<n;i++){
                    var c=items[i];
                    if(!c)return Utils.GetEnabledComponentsInChildren<T>(root);
                    if(c.transform==transform)continue;
                    // An active root with includeInactive=false already excludes inactive ancestors.
                    if(!active && !Utils.IsEnabledInheirarcy(c.gameObject,root))continue;
                    items[keep++]=c;
                }
                ++RoomScans; RoomComponents+=keep;
                if(keep==0)return Array.Empty<T>();
                var result=new T[keep];
                items.CopyTo(0,result,0,keep);
                return result;
            }
            finally{
                items.Clear();
                if(items.Capacity>4096)Scratch<T>.Items=null;
                Scratch<T>.Busy=false;
            }
        }

        internal static IEnumerable<CodeInstruction> Rooms(IEnumerable<CodeInstruction> instructions)
        {
            RoomInstalled=RoomReturn.Hook=false;
            var b=new List<CodeInstruction>(instructions);
            if(b.Count!=447)return b;
            var types=new[]{typeof(ZNetView),typeof(RandomObject),typeof(RandomSpawn)};
            var orig=AccessTools.DeclaredMethod(typeof(Utils),"GetEnabledComponentsInChildren");
            if(orig==null || !orig.IsGenericMethodDefinition)return b;
            for(int i=0;i<3;i++)
                if(!b[12+i*5].Calls(orig.MakeGenericMethod(types[i])))return b;
            for(int i=0;i<3;i++)b[12+i*5].operand=Helper(nameof(Components)).MakeGenericMethod(types[i]);
            var original=AccessTools.DeclaredMethod(typeof(SoftReferenceableAssets.SoftReferenceUtility),"Instantiate",
                new[]{typeof(SoftReferenceableAssets.SoftReference<GameObject>),typeof(Vector3),typeof(Quaternion),typeof(Transform)});
            if(original!=null && b[351].Calls(original) && b[351].labels.Count==0 && b[351].blocks.Count==0 &&
                b[349].opcode==OpCodes.Ldarg_0 && b[350].opcode==OpCodes.Call){
                b[351].operand=AccessTools.DeclaredMethod(typeof(RoomReturn),nameof(RoomReturn.Place));
                b.InsertRange(351,new[]{new CodeInstruction(OpCodes.Ldarg_S,(byte)4),new CodeInstruction(OpCodes.Ldarg_S,(byte)5)});
                RoomReturn.Hook=true;
            }
            RoomInstalled=true;
            return b;
        }
    }
}
