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
        static Assembly expectedAlias;
        static bool requireAlias;
        [ThreadStatic] static bool installing;
        static volatile bool active;
        static RaftReview.Registration registration;
        static volatile bool applied;
        static long localPasses,repeats,possible,eligible,checkedRows;
        internal static long Eligible=>eligible;
        internal static long Hits=>repeats;
        internal static bool Active=>active;
        internal static void Clear(){active=false;expectedAlias=null;requireAlias=false;}
        internal static string Report()=>"Trader daily scans="+localPasses+" repeated negatives="+repeats+
            " possible="+possible+" active="+active+" checked="+checkedRows+" eligible="+eligible;
        static Assembly Live()
        {
            if(!Chainloader.PluginInfos.TryGetValue(Id,out var mod) || mod?.Instance==null ||
               mod.Metadata.GUID!=Id || mod.Metadata.Version.ToString()!="2.0.6")
                throw new NotSupportedException("unverified trader version");
            var a=mod.Instance.GetType().Assembly;
            if(a.ManifestModule.ModuleVersionId!=Version)throw new NotSupportedException("trader version changed");
            return a;
        }
        internal static MethodInfo Prepare(Assembly vehicles,bool required)
        {
            var a=Live();
            const BindingFlags f=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.DeclaredOnly;
            target=a.GetType("TradersExtended.TraderCoins")?.GetMethod("UpdateTradersCoinsDaily",f,null,Type.EmptyTypes,null);
            normalize=a.GetType("TradersExtended.TradersExtended")?.GetMethod("TraderName",f,null,new[]{typeof(string)},null);
            if(target==null || target.ReturnType!=typeof(bool) || normalize==null || normalize.ReturnType!=typeof(string)
              || Harmony.GetPatchInfo(target)?.Owners.Count>0 || Harmony.GetPatchInfo(normalize)?.Owners.Count>0)
                throw new NotSupportedException("unknown trader hooks");
            expectedAlias=vehicles;
            var getter=typeof(ZDO).GetMethod("GetPrefab",flags,null,Type.EmptyTypes,null);
            requireAlias=required || (getter!=null && Harmony.GetPatchInfo(getter)?.Owners.Count>0);
            return target;
        }
        internal static void Install(Harmony harmony)
        {
            if(target==null || target.Module.Assembly!=Live() || !Plain(target))
                throw new NotSupportedException("trader changed after review");
            registration=new RaftReview.Registration(harmony.Id,helper(nameof(Edit)));
            try{
                active=false;
                main=System.Threading.Thread.CurrentThread.ManagedThreadId;
                applied=false;
                installing=true;
                harmony.Patch(target,transpiler:new HarmonyMethod(typeof(TraderScan),nameof(Edit)){priority=Priority.Last});
                if(!applied || !registration.Current(Harmony.GetPatchInfo(target)))
                    throw new NotSupportedException("changed trader loop or owner");
                active=true;
            }catch{
                Clear();
                registration.Withdraw(harmony,target);
                throw;
            }finally{installing=false;}
        }
        static readonly Guid game=new Guid("b3cf4adf-0876-4019-8324-77f50fd4f5af");
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static|BindingFlags.Instance;
        internal sealed class Pass
        {
            const int slots=1024;
            struct Row {internal object item;internal int id;internal uint stamp;}
            readonly Row[] rows=new Row[slots];
            uint generation=1;
            internal bool Retired { get; private set; }
            // A setter or interaction may have changed other plugins while this
            // scan was running. End this pass locally. The next pass performs
            // the complete compatibility review before any reuse can resume.
            internal void Retire(){Reset();Retired=true;}
            internal void Reset(){
                if(++generation==0){Array.Clear(rows,0,rows.Length);generation=1;}
            }
            internal bool Seen(object value,int original,int resolved){
                if(Retired)return false;
                if(original!=resolved)Reset();
                ref var row=ref rows[resolved&(slots-1)];
                if(row.stamp!=generation || row.id!=resolved)return false;
                if(ReferenceEquals(value,null) || !ReferenceEquals(value,row.item)){row=default(Row);return false;}
                ++eligible;
                return true;
            }
            internal void Reject(object value,int id){
                if(Retired || ReferenceEquals(value,null))return;
                ref var row=ref rows[id&(slots-1)];
                row.item=value;
                row.id=id;
                row.stamp=generation;
            }
        }

        static MethodInfo helper(string name)=>typeof(TraderScan).GetMethod(name,flags);
        static bool Plain(MethodBase m)=>m!=null && !(Harmony.GetPatchInfo(m)?.Owners.Count>0);
        // The current trader build filters its live rows before testing each
        // name. A new callback on this predicate or a string operation may
        // invalidate an earlier negative even if the prefab is still identical.
        internal static bool PlainNames(MethodInfo canonical,Func<MethodBase,bool> clean)
        {
            if(canonical==null || canonical.Module.ModuleVersionId!=Version)return false;
            var closure=canonical.Module.Assembly.GetType("TradersExtended.TraderCoins+<>c");
            var predicate=closure?.GetMethod("<UpdateTradersCoinsDaily>b__12_0",flags,null,new[]{typeof(ZDO)},null);
            return predicate?.ReturnType==typeof(bool) && !predicate.IsStatic && clean(predicate) &&
                clean(typeof(string).GetMethod("Trim",Type.EmptyTypes)) &&
                clean(typeof(string).GetMethod("ToLowerInvariant",Type.EmptyTypes)) &&
                clean(typeof(string).GetMethod("Replace",new[]{typeof(string),typeof(string)}));
        }
        internal static bool Supported()
        {
            if(!Plain(normalize) || !PlainNames(normalize,Plain) ||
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
            if(hooks==null || hooks.Owners.Count==0)return !requireAlias;
            return expectedAlias!=null && expectedAlias==RaftReview.Live() &&
                VerifiedAlias(hooks,expectedAlias,m=>PatchProcessor.GetOriginalInstructions(m));
        }
        internal static bool VerifiedAlias(Patches hooks,Assembly vehicles,Func<MethodInfo,List<CodeInstruction>> read)
        {
            var method=AliasHook(hooks);
            if(!Plain(method) || method.Module.Assembly!=vehicles)return false;
            var resolve=RaftReview.Resolver(method.Module.Assembly);
            return Plain(resolve) && RaftReview.Alias(method,resolve,read(method),read(resolve));
        }
        internal static MethodInfo AliasHook(Patches hooks)
        {
            if(hooks==null || hooks.Prefixes.Count!=0 || hooks.Transpilers.Count!=0 || hooks.ILManipulators.Count!=0 ||
               hooks.Finalizers.Count!=0 || hooks.Postfixes.Count!=1)return null;
            var hook=hooks.Postfixes[0];
            return hook.owner=="zolantris.ValheimRAFT"?hook.PatchMethod:null;
        }
        internal static void Boundary()
        {
            if(!active)return;
            try{
                if(registration==null || target==null || target.Module.Assembly!=Live() ||
                   !registration.Current(Harmony.GetPatchInfo(target)) || !Supported())active=false;
            }catch{active=false;}
        }
        static Pass Start()
        {
            try{
                if(!active || System.Threading.Thread.CurrentThread.ManagedThreadId!=main ||
                   !ZNet.instance || !ZNet.instance.IsServer() || ZNet.IsOpenServer())return null;
                Boundary();
                if(!active)return null;
                ++localPasses;
                return new Pass();
            }catch{active=false;return null;}
        }
        static bool Duplicate(Pass pass,object prefab,int original,int actual)
        {
            if(pass==null || !active || pass.Retired)return false;
            ++checkedRows;
            if(original!=actual){pass.Retire();return false;}
            if(!pass.Seen(prefab,original,actual))return false;
            ++repeats;
            return true;
        }
        static void Remember(Pass pass,object prefab,int actual){pass?.Reject(prefab,actual);}
        static void BeforeInteraction(Pass pass){if(pass!=null){pass.Retire();++possible;}}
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
            if(!installing){active=false;applied=false;return source;}
            installing=false;
            applied=false;
            if(registration!=null && !registration.Bind(Harmony.GetPatchInfo(target)))return source;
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
        static bool Local(CodeInstruction op,int index,Type type)=>
            op.operand is LocalBuilder local && !local.IsPinned && local.LocalIndex==index && local.LocalType==type;
        static bool ProtectedEntries(List<CodeInstruction> code)
        {
            // Counting labels alone misses a branch or switch that reuses
            // an existing label and arrives without a captured prefab.
            var entries=new HashSet<Label>();
            foreach(int n in new[]{54,55,66,67,71})
                if(code[n].labels.Count!=1 || !entries.Add(code[n].labels[0]))return false;
            for(int n=0;n<code.Count;n++){
                if(n==50 || n==53 || n==58 || n==65 || n==69)continue;
                object target=code[n].operand;
                if(target is Label one && entries.Contains(one))return false;
                if(target is Label[] many)foreach(var e in many)if(entries.Contains(e))return false;
            }
            return true;
        }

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
               !Local(a[46],5,typeof(ZDO)) || !Local(a[55],6,typeof(string)) || !Local(a[67],13,typeof(bool)) ||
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
            return ProtectedEntries(a);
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
