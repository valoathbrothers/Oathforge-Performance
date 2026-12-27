using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using HarmonyLib;
using HarmonyLib.Public.Patching;

namespace OathforgePerformance
{
    // Use the game's current per-type object store on every call.
    // Keep the native value lookup, including its full default and out semantics.
    // No data or identifiers are retained, and no write path is patched.
    internal static class ObjectReads
    {
        [ThreadStatic] internal static bool Applied;
        [ThreadStatic] internal static MethodInfo Pending;
        internal static int Installed;
        [ThreadStatic] internal static long Values,Outputs;

        // Diagnostic only. A recognized external accessor is left entirely
        // to its owner. A new or mixed owner also stays on its original path,
        // but cannot count as a reviewed overlap in the benchmark.
        internal static bool CommunityRead(Patches hooks)
        {
            if(hooks==null || hooks.Transpilers.Count!=1 || hooks.Prefixes.Count!=0 ||
               hooks.Postfixes.Count!=0 || hooks.Finalizers.Count!=0 || hooks.ILManipulators.Count!=0)return false;
            var edit=hooks.Transpilers[0];
            if(edit?.owner!="MidnightsFX.ValheimCommunityPatch")return false;
            var method=edit.PatchMethod;
            if(method?.DeclaringType?.FullName!="ValheimCommunityPatch.Patches.Performance.ZdoReadLookupPatch" ||
               method.Name!="AccessorTranspiler" || !method.IsStatic || method.MetadataToken!=0x06000377)return false;
            var module=method.Module.ModuleVersionId;
            return module==new Guid("12af0995-c16b-45c8-a5e0-5ec6a9ef3692") ||
                module==new Guid("e5dc3e30-2dae-48aa-be10-b067f1e87652");
        }

        // Immutable after publication. One bit per typed accessor lets a
        // closed helper retire without affecting its siblings. An open helper
        // or ZDOID dependency can retire several related accessors at once.
        internal sealed class Plan
        {
            readonly Dictionary<MethodBase,int> dependencies=new Dictionary<MethodBase,int>();
            readonly Dictionary<MethodBase,int> targets=new Dictionary<MethodBase,int>();
            readonly Dictionary<MethodBase,MethodInfo> helpers=new Dictionary<MethodBase,MethodInfo>();
            readonly object sync=new object();
            int retired,installed;
            internal volatile int Active;
            internal int Add(MethodInfo target,MethodInfo helper,MethodInfo lookup,IEnumerable<MethodInfo> shared)
            {
                if(targets.Count>=12)throw new InvalidOperationException();
                int bit=1<<targets.Count;
                targets.Add(target,bit);helpers.Add(target,helper);
                Watch(helper,bit);
                Watch(helper.GetGenericMethodDefinition(),bit);
                Watch(lookup,bit);
                foreach(var method in shared)Watch(method,bit);
                return bit;
            }
            void Watch(MethodBase method,int bit)
            {
                dependencies.TryGetValue(method,out int prior);
                dependencies[method]=prior|bit;
            }
            internal int Bit(MethodBase target)=>target!=null && targets.TryGetValue(target,out var bit)?bit:0;
            internal bool Matches(MethodBase target,MethodInfo helper)=>target!=null &&
                helpers.TryGetValue(target,out var approved) && approved==helper;
            internal void Enable(int bits){lock(sync){installed=bits;Active=bits&~retired;}}
            internal void Suspend(){lock(sync)Active=0;}
            internal void Resume(Func<MethodBase,bool> plain)
            {
                Review(installed,plain);
                lock(sync)Active=installed&~retired;
            }
            internal void Retire(int bits)
            {
                if(bits==0)return;
                lock(sync){retired|=bits;Active&=~bits;}
            }
            internal void Observe(MethodBase method,Func<MethodBase,bool> plain)
            {
                if(method==null || !dependencies.TryGetValue(method,out var affected))return;
                try{if(plain(method))return;}catch(Exception){}
                Retire(affected);
            }
            internal void Review(int bits,Func<MethodBase,bool> plain)
            {
                if(bits==0)return;
                int blocked=0;
                foreach(var pair in dependencies){
                    if((pair.Value&bits&~blocked)==0)continue;
                    try{if(plain(pair.Key))continue;}catch(Exception){}
                    blocked|=pair.Value;
                }
                Retire(blocked);
            }
        }
        internal static Plan Current=new Plan();
        static readonly Func<MethodBase,bool> Clean=Plain;
        static bool listening;
        static bool Plain(MethodBase method)
        {
            return Unowned(PatchManager.GetPatchInfo(method));
        }
        internal static bool Unowned(PatchInfo p)=>p==null ||
            (p.prefixes?.Length==0 && p.postfixes?.Length==0 && p.transpilers?.Length==0 &&
                p.finalizers?.Length==0 && p.ilmanipulators?.Length==0);
        // HarmonyX raises this event when resolving the first patcher. The
        // observer never sets the patcher or changes the registry. A cached
        // patcher can skip the event, so also poll at lifecycle boundaries.
        static void Resolved(object sender,PatchManager.PatcherResolverEventArgs args)
        {
            try{Current.Observe(args?.Original,Clean);}
            catch(Exception){Current.Retire(-1);}
        }
        internal static void Start(Plan plan)
        {
            Stop();
            Installed=0;
            Current=plan;
            PatchManager.ResolvePatcher+=Resolved;
            listening=true;
        }
        internal static void Enable(int installed)
        {
            Current.Review(installed,Clean);
            Current.Enable(installed);
        }
        internal static void Boundary()
        {
            var plan=Current;
            if(plan.Active!=0)plan.Review(plan.Active,Clean);
        }
        internal static void Resume()=>Current.Resume(Clean);
        internal static void Suspend()=>Current.Suspend();
        internal static void Stop()
        {
            Current.Retire(-1);
            if(listening){PatchManager.ResolvePatcher-=Resolved;listening=false;}
            Pending=null;
        }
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

