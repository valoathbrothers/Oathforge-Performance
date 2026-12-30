using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    // A pair only permits a method review. No decision here admits another
    // integration, such as grounding, scene removal, or ZNetView reset.
    internal static class RaftReview
    {
        const string Id="zolantris.ValheimRAFT";
        const BindingFlags Static=BindingFlags.Static|BindingFlags.DeclaredOnly|BindingFlags.NonPublic|BindingFlags.Public;
        static readonly Guid oldRoot=new Guid("994c85b1-031c-4e68-b1f2-4b4a18faa9b5");
        static readonly Guid newRoot=new Guid("c3533e4c-90e3-4869-97f5-d9d3560c7f9c");
        static readonly Guid oldPart=new Guid("a97e7d60-1119-4204-b2c4-4f74185d14a8");
        static readonly Guid newPart=new Guid("ee6dc9d2-94f1-44de-aa25-158972b51f2f");

        internal static bool Pair(System.Version v,Guid plugin,Guid vehicles)
        {
            if(v==null || v.Revision!=-1 || plugin==Guid.Empty || vehicles==Guid.Empty || plugin==vehicles)return false;
            if(v==new System.Version(5,1,4))return plugin==oldRoot && vehicles==oldPart;
            if(v==new System.Version(6,0,4))return plugin==newRoot && vehicles==newPart;
            // Permit inspection of a coherent 6.0 patch update only.
            return v.Major==6 && v.Minor==0 && v.Build>4 && plugin!=oldRoot && plugin!=newRoot &&
                   vehicles!=oldPart && vehicles!=newPart && vehicles!=oldRoot && vehicles!=newRoot &&
                   plugin!=oldPart && plugin!=newPart;
        }
        internal static bool Modules(Assembly root,Assembly vehicles,System.Version version)
        {
            if(root==null || vehicles==null || root.IsDynamic || vehicles.IsDynamic ||
               !Pair(version,root.ManifestModule.ModuleVersionId,vehicles.ManifestModule.ModuleVersionId))return false;
            var expected="ValheimVehicles, Version="+(version.Major==5?"1.0.0.0":version+".0")+
                         ", Culture=neutral, PublicKeyToken=null";
            return root.FullName=="ValheimRAFT, Version="+version+".0, Culture=neutral, PublicKeyToken=null" &&
                   vehicles.FullName==expected &&
                   root.GetReferencedAssemblies().Where(r=>r.Name=="ValheimVehicles").Select(r=>r.FullName).SequenceEqual(new[]{expected});
        }
        internal static Assembly Live()
        {
            if(!Chainloader.PluginInfos.TryGetValue(Id,out var info) || info?.Instance==null || info.Metadata.GUID!=Id ||
               typeof(Harmony).Module.ModuleVersionId!=new Guid("474744d6-5d8e-460f-a08c-d5fd82b5d65f"))return null;
            return Resolve(info.Instance.GetType(),info.Metadata.Version,AppDomain.CurrentDomain.GetAssemblies());
        }
        internal static Assembly Resolve(Type plugin,System.Version version,Assembly[] loaded)
        {
            if(plugin==null || version==null || plugin.FullName!="ValheimRAFT.ValheimRaftPlugin" ||
               plugin.Module!=plugin.Assembly.ManifestModule || !typeof(BaseUnityPlugin).IsAssignableFrom(plugin))return null;
            var tags=plugin.GetCustomAttributesData().Where(x=>x.AttributeType==typeof(BepInPlugin)).ToArray();
            if(tags.Length!=1)return null;
            var args=tags[0].ConstructorArguments;
            if(tags[0].NamedArguments.Count!=0 || args.Count!=3 || (string)args[0].Value!=Id ||
               (string)args[1].Value!="ValheimRAFT" || (string)args[2].Value!=version.ToString())return null;
            var vehicles=loaded.Where(a=>a.GetName().Name=="ValheimVehicles").ToArray();
            if(vehicles.Length!=1 || !loaded.Where(a=>a.GetName().Name=="ValheimRAFT").SequenceEqual(new[]{plugin.Assembly}))return null;
            return Modules(plugin.Assembly,vehicles[0],version)?vehicles[0]:null;
        }
        internal static bool Owns(Patches hooks,string owner,MethodInfo patch)
        {
            return hooks!=null && hooks.Owners.Count==1 && hooks.Owners[0]==owner &&
                hooks.Transpilers.Count==1 && hooks.Transpilers[0].owner==owner &&
                hooks.Prefixes.Count==0 && hooks.Postfixes.Count==0 && hooks.ILManipulators.Count==0 &&
                hooks.Finalizers.Count==0 && patch!=null && patch.Equals(hooks.Transpilers[0].PatchMethod);
        }
        // HarmonyX can return new Patches wrappers around the same registration.
        // Removing a patch and adding the same method again creates a new Patch.
        // A stale installation must never claim or retire that new registration.
        internal sealed class Registration
        {
            readonly string owner;
            readonly MethodInfo edit;
            Patch captured;
            internal Registration(string owner,MethodInfo edit){this.owner=owner;this.edit=edit;}
            internal bool Bind(Patches hooks)
            {
                if(captured!=null || !Owns(hooks,owner,edit))return false;
                captured=hooks.Transpilers[0];
                return true;
            }
            internal bool Current(Patches hooks)=>captured!=null && Owns(hooks,owner,edit) &&
                ReferenceEquals(captured,hooks.Transpilers[0]);
            internal void Withdraw(Harmony harmony,MethodInfo method)
            {
                if(harmony.Id==owner && Current(Harmony.GetPatchInfo(method)))
                    harmony.Unpatch(method,edit);
            }
        }

        static bool Body(MethodInfo method,int stack,params Type[] locals)
        {
            if(method==null || !method.IsStatic || method.ContainsGenericParameters || method.IsGenericMethod ||
               method.Module!=method.Module.Assembly.ManifestModule)return false;
            var body=method.GetMethodBody();
            return body!=null && body.InitLocals && body.MaxStackSize==stack &&
                body.ExceptionHandlingClauses.Count==0 && body.LocalVariables.All(x=>!x.IsPinned) &&
                body.LocalVariables.Select(x=>x.LocalType).SequenceEqual(locals);
        }
        internal static bool Shape(List<CodeInstruction> code,string expected)
        {
            if(code==null)return false;
            var pattern=expected.Split(' ');
            if(code.Count!=pattern.Length)return false;
            var targets=new HashSet<Label>();
            for(int i=0;i<code.Count;i++){
                var op=code[i];
                if(op==null || op.blocks.Count!=0)return false;
                string name=op.opcode.Name;
                if(op.opcode.OperandType==OperandType.ShortInlineBrTarget ||
                   op.opcode.OperandType==OperandType.InlineBrTarget){
                    if(!(op.operand is Label mark))return false;
                    targets.Add(mark);
                    if(name.EndsWith(".s",StringComparison.Ordinal))name=name.Substring(0,name.Length-2);
                    name+=":"+code.FindIndex(x=>x.labels.Contains(mark));
                }
                if(name!=pattern[i] || (op.opcode.OperandType==OperandType.InlineNone && op.operand!=null))return false;
            }
            return code.SelectMany(x=>x.labels).All(mark=>targets.Remove(mark)) && targets.Count==0;
        }
        internal static bool Local(CodeInstruction instruction,int index,Type type) =>
            instruction.operand is LocalBuilder slot && slot.LocalIndex==index && slot.LocalType==type && !slot.IsPinned;
        internal static bool Query(MethodInfo method,List<CodeInstruction> code)
        {
            if(!Body(method,8,typeof(RaycastHit[]),typeof(int),typeof(bool),typeof(int),typeof(RaycastHit)) ||
               !ShipScratch.Match(code) || !Shape(code,
                "ldarg.2 ldnull stind.ref ldc.i4.5 newarr stloc.0 ldarg.0 ldarg.1 ldloc.0 ldc.r4 ldc.i4.1 newarr "+
                "dup ldc.i4.0 ldstr stelem.ref call call stloc.1 ldc.i4.0 stloc.2 ldloc.1 ldc.i4.0 ble:51 ldc.i4.0 "+
                "stloc.3 br:48 ldloc.0 ldloc.3 ldelem stloc.s ldarg.2 ldloca.s call callvirt callvirt stind.ref "+
                "ldarg.2 ldind.ref call brfalse:44 ldc.i4.1 stloc.2 br:51 ldloc.3 ldc.i4.1 add stloc.3 ldloc.3 ldloc.1 blt:27 ldloc.2 ret"))return false;
            var part=method.Module.GetType("ValheimVehicles.Controllers.VehiclePiecesController",true);
            var pars=method.GetParameters();
            return method.Name=="HasShipInDirection" && method.DeclaringType.FullName=="ValheimVehicles.Helpers.WaterZoneUtils" &&
                method.IsPublic && method.ReturnType==typeof(bool) && pars.Length==3 && pars[2].IsOut &&
                pars[0].ParameterType==typeof(Vector3) && pars[1].ParameterType==typeof(Vector3) && pars[2].ParameterType==part.MakeByRefType() &&
                Local(code[30],4,typeof(RaycastHit)) && Local(code[32],4,typeof(RaycastHit)) &&
                Equals(code[33].operand,typeof(RaycastHit).GetProperty("transform").GetGetMethod()) &&
                Equals(code[34].operand,typeof(Transform).GetProperty("root").GetGetMethod()) &&
                code[35].operand is MethodInfo get && get.DeclaringType==typeof(Component) && get.Name=="GetComponent" &&
                get.IsGenericMethod && get.GetGenericArguments().Single()==part && get.GetParameters().Length==0 && get.ReturnType==part &&
                Equals(code[39].operand,typeof(UnityEngine.Object).GetMethod("op_Implicit",new[]{typeof(UnityEngine.Object)}));
        }
        internal static bool Alias(MethodInfo hook,MethodInfo resolve,List<CodeInstruction> a,List<CodeInstruction> b)
        {
            if(!Body(hook,2,typeof(int)) || !Body(resolve,3,typeof(int)) || hook.Module!=resolve.Module ||
               hook.DeclaringType.FullName!="ValheimVehicles.ValheimVehicles.Patches.ZDO_Patch" ||
               hook.Name!="ZDO_GetPrefab_AliasMigrationPatch" || hook.ReturnType!=typeof(void) || !hook.IsPrivate ||
               resolve.DeclaringType.FullName!="ValheimVehicles.Prefabs.PrefabRegistryController" ||
               resolve.Name!="ResolveAliasedHash" || resolve.ReturnType!=typeof(int) || !resolve.IsPublic ||
               resolve.GetParameters().Single().ParameterType!=typeof(int) ||
               !Shape(a,"ldarg.0 ldfld call stloc.0 ldloc.0 ldarg.0 ldfld beq:14 ldarg.0 ldloc.0 callvirt ldarg.1 ldloc.0 stind.i4 ret") ||
               !Shape(b,"ldsfld ldarg.0 ldloca.s callvirt brtrue:7 ldarg.0 ret ldloc.0 ret"))return false;
            var pars=hook.GetParameters();
            var field=typeof(ZDO).GetField("m_prefab",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
            var set=typeof(ZDO).GetMethod("SetPrefab",new[]{typeof(int)});
            var map=resolve.DeclaringType.GetField("_prefabAliasMap",Static);
            var dict=typeof(ConcurrentDictionary<int,int>);
            var find=dict.GetMethod("TryGetValue",new[]{typeof(int),typeof(int).MakeByRefType()});
            return pars.Length==2 && pars[0].Name=="__instance" && pars[0].ParameterType==typeof(ZDO) &&
                   pars[1].Name=="__result" && pars[1].ParameterType==typeof(int).MakeByRefType() &&
                   field?.FieldType==typeof(int) && set!=null && map?.FieldType==dict && find!=null &&
                   Equals(a[1].operand,field) && Equals(a[2].operand,resolve) && Equals(a[6].operand,field) &&
                   Equals(a[10].operand,set) && Equals(b[0].operand,map) && Local(b[2],0,typeof(int)) &&
                   Equals(b[3].operand,find) && SetterHooks(Harmony.GetPatchInfo(set)) &&
                   !(Harmony.GetPatchInfo(find)?.Owners.Count>0);
        }
        // Both reviewed packs have the community prefab index observer. The
        // scan still runs the original migration and all setter callbacks.
        internal static bool SetterHooks(Patches hooks)
        {
            if(hooks==null || hooks.Owners.Count==0)return true;
            if(hooks.Prefixes.Count!=1 || hooks.Postfixes.Count!=1 || hooks.Finalizers.Count!=0 ||
               hooks.ILManipulators.Count!=0 || hooks.Transpilers.Count!=0)return false;
            var pre=hooks.Prefixes[0];var post=hooks.Postfixes[0];
            if(pre.owner!="MidnightsFX.ValheimCommunityPatch" || post.owner!=pre.owner)return false;
            var t=pre.PatchMethod?.DeclaringType;
            if(t?.FullName!="ValheimCommunityPatch.Patches.Performance.ZdoPrefabIndexPatch+SetPrefabHook" ||
               post.PatchMethod?.DeclaringType!=t)return false;
            var key=t.Module.ModuleVersionId;
            if(pre.PatchMethod!=t.GetMethod("Prefix",Static,null,new[]{typeof(ZDO),typeof(int).MakeByRefType()},null) ||
               post.PatchMethod!=t.GetMethod("Postfix",Static,null,new[]{typeof(ZDO),typeof(int)},null))return false;
            return key==new Guid("12af0995-c16b-45c8-a5e0-5ec6a9ef3692") || key==new Guid("e5dc3e30-2dae-48aa-be10-b067f1e87652") ||
                SetterProof.Live(pre.PatchMethod,post.PatchMethod);
        }
        internal static MethodInfo Resolver(Assembly a) => a?.GetType("ValheimVehicles.Prefabs.PrefabRegistryController")
            ?.GetMethod("ResolveAliasedHash",Static,null,new[]{typeof(int)},null);
    }
}
