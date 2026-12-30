using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;

namespace OathforgePerformance
{
    // Restrict the fast path to the single list used for the fall membership
    // test. Do not touch the constructor globally or change a material, random
    // value, Unity object lifetime, registration, or component lookup.
    internal static class SeasonalRoute
    {
        const string Id="RustyMods.Seasonality";
        static readonly Guid Known=new Guid("d36925aa-6665-489d-8477-a7bf469ab3f5");
        static MethodInfo target;
        static MethodBase[] calls;
        static RaftReview.Registration registration;
        static volatile bool ready;
        static int thread,untilReview;
        [ThreadStatic] static bool installing;
        static bool applied;
        internal static bool Active=>ready;
        internal static long Reviews,Retired;

        static MethodInfo Live()
        {
            if(!Chainloader.PluginInfos.TryGetValue(Id,out var mod) || !mod.Instance ||
               mod.Metadata.GUID!=Id || mod.Metadata.Version.ToString()!="3.8.7")return null;
            var a=mod.Instance.GetType().Assembly;
            if(a.IsDynamic || a.ManifestModule.ModuleVersionId!=Known)return null;
            return AccessTools.DeclaredMethod(a.GetType("Seasonality.RandomColors",true),"Awake",Type.EmptyTypes);
        }

        internal static MethodBase[] Proof(MethodInfo awake,List<CodeInstruction> code,
            Func<ConstructorInfo,List<CodeInstruction>> read,Func<MethodBase,bool> plain)
        {
            try{
                if(awake==null || !awake.IsPublic || awake.IsStatic || awake.Name!="Awake" ||
                   awake.DeclaringType?.FullName!="Seasonality.RandomColors" ||
                   awake.DeclaringType.BaseType!=typeof(UnityEngine.MonoBehaviour) ||
                   awake.ReturnType!=typeof(void) || awake.GetParameters().Length!=0 ||
                   awake.Module.ModuleVersionId!=Known || awake.Module.Assembly.ManifestModule!=awake.Module ||
                   awake.Module.Assembly.FullName!="Seasonality, Version=3.8.7.0, Culture=neutral, PublicKeyToken=null" ||
                   !EpicProof.Runtime(typeof(object).Module.ModuleVersionId,typeof(Enumerable).Module.ModuleVersionId) ||
                   !RaftReview.Shape(code,
                    "nop ldsfld callvirt ldc.i4.0 ceq stloc.0 ldloc.0 brfalse:9 br:38 "+
                    "ldsfld callvirt newobj ldfld ldarg.0 call ldstr ldsfld callvirt callvirt "+
                    "ldc.i4.0 ceq stloc.1 ldloc.1 brfalse:25 br:38 ldarg.0 ldarg.0 ldc.i4.1 "+
                    "call stfld ldarg.0 ldarg.0 call stfld ldsfld ldarg.0 callvirt nop ret"))return null;
                var type=awake.Module.GetType("Seasonality.StringListConfig",true);
                var ctor=type.GetConstructor(new[]{typeof(string)});
                var names=AccessTools.DeclaredField(type,"m_names");
                var config=AccessTools.DeclaredField(awake.Module.GetType("Seasonality.Configs",true),"m_fallObjects");
                var get=AccessTools.PropertyGetter(typeof(ConfigEntry<string>),"Value");
                var contains=typeof(List<string>).GetMethod("Contains",new[]{typeof(string)});
                if(type.BaseType!=typeof(object) || type.GetMethod("Finalize",BindingFlags.DeclaredOnly|
                   BindingFlags.NonPublic|BindingFlags.Instance)!=null || ctor==null || config?.FieldType!=typeof(ConfigEntry<string>) ||
                   !config.IsStatic || names?.FieldType!=typeof(List<string>) || names.IsStatic ||
                   !config.Equals(code[9].operand) || !code[10].Calls(get) || !ctor.Equals(code[11].operand) ||
                   !names.Equals(code[12].operand) || !code[14].Calls(AccessTools.PropertyGetter(typeof(UnityEngine.Object),"name")) ||
                   !Equals(code[15].operand,"(Clone)") || !Equals(code[16].operand,typeof(string).GetField("Empty")) ||
                   !code[17].Calls(typeof(string).GetMethod("Replace",new[]{typeof(string),typeof(string)})) ||
                   !code[18].Calls(contains) || code.Skip(10).Take(9).Any(x=>x.labels.Count!=0))return null;
                var list=read(ctor);
                var split=typeof(string).GetMethod("Split",new[]{typeof(char[])});
                var toList=typeof(Enumerable).GetMethods().Single(x=>x.Name=="ToList" && x.GetParameters().Length==1)
                    .MakeGenericMethod(typeof(string));
                if(!RaftReview.Shape(list,"ldarg.0 call nop ldarg.0 ldarg.1 ldc.i4.1 newarr dup ldc.i4.0 ldc.i4.s stelem.i2 callvirt call stfld ret") ||
                   !Equals(list[1].operand,typeof(object).GetConstructor(Type.EmptyTypes)) ||
                   !Equals(list[6].operand,typeof(char)) || Convert.ToInt32(list[9].operand)!=44 ||
                   !list[11].Calls(split) || !list[12].Calls(toList) || !names.Equals(list[13].operand))return null;
                // First access takes the original constructor, including its
                // existing type initializer. Never skip a finalizer or a new
                // observer. Every operation a cache hit replaces is tracked.
                var observed=new MethodBase[]{ctor,split,toList,toList.GetGenericMethodDefinition(),
                    typeof(List<string>).GetConstructor(new[]{typeof(IEnumerable<string>)}),
                    typeof(object).GetConstructor(Type.EmptyTypes),contains,get,type.TypeInitializer};
                return observed.All(plain)?observed:null;
            }catch(Exception){return null;}
        }