        internal static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions,ILGenerator generator,MethodBase __originalMethod)
        {
            Applied=false;
            int bit=Current.Bit(__originalMethod);
            if(bit==0 || Pending==null || !Pending.Equals(__originalMethod)){
                Current.Retire(bit);
                return instructions;
            }
            Pending=null;
            var b=new List<CodeInstruction>(instructions);
            if(b.Count!=6 || b[0].opcode!=OpCodes.Ldsfld || !(b[0].operand is FieldInfo store) ||
               store.DeclaringType!=typeof(ZDOExtraData) ||
               b[1].opcode!=OpCodes.Ldarg_0 || b[2].opcode!=OpCodes.Ldarg_1 || b[3].opcode!=OpCodes.Ldarg_2 ||
               b[4].opcode!=OpCodes.Call || !(b[4].operand is MethodInfo original) ||
               original.DeclaringType!=typeof(ZDOHelper) || !original.IsGenericMethod || b[5].opcode!=OpCodes.Ret ||
               !Current.Matches(__originalMethod,original))
                return b;
            bool output=original.Name=="GetValue";
            if(!output && original.Name!="GetValueOrDefault")return b;
            var arguments=original.GetGenericArguments();
            if(arguments.Length!=1)return b;
            const BindingFlags local=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
            var method=typeof(ObjectReads).GetMethod(output?nameof(Output):nameof(Value),local).MakeGenericMethod(arguments);
            var a=original.GetParameters();
            var m=method.GetParameters();
            if(original.ReturnType!=method.ReturnType || a.Length!=4 || store.FieldType!=m[0].ParameterType)return b;
            for(int i=0;i<4;i++)if(a[i].ParameterType!=m[i].ParameterType || a[i].IsOut!=m[i].IsOut)return b;
            foreach(var op in b)if(op.labels.Count!=0 || op.blocks.Count!=0)return b;
            var originalCall=generator.DefineLabel();
            b[4].labels.Add(originalCall);
            b.InsertRange(4,new[]{
                new CodeInstruction(OpCodes.Ldsfld,typeof(ObjectReads).GetField(nameof(Current),local)),
                new CodeInstruction(OpCodes.Volatile),
                new CodeInstruction(OpCodes.Ldfld,typeof(Plan).GetField(nameof(Plan.Active),BindingFlags.Instance|BindingFlags.NonPublic)),
                new CodeInstruction(OpCodes.Ldc_I4,bit),
                new CodeInstruction(OpCodes.And),
                new CodeInstruction(OpCodes.Brfalse,originalCall),
                new CodeInstruction(OpCodes.Call,method),
                new CodeInstruction(OpCodes.Ret)
            });
            Applied=true;
            return b;
        }
    }
}
