using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using BepInEx.Bootstrap;

namespace OathforgePerformance
{
    // Negative results only. The table cannot outlive this synchronous call.
    // Resolve every record and look up its prefab. Retain the full original test
    // on a miss, after any alias migration, and after any potential interaction.
    internal static class TraderScan
    {
        const string Id="shudnal.TradersExtended";
        static readonly Guid Version=new Guid("5bbeeaa4-770f-4833-8cf6-e58d173bdb43");
        static MethodInfo normalize,target;
        static string owner;
        static bool applied;
        static long localPasses,repeats,possible;
        internal static string Report()=>"Trader daily scans="+localPasses+" repeated negatives="+repeats+" possible="+possible;
        internal static void Install(Harmony harmony)
        {
            if(!Chainloader.PluginInfos.TryGetValue(Id,out var mod) || mod?.Instance==null ||
               mod.Metadata.GUID!=Id || mod.Metadata.Version.ToString()!="2.0.6")
                throw new NotSupportedException("unverified trader version");
            var a=mod.Instance.GetType().Assembly;
            if(a.ManifestModule.ModuleVersionId!=Version)throw new NotSupportedException("trader version changed");
            const BindingFlags f=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.DeclaredOnly;
            target=a.GetType("TradersExtended.TraderCoins")?.GetMethod("UpdateTradersCoinsDaily",f,null,Type.EmptyTypes,null);
            normalize=a.GetType("TradersExtended.TradersExtended")?.GetMethod("TraderName",f,null,new[]{typeof(string)},null);
            if(target==null || target.ReturnType!=typeof(bool) || normalize==null || normalize.ReturnType!=typeof(string)
              || Harmony.GetPatchInfo(target)?.Owners.Count>0 || Harmony.GetPatchInfo(normalize)?.Owners.Count>0)
                throw new NotSupportedException("unknown trader hooks");
            try{
                main=System.Threading.Thread.CurrentThread.ManagedThreadId;
                owner=harmony.Id;
                applied=false;
                harmony.Patch(target,transpiler:new HarmonyMethod(typeof(TraderScan),nameof(Edit)){priority=Priority.Last});
                if(!applied)throw new NotSupportedException("changed trader loop");
            }catch{
                harmony.Unpatch(target,HarmonyPatchType.Transpiler,harmony.Id);
                throw;
            }
        }
        static readonly Guid game=new Guid("b3cf4adf-0876-4019-8324-77f50fd4f5af");
        static readonly Guid raft=new Guid("a97e7d60-1119-4204-b2c4-4f74185d14a8");
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static|BindingFlags.Instance;
        internal sealed class Pass
        {
            const int slots=1024;
            struct Row {internal object item;internal int id;internal uint stamp;}
            readonly Row[] rows=new Row[slots];
            uint generation=1;
            internal void Reset(){
                if(++generation==0){Array.Clear(rows,0,rows.Length);generation=1;}
            }
            internal bool Seen(object value,int original,int resolved){
                if(original!=resolved)Reset();
                if(ReferenceEquals(value,null))return false;
                ref var row=ref rows[resolved&(slots-1)];
                return row.stamp==generation && row.id==resolved && ReferenceEquals(value,row.item);
            }
            internal void Reject(object value,int id){
                if(ReferenceEquals(value,null))return;
                ref var row=ref rows[id&(slots-1)];
                row.item=value;
                row.id=id;
                row.stamp=generation;
            }
        }

