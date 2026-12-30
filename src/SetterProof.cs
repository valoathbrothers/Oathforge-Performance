using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using OathforgeAdaptive;

namespace OathforgePerformance
{
    // This authorizes only the existing negative-result shortcut in TraderScan.
    // ZDO.GetPrefab, SetPrefab, RAFT migration and both index callbacks still run.
    internal static class SetterProof
    {
        const string Id="MidnightsFX.ValheimCommunityPatch";
        const string Namespace="ValheimCommunityPatch.Patches.Performance.ZdoPrefabIndexPatch";
        static readonly Guid Current=new Guid("e276780a-b3ae-428d-8b2b-e4008422f368");
        const BindingFlags Local=BindingFlags.DeclaredOnly|BindingFlags.Static|BindingFlags.NonPublic;

        internal static bool Live(MethodInfo before,MethodInfo after)
        {
            try{
                if(!Recovery.Enabled || !Chainloader.PluginInfos.TryGetValue(Id,out var mod) ||
                    mod?.Instance==null || mod.Metadata.GUID!=Id)return false;
                var type=mod.Instance.GetType();
                if(type.FullName!="ValheimCommunityPatch.ValheimCommunityPatch" ||
                    type.Module!=before.Module || !typeof(BaseUnityPlugin).IsAssignableFrom(type))return false;
                return Review(mod.Metadata.Version,before,after,m=>PatchProcessor.GetOriginalInstructions(m),EpicProof.Clean);
            }catch(Exception){return false;}
        }
        // Later patch versions must prove the exact same resolved operations.
        // Numeric metadata tokens may move even when their targets do not.
        internal static bool Pair(System.Version v,Guid id)
        {
            if(v==null || v.Major!=0 || v.Minor!=53 || v.Build<0 || v.Revision!=-1 ||
                id==Guid.Empty || id==new Guid("12af0995-c16b-45c8-a5e0-5ec6a9ef3692") ||
                id==new Guid("e5dc3e30-2dae-48aa-be10-b067f1e87652"))return false;
            return (v.Build==0)==(id==Current);
        }
        static bool Body(MethodInfo m,bool helper,params Type[] locals)
        {
            if(m==null || !m.IsStatic || !m.IsPrivate || m.ReturnType!=typeof(void) || m.IsGenericMethod ||
                m.ContainsGenericParameters || m.GetParameters().Any(p=>p.IsOptional ||
                  p.GetRequiredCustomModifiers().Length!=0 || p.GetOptionalCustomModifiers().Length!=0))
                return false;
            var b=m.GetMethodBody();
            return b!=null && b.ExceptionHandlingClauses.Count==0 && b.MaxStackSize==(helper?3:8) &&
                b.InitLocals==helper && b.LocalVariables.All(s=>!s.IsPinned) &&
                b.LocalVariables.Select(s=>s.LocalType).SequenceEqual(locals);
        }
        internal static bool Review(System.Version version,MethodInfo before,MethodInfo after,
            Func<MethodBase,List<CodeInstruction>> read,Func<MethodBase,bool> clean)
        {
            try{
                var observer=before.DeclaringType;
                var owner=observer.DeclaringType;
                var module=observer.Module;
                if(!EpicProof.Runtime(typeof(object).Module.ModuleVersionId,typeof(Enumerable).Module.ModuleVersionId) ||
                   module.Assembly.IsDynamic || module.Assembly.ManifestModule!=module ||
                   !Pair(version,module.ModuleVersionId) ||
                   module.Assembly.FullName!="ValheimCommunityPatch, Version="+version+".0, Culture=neutral, PublicKeyToken=null" ||
                   owner.FullName!=Namespace || observer.FullName!=Namespace+"+SetPrefabHook" ||
                   observer.TypeInitializer!=null || before.Name!="Prefix" || after.Name!="Postfix" ||
                   after.DeclaringType!=observer || !Body(before,false) || !Body(after,false))return false;
                var a=before.GetParameters();var b=after.GetParameters();
                if(a.Length!=2 || b.Length!=2 || a[0].Name!="__instance" || b[0].Name!="__instance" ||
                   a[0].ParameterType!=typeof(ZDO) || b[0].ParameterType!=typeof(ZDO) ||
                   a[1].Name!="__state" || b[1].Name!="__state" || !a[1].IsOut || b[1].IsOut ||
                   a[1].ParameterType!=typeof(int).MakeByRefType() || b[1].ParameterType!=typeof(int))return false;
                var uid=typeof(ZDOID);
                var ids=typeof(HashSet<ZDOID>);
                var old=typeof(Dictionary<ZDOID,int>);
                var groups=typeof(Dictionary<int,HashSet<ZDOID>>);
                var track=owner.GetMethod("Track",Local,null,new[]{uid,typeof(int)},null);
                var remove=owner.GetMethod("Untrack",Local,null,new[]{uid},null);
                var prefab=AccessTools.DeclaredField(typeof(ZDO),"m_prefab");
                var prev=owner.GetField("PrefabOf",Local);var by=owner.GetField("ByPrefab",Local);
                if(prev?.FieldType!=old || by?.FieldType!=groups || !prev.IsInitOnly || !by.IsInitOnly ||
                   !Body(track,true,typeof(int),ids) || !Body(remove,true,typeof(int),ids) ||
                   !clean(before) || !clean(after) || !clean(track) || !clean(remove))return false;
                // Do not trust a different comparer or a new callback on dictionary
                // creation. Check the initializer without invoking it.
                var ctor=owner.TypeInitializer;
                if(ctor==null || !clean(ctor) || ctor.GetMethodBody().ExceptionHandlingClauses.Count!=0)return false;
                var setup=read(ctor);
                if(setup.Count!=27 || setup.Take(4).Any(op=>op.blocks.Count!=0 || op.labels.Count!=0) ||
                   setup[0].opcode!=System.Reflection.Emit.OpCodes.Newobj || !Same(setup[0],old.GetConstructor(Type.EmptyTypes)) ||
                   setup[1].opcode!=System.Reflection.Emit.OpCodes.Stsfld || !Same(setup[1],prev) ||
                   setup[2].opcode!=System.Reflection.Emit.OpCodes.Newobj || !Same(setup[2],groups.GetConstructor(Type.EmptyTypes)) ||
                   setup[3].opcode!=System.Reflection.Emit.OpCodes.Stsfld || !Same(setup[3],by) ||
                   setup.Skip(4).Any(op=>Equals(op.operand,prev) || Equals(op.operand,by)))return false;
                var x=read(before);var y=read(after);var t=read(track);var u=read(remove);
                if(!RaftReview.Shape(x,"ldarg.1 ldarg.0 ldfld stind.i4 ret") ||
                   !RaftReview.Shape(y,"ldarg.0 ldfld ldarg.1 bne.un:5 ret ldarg.0 ldfld ldarg.0 ldfld call ret") ||
                   !RaftReview.Shape(t,"ldarg.0 ldsfld call brfalse:5 ret ldarg.1 brtrue:10 ldarg.0 call ret ldsfld ldarg.0 ldloca.s callvirt brfalse:21 ldloc.0 ldarg.1 bne.un:19 ret ldarg.0 call ldsfld ldarg.0 ldarg.1 callvirt ldsfld ldarg.1 ldloca.s callvirt brtrue:36 newobj stloc.1 ldsfld ldarg.1 ldloc.1 callvirt ldloc.1 ldarg.0 callvirt pop ret") ||
                   !RaftReview.Shape(u,"ldsfld ldarg.0 ldloca.s callvirt brtrue:6 ret ldsfld ldarg.0 callvirt pop ldsfld ldloc.0 ldloca.s callvirt brfalse:26 ldloc.1 ldarg.0 callvirt pop ldloc.1 callvirt brtrue:26 ldsfld ldloc.0 callvirt pop ret"))return false;
                bool Same(CodeInstruction op,MemberInfo member)=>member!=null && member.Equals(op.operand) &&
                    (!(member is MethodBase fn) || clean(fn));
                return Same(x[2],prefab) && Same(y[1],prefab) && Same(y[6],AccessTools.DeclaredField(typeof(ZDO),"m_uid")) &&
                    Same(y[8],prefab) && Same(y[9],track) &&
                    Same(t[1],AccessTools.DeclaredField(uid,"None")) && Same(t[2],uid.GetMethod("op_Equality",new[]{uid,uid})) &&
                    Same(t[8],remove) && Same(t[20],remove) && Same(t[10],prev) && Same(t[21],prev) &&
                    RaftReview.Local(t[12],0,typeof(int)) && Same(t[13],old.GetMethod("TryGetValue")) &&
                    Same(t[24],old.GetProperty("Item").GetSetMethod()) && Same(t[25],by) && Same(t[32],by) &&
                    RaftReview.Local(t[27],1,ids) && Same(t[28],groups.GetMethod("TryGetValue")) &&
                    Same(t[30],ids.GetConstructor(Type.EmptyTypes)) && Same(t[35],groups.GetMethod("Add")) &&
                    Same(t[38],ids.GetMethod("Add",new[]{uid})) &&
                    Same(u[0],prev) && Same(u[6],prev) && RaftReview.Local(u[2],0,typeof(int)) &&
                    Same(u[3],old.GetMethod("TryGetValue")) && Same(u[8],old.GetMethod("Remove",new[]{uid})) &&
                    Same(u[10],by) && Same(u[22],by) && RaftReview.Local(u[12],1,ids) &&
                    Same(u[13],groups.GetMethod("TryGetValue")) && Same(u[17],ids.GetMethod("Remove",new[]{uid})) &&
                    Same(u[20],ids.GetProperty("Count").GetGetMethod()) && Same(u[24],groups.GetMethod("Remove",new[]{typeof(int)}));
            }catch(Exception){return false;}
        }
    }
}