        internal static void Install(Harmony harmony)
        {
            target=Live();
            if(!EpicProof.Clean(target))throw new NotSupportedException("unknown Seasonality build or Awake owner");
            var edit=AccessTools.DeclaredMethod(typeof(SeasonalRoute),nameof(Rewrite));
            registration=new RaftReview.Registration(harmony.Id,edit);
            try{
                applied=false;
                installing=true;
                harmony.Patch(target,transpiler:new HarmonyMethod(edit){priority=Priority.Last});
                if(!registration.Bind(Harmony.GetPatchInfo(target)) || !applied)
                    throw new NotSupportedException("unreviewed seasonal membership or owner");
                untilReview=0;
                thread=Thread.CurrentThread.ManagedThreadId;
                SeasonalNames.Enable();
                ready=true;
            }catch{
                Stop();
                registration.Withdraw(harmony,target);
                throw;
            }finally{installing=false;}
        }
        internal static void Stop()
        {
            if(ready)++Retired;
            ready=false;
            SeasonalNames.Clear();
        }
        internal static bool Unchanged(MethodBase[] observers)
        {
            for(int i=0;i<observers.Length;i++)if(!EpicProof.Clean(observers[i]))return false;
            return true;
        }
        internal static void Boundary()
        {
            if(!ready)return;
            try{
                ++Reviews;
                if(!Equals(Live(),target) || !registration.Current(Harmony.GetPatchInfo(target)) ||
                   !Unchanged(calls))Stop();
            }catch(Exception){Stop();}
        }
        static List<string> Names(string text)
        {
            if(!ready || thread!=Thread.CurrentThread.ManagedThreadId)return null;
            try{
                // Recompiling Awake clears the route immediately via Rewrite.
                // Check every dependency each time, including in the same frame.
                if(untilReview==0){
                    Boundary();
                    if(!ready)return null;
                    untilReview=255;
                }else{
                    --untilReview;
                    if(!Unchanged(calls)){Stop();return null;}
                }
                return SeasonalNames.Reuse(text);
            }catch(Exception){Stop();return null;}
        }
        static void Capture(List<string> list,string text)
        {
            if(ready)SeasonalNames.Learn(text,list);
        }
        static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions,ILGenerator generator)
        {
            if(!installing){Stop();return instructions;}
            var code=new List<CodeInstruction>(instructions);
            calls=Proof(target,code,m=>PatchProcessor.GetOriginalInstructions(m),EpicProof.Clean);
            if(calls==null)return code;
            var result=Insert(code,generator);
            applied=true;
            return result;
        }
        // A hit and a miss leave one new List<string> on the original stack.
        // Keep the original newobj and ldfld for every miss and all fallbacks.
        internal static List<CodeInstruction> Insert(List<CodeInstruction> code,ILGenerator generator)
        {
            var text=generator.DeclareLocal(typeof(string));
            var found=generator.DefineLabel();
            var result=code.Select(op=>new CodeInstruction(op)).ToList();
            result[8].opcode=OpCodes.Br;
            result[13].labels.Add(found);
            result.InsertRange(13,new[]{
                new CodeInstruction(OpCodes.Dup),new CodeInstruction(OpCodes.Ldloc,text),
                new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(SeasonalRoute),nameof(Capture)))});
            result.InsertRange(11,new[]{
                new CodeInstruction(OpCodes.Stloc,text),new CodeInstruction(OpCodes.Ldloc,text),
                new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(SeasonalRoute),nameof(Names))),
                new CodeInstruction(OpCodes.Dup),new CodeInstruction(OpCodes.Brtrue,found),
                new CodeInstruction(OpCodes.Pop),new CodeInstruction(OpCodes.Ldloc,text)});
            return result;
        }
    }
}