        static MethodInfo helper(string name)=>typeof(TraderScan).GetMethod(name,flags);
        static bool Plain(MethodBase m)=>m!=null && !(Harmony.GetPatchInfo(m)?.Owners.Count>0);
        static bool Supported()
        {
            if(!Plain(normalize) ||
               !Plain(typeof(HashSet<string>).GetMethod("Contains",new[]{typeof(string)})) ||
               !Plain(typeof(string).GetMethod("IsNullOrWhiteSpace",new[]{typeof(string)})))return false;
            if(typeof(ZDO).Module.ModuleVersionId!=game ||
               typeof(UnityEngine.Object).Module.ModuleVersionId!=new Guid("f3cbccc0-a7a6-4989-ab38-1135c726b330"))return false;
            var p=typeof(ZDO).GetMethod("GetPrefab",flags,null,Type.EmptyTypes,null);
            if(p==null || p.ReturnType!=typeof(int) ||
               !Plain(typeof(ZNetScene).GetMethod("get_instance",flags)) ||
               !Plain(typeof(ZNetScene).GetMethod("GetPrefab",flags,null,new[]{typeof(int)},null)) ||
               !Plain(typeof(UnityEngine.Object).GetMethod("get_name",flags)))return false;
            var hooks=Harmony.GetPatchInfo(p);
            if(hooks==null || hooks.Owners.Count==0)return true;
            if(hooks.Prefixes.Count!=0 || hooks.Transpilers.Count!=0 || hooks.ILManipulators.Count!=0 ||
               hooks.Finalizers.Count!=0 || hooks.Postfixes.Count!=1)return false;
            var hook=hooks.Postfixes[0];
            var method=hook.PatchMethod;
            if(hook.owner!="zolantris.ValheimRAFT" || !Plain(method) || method.Module.ModuleVersionId!=raft ||
              method.DeclaringType?.FullName!="ValheimVehicles.ValheimVehicles.Patches.ZDO_Patch" ||
              method.Name!="ZDO_GetPrefab_AliasMigrationPatch")return false;
            return Plain(method.Module.Assembly.GetType("ValheimVehicles.Prefabs.PrefabRegistryController")
                       ?.GetMethod("ResolveAliasedHash",flags,null,new[]{typeof(int)},null));
        }
        static Pass Start()
        {
            try{
                if(System.Threading.Thread.CurrentThread.ManagedThreadId!=main || !Supported() ||
                   !ZNet.instance || !ZNet.instance.IsServer() || ZNet.IsOpenServer())return null;
                var installed=Harmony.GetPatchInfo(target);
                if(installed==null || installed.Owners.Count!=1 || installed.Owners[0]!=owner ||
                   installed.Transpilers.Count!=1 || installed.Transpilers[0].owner!=owner ||
                   installed.Prefixes.Count!=0 || installed.Postfixes.Count!=0 ||
                   installed.ILManipulators.Count!=0 || installed.Finalizers.Count!=0 ||
                   !helper(nameof(Edit)).Equals(installed.Transpilers[0].PatchMethod))return null;
                ++localPasses;
                return new Pass();
            }catch{return null;}
        }
        static bool Duplicate(Pass pass,object prefab,int original,int actual)
        {
            if(pass==null || !pass.Seen(prefab,original,actual))return false;
            ++repeats;
            return true;
        }
        static void Remember(Pass pass,object prefab,int actual){pass?.Reject(prefab,actual);}
        static void BeforeInteraction(Pass pass){if(pass!=null){pass.Reset();++possible;}}
        static int main;
        static CodeInstruction Call(string name)=>new CodeInstruction(OpCodes.Call,helper(name));

        private static bool NameCheck(List<CodeInstruction> a)
        {
            if(a==null || a.Count!=197 || normalize==null || normalize.Module.ModuleVersionId!=Version ||
               Harmony.GetPatchInfo(normalize)?.Owners.Count>0)return false;
            if(a[61].opcode!=OpCodes.Call || !normalize.Equals(a[61].operand) ||
               a[62].opcode!=OpCodes.Callvirt || !(a[62].operand is MethodInfo test) ||
               !test.Equals(typeof(HashSet<string>).GetMethod("Contains",new[]{typeof(string)})))return false;
            if(a[59].opcode!=OpCodes.Ldloc_0 || a[60].opcode!=OpCodes.Ldloc_S ||
               !(a[57].operand is MethodInfo white) ||
               !white.Equals(typeof(string).GetMethod("IsNullOrWhiteSpace",new[]{typeof(string)})))
                return false;
            for(int i=59;i<=62;i++)if(a[i].labels.Count!=0 || a[i].blocks.Count!=0)return false;
            return true;
        }
        internal static IEnumerable<CodeInstruction> Edit(IEnumerable<CodeInstruction> source,ILGenerator generator)
        {
            applied=false;
            var body=new List<CodeInstruction>(source);
            if(Rewrite(body,generator))applied=true;
            return body;
        }

        // The inspected negative path. Recognition is version scoped and still
        // checked after earlier transpilers run. Calls and branch targets with
        // side effects are additionally checked by identity below.
        static readonly OpCode[] path={
            OpCodes.Call,OpCodes.Ldloc_S,OpCodes.Callvirt,OpCodes.Callvirt,OpCodes.Dup,
            OpCodes.Brtrue,OpCodes.Pop,OpCodes.Ldnull,OpCodes.Br,OpCodes.Call,
            OpCodes.Stloc_S,OpCodes.Ldloc_S,OpCodes.Call,OpCodes.Brtrue,
            OpCodes.Ldloc_0,OpCodes.Ldloc_S,OpCodes.Call,OpCodes.Callvirt,
            OpCodes.Ldc_I4_0,OpCodes.Ceq,OpCodes.Br,OpCodes.Ldc_I4_1,
            OpCodes.Stloc_S,OpCodes.Ldloc_S,OpCodes.Brfalse,OpCodes.Br
        };
        static bool IsJump(List<CodeInstruction> a,int source,int dest)=>
            a[source].operand is Label label && a[dest].labels.Contains(label);

        internal static bool Match(List<CodeInstruction> a)
        {
            if(!NameCheck(a) || a[47].opcode!=OpCodes.Callvirt || !(a[47].operand is MethodInfo objectId) ||
               !objectId.Equals(typeof(ZDO).GetMethod("GetPrefab",flags,null,Type.EmptyTypes,null)) ||
               objectId.IsStatic || objectId.ReturnType!=typeof(int) ||
               a[48].opcode!=OpCodes.Callvirt || !(a[48].operand is MethodInfo lookup) ||
               lookup.Name!="GetPrefab" || lookup.DeclaringType!=typeof(ZNetScene) ||
               lookup.ReturnType!=typeof(UnityEngine.GameObject) || lookup.GetParameters().Length!=1 ||
               lookup.GetParameters()[0].ParameterType!=typeof(int) || a[49].opcode!=OpCodes.Dup ||
               a[54].opcode!=OpCodes.Call || !(a[54].operand is MethodInfo name) || name.Name!="get_name" ||
               name.DeclaringType!=typeof(UnityEngine.Object) || a[70].opcode!=OpCodes.Br || !(a[70].operand is Label skip) ||
               !a[182].labels.Contains(skip) || (a[69].opcode!=OpCodes.Brfalse_S && a[69].opcode!=OpCodes.Brfalse) ||
               !(a[69].operand is Label yes) || !a[71].labels.Contains(yes) || a[71].labels.Count!=1 ||
               a[71].opcode!=OpCodes.Ldloc_S || a[72].opcode!=OpCodes.Call ||
               !(a[72].operand is MethodInfo config) || config.Module!=normalize.Module ||
               config.Name!="Get" || !config.IsStatic || config.IsGenericMethod ||
               config.DeclaringType?.FullName!="TradersExtended.TraderConfigManager")return false;
            for(int i=0;i<path.Length;i++)
                if(a[i+45].opcode!=path[i] || a[i+45].blocks.Count!=0)return false;
            if(!(a[45].operand is MethodInfo instance) || instance.Name!="get_instance" ||
               instance.DeclaringType!=typeof(ZNetScene) || !IsJump(a,50,54) || !IsJump(a,53,55) ||
               !IsJump(a,58,66) || !IsJump(a,65,67) ||
               !Equals(a[55].operand,a[56].operand) || !Equals(a[55].operand,a[60].operand) ||
               !Equals(a[55].operand,a[71].operand) || !Equals(a[67].operand,a[68].operand))return false;
            // A new branch into this region could bypass our captured prefab or
            // enter the negative path with a value from a different iteration.
            for(int i=46;i<=70;i++){
                int expected=(i==54 || i==55 || i==66 || i==67)?1:0;
                if(a[i].labels.Count!=expected)return false;
            }
            foreach(int k in new[]{47,48,49,70,71})
                if((k!=71 && a[k].labels.Count!=0) || a[k].blocks.Count!=0)return false;
            return true;
        }

        internal static bool Rewrite(List<CodeInstruction> a,ILGenerator generator)
        {
            var field=typeof(ZDO).GetField("m_prefab",flags);
            if(!Match(a) || field==null || field.FieldType!=typeof(int) || !Supported())return false;
            // Insert at the live method's existing branch points. Keeping all
            // original instructions also keeps the original null handling and
            // all positive-path callbacks in their existing order.
            var pass=generator.DeclareLocal(typeof(Pass));
            var before=generator.DeclareLocal(typeof(int));
            var actual=generator.DeclareLocal(typeof(int));
            var obj=generator.DeclareLocal(typeof(object));
            var exit=generator.DefineLabel();
            var fall=generator.DefineLabel();

            var proceed=new CodeInstruction(OpCodes.Ldloc,pass);
            proceed.labels.AddRange(a[71].labels);a[71].labels.Clear();
            a.InsertRange(71,new[]{proceed,Call(nameof(BeforeInteraction))});
            a[70].labels.Add(exit);
            a.InsertRange(70,new[]{new CodeInstruction(OpCodes.Ldloc,pass),new CodeInstruction(OpCodes.Ldloc,obj),
                new CodeInstruction(OpCodes.Ldloc,actual),Call(nameof(Remember))});
            a[49].labels.Add(fall);
            a.InsertRange(49,new[]{new CodeInstruction(OpCodes.Dup),new CodeInstruction(OpCodes.Stloc,obj),
                new CodeInstruction(OpCodes.Ldloc,pass),new CodeInstruction(OpCodes.Ldloc,obj),
                new CodeInstruction(OpCodes.Ldloc,before),new CodeInstruction(OpCodes.Ldloc,actual),
                Call(nameof(Duplicate)),new CodeInstruction(OpCodes.Brfalse,fall),
                new CodeInstruction(OpCodes.Pop),new CodeInstruction(OpCodes.Br,exit)});
            a.InsertRange(48,new[]{new CodeInstruction(OpCodes.Dup),new CodeInstruction(OpCodes.Stloc,actual)});
            a.InsertRange(47,new[]{new CodeInstruction(OpCodes.Dup),new CodeInstruction(OpCodes.Ldfld,field),
                new CodeInstruction(OpCodes.Stloc,before)});
            a.InsertRange(0,new[]{Call(nameof(Start)),new CodeInstruction(OpCodes.Stloc,pass)});
            return true;
        }
    }
}
