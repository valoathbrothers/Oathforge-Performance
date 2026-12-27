using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.IO;
using System.Linq;
using BepInEx;
using System.Security.Cryptography;
using HarmonyLib;

namespace OathforgePerformance
{
    // Initialization and Harmony regeneration only. Do not keep any IL,
    // invoke a foreign transpiler, or run metadata checks during gameplay.
    internal static class PackGuard
    {
        static readonly Guid Warfare=new Guid("b3e58d0e-1f6e-412c-b864-f5da61480617");
        static readonly Guid OdinHorse=new Guid("5fa6b146-7efe-4e9e-afe4-e17a0901ec25");
        static readonly Guid Sam=new Guid("f207c05b-d64e-4810-9620-892c91093f7a");

        // An unfamiliar module never qualifies from the version alone. Bind the
        // entire method shape, resolved members, branches, locals and signatures.
        internal static string Signature(MethodInfo method,List<CodeInstruction> incoming)
        {
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            using(var hash=SHA256.Create()){
                var refs=method.Module.Assembly.GetReferencedAssemblies();
                if(refs.Length>256)throw new NotSupportedException();
                writer.Write(refs.Length);
                bool focus=method.Name=="FocusedField" && method.DeclaringType.FullName=="Warfare.RuneForgeUIView" &&
                           method.Module.Assembly.GetName().Name=="Warfare";
                foreach(var item in refs.Select(x=>ReferenceIdentity(x,focus)).OrderBy(x=>x,StringComparer.Ordinal))
                    writer.Write(item);
                var proof=new MethodProof(writer,method.Module,true);
                proof.Owner(method.DeclaringType);
                proof.Body(method,incoming);
                writer.Flush();
                return BitConverter.ToString(hash.ComputeHash(stream.ToArray())).Replace("-","");
            }
        }

        // Warfare 2.0.1 references TherzieLibrary 1.0.1.0. FocusedField has
        // no calls or types from it. Ignore only that reference's patch number.
        // A new use in the getter still changes its complete resolved proof.
        internal static string ReferenceIdentity(AssemblyName reference,bool focus)
        {
            var version=reference.Version;
            if(focus && reference.Name=="TherzieLibrary" && version!=null &&
               version.Major==1 && version.Minor==0 && version.Build>=0 && version.Revision==0 &&
               reference.FullName=="TherzieLibrary, Version="+version+", Culture=neutral, PublicKeyToken=null")
                return "TherzieLibrary, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null";
            return reference.FullName;
        }

        // Only a revision of the specific getter method may requalify. Never
        // infer that another helper in that release is also compatible.
        private const string FocusCode="2977EA144FCC948BF65B0C6779B5317A5CF8F62786357E4C9906317B1A43826C";
        private const string HorseCode="BDD382750326E1741F9E2A7FD63E7BD68FDA9CCA6A60655BF799CF2571D854EF";
        // HarmonyX on the reviewed Unity Mono can set NoInlining on the target
        // before our transpiler runs. Each stamp includes every flag and every
        // instruction. Neither alternative can authorize initial discovery.
        internal const string PinnedFocus="F469C058108FBDA21F27CE7CE9E447E3DC8F23B6F0054311F4ED07926024358B";
        internal const string PinnedHorse="ED4FD02E228FEC2A78B94B1108ADF6CB876A8E3C6D8F2053FC85A09C929B2C06";
        [ThreadStatic] internal static string Handoff;
        internal static bool OwnedPin(string helper,string stamp,MethodImplAttributes flags,Patches hooks)
        {
            if(flags!=MethodImplAttributes.NoInlining || (helper!=nameof(PackWork.Focus) &&
               helper!=nameof(PackWork.Horse)) || stamp!=(helper==nameof(PackWork.Horse)?PinnedHorse:PinnedFocus))
                return false;
            var edit=typeof(PackWork).GetMethod(helper,BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.DeclaredOnly);
            return Exclusive(hooks,edit);
        }
        internal static bool Candidate(string helper,string id,System.Version version)
        {
            if(version==null || version.Revision!=-1 || version.Build<0)return false;
            return (helper==nameof(PackWork.Focus) && id=="Therzie.Warfare" &&
                    version.Major==2 && version.Minor==0) ||
                   (helper==nameof(PackWork.Horse) && id=="Raelaziel.OdinHorse" &&
                    version.Major==1 && version.Minor==9 && version.Build>=5);
        }
        internal static bool Reviewed(Type plugin,string id,System.Version version,string helper,MethodInfo method,
                                      List<CodeInstruction> incoming)
        {
            try{
                if(!Candidate(helper,id,version) || plugin==null || method==null || !method.IsStatic ||
                   method.Module.ModuleVersionId==Guid.Empty || string.IsNullOrEmpty(method.Module.ScopeName) ||
                   method.IsGenericMethod || method.ContainsGenericParameters || method.IsAbstract ||
                   plugin.Module!=method.Module || plugin.Assembly.IsDynamic || plugin.Assembly.ManifestModule!=plugin.Module ||
                   plugin.Module.ModuleVersionId==Guid.Empty || !typeof(BaseUnityPlugin).IsAssignableFrom(plugin) ||
                   !EpicProof.Runtime(typeof(object).Module.ModuleVersionId,typeof(Enumerable).Module.ModuleVersionId))return false;
                bool horse=helper==nameof(PackWork.Horse);
                string assembly=horse?"OdinHorse":"Warfare";
                string name=horse?"Prefix":"FocusedField";
                var owner=method.DeclaringType;
                if(plugin.Assembly.GetName().Name!=assembly ||
                    plugin.FullName!=(horse?"OdinHorse.OdinHorse":"Warfare.WarfarePlugin") ||
                    owner.FullName!=(horse?"OdinHorse.OdinHorse+MonsterAI_UpdateAI_WaitPatch":"Warfare.RuneForgeUIView") ||
                    owner.GetMethod(name,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|
                        BindingFlags.Instance|BindingFlags.DeclaredOnly)!=method)return false;
                var attribute=plugin.GetCustomAttributesData().Single(a=>a.AttributeType==typeof(BepInPlugin));
                var args=attribute.ConstructorArguments;
                if(attribute.NamedArguments.Count!=0 || args.Count!=3 || (string)args[0].Value!=id ||
                   (string)args[1].Value!=assembly || (string)args[2].Value!=version.ToString())return false;
                // A nonempty original instruction stream remains necessary
                // during regeneration. Branches are compared by destination.
                if(incoming!=null && incoming.Count!=(horse?40:34))return false;
                var stamp=Signature(method,incoming);
                if(stamp==(horse?HorseCode:FocusCode)){
                    if(incoming!=null)Handoff="original";
                    return true;
                }
                if(incoming==null || typeof(Harmony).Module.ModuleVersionId!=new Guid("474744d6-5d8e-460f-a08c-d5fd82b5d65f") ||
                   !OwnedPin(helper,stamp,method.GetMethodImplementationFlags(),Harmony.GetPatchInfo(method)))return false;
                Handoff="pinned";
                return true;
            }catch(Exception){return false;}
        }
        internal static bool Reread(string id,System.Version actual,string helper,Guid module)
        {
            return Candidate(helper,id,actual) && module!=Guid.Empty &&
                (helper==nameof(PackWork.Focus) ? module!=Warfare : module!=OdinHorse);
        }
        // A cooperating loader can rewrite a body while preserving its MVID.
        // Inspect both known and new getters on every generation. Use managed
        // type metadata only, with no calls into the scene or Unity equality.
        internal static bool FromAssembly(MethodInfo method,string helper,List<CodeInstruction> input)
        {
            if(method==null || input==null || (helper!=nameof(PackWork.Focus) && helper!=nameof(PackWork.Horse)))return false;
            try{
                bool horse=helper==nameof(PackWork.Horse);
                string id=horse?"Raelaziel.OdinHorse":"Therzie.Warfare";
                var root=method.Module.GetType(horse?"OdinHorse.OdinHorse":"Warfare.WarfarePlugin",true);
                var attribute=root.GetCustomAttributesData().Single(a=>a.AttributeType==typeof(BepInPlugin));
                var args=attribute.ConstructorArguments;
                if(args.Count!=3 || !System.Version.TryParse((string)args[2].Value,out var declared))return false;
                return Reviewed(root,id,declared,helper,method,input);
            }catch(Exception){return false;}
        }

        static bool Pinned(MethodInfo method,string helper)
        {
            if(!method.IsStatic || method.ContainsGenericParameters || method.Module!=method.Module.Assembly.ManifestModule)
                return false;
            var home=method.Module.ModuleVersionId;
            var type=method.DeclaringType.FullName;
            switch(helper){
            case nameof(PackWork.SlotKeys):
                return home==Sam && type=="ValheimSkapekeysAndMore.HelperMethods" && method.Name=="GetVariantAndLevelValues";
            default:return false;
            }
        }

        // The owner id alone cannot distinguish two different methods or
        // even two registrations of the same method.
        internal static bool Exclusive(Patches hooks,MethodInfo edit)
        {
            if(hooks==null || edit==null || hooks.Prefixes.Count!=0 || hooks.Postfixes.Count!=0 ||
               hooks.Finalizers.Count!=0 || hooks.ILManipulators.Count!=0 || hooks.Transpilers.Count!=1)
                return false;
            var entry=hooks.Transpilers[0];
            return entry.owner==Plugin.Id && entry.PatchMethod==edit;
        }

        internal static bool Allow(MethodBase original,string helper,List<CodeInstruction> input)
        {
            try{
                Handoff="identity";
                if(!(original is MethodInfo method) || !method.IsStatic || method.ContainsGenericParameters ||
                   method.Module!=method.Module.Assembly.ManifestModule ||
                   typeof(Harmony).Module.ModuleVersionId!=new Guid("474744d6-5d8e-460f-a08c-d5fd82b5d65f"))return false;
                var edit=typeof(PackWork).GetMethod(helper,BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.DeclaredOnly);
                if(!Exclusive(Harmony.GetPatchInfo(method),edit))return false;
                EpicRecheck.Observe(original,helper);
                Handoff="body";
                if(helper==nameof(PackWork.SlotKeys) ? !Pinned(method,helper) : !FromAssembly(method,helper,input))return false;
                var originalCode=PatchProcessor.GetOriginalInstructions(method);
                if(!Identical(originalCode,input) || !Exclusive(Harmony.GetPatchInfo(method),edit))
                {Handoff="instructions";return false;}
                return true;
            }catch(Exception){return false;}
        }

        // Comparing two IL lists alone cannot prove the behavior of a newly
        // installed engine assembly. Pin the actual getter and equality methods.
        internal static bool ReadMethods(MethodInfo get,MethodInfo equal,bool horse,MethodInfo method)
        {
            if(!LookupShape(get,equal,horse))return false;
            var unity=typeof(UnityEngine.Object);
            const BindingFlags hidden=BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.DeclaredOnly;
            var compare=unity.GetMethod("CompareBaseObjects",hidden,null,new[]{unity,unity},null);
            var alive=unity.GetMethod("IsNativeObjectAlive",hidden,null,new[]{unity},null);
            if(compare==null || alive==null || compare.ReturnType!=typeof(bool) || alive.ReturnType!=typeof(bool))return false;
            var sources=new List<MethodBase>{get,equal,compare,alive};
            if(horse){
                var injected=typeof(UnityEngine.Component).GetMethod("get_gameObject_Injected",hidden,null,
                    new[]{typeof(IntPtr)},null);
                if(injected?.ReturnType!=typeof(IntPtr))return false;
                sources.Add(injected);
            }
            return EpicRecheck.Record(method,horse?nameof(PackWork.Horse):nameof(PackWork.Focus),sources.ToArray());
        }
        internal static bool LookupShape(MethodInfo get,MethodInfo equal,bool horse)
        {
            if(get==null || equal==null || get.IsStatic==horse || !get.IsPublic ||
               get.ContainsGenericParameters || get.GetParameters().Length!=0 ||
               get.Module.Assembly.ManifestModule!=get.Module || !equal.IsStatic || !equal.IsPublic ||
               equal.ContainsGenericParameters || equal.ReturnType!=typeof(bool) ||
               equal.Name!=(horse?"op_Equality":"op_Inequality"))return false;
            var unity=typeof(UnityEngine.Object);
            if(unity.Module.ModuleVersionId!=new Guid("f3cbccc0-a7a6-4989-ab38-1135c726b330") ||
               equal.DeclaringType!=unity || equal.Module!=unity.Module ||
               unity.GetMethod(equal.Name,new[]{unity,unity})!=equal)return false;
            var type=get.DeclaringType;
            if(horse)
                return type==typeof(UnityEngine.Component) && get.Module==unity.Module &&
                    get.ReturnType==typeof(UnityEngine.GameObject) && get==type.GetProperty("gameObject")?.GetGetMethod();
            return get.Module.ModuleVersionId==new Guid("070c632a-fb48-4cae-886c-da2145e048a0") &&
                get.Module.Assembly.GetName().Name=="UnityEngine.UI" &&
                type==get.Module.GetType("UnityEngine.EventSystems.EventSystem") &&
                get.ReturnType==type && get==type.GetProperty("current")?.GetGetMethod();
        }

        static Dictionary<Label,int> Targets(List<CodeInstruction> code)
        {
            var hits=new Dictionary<Label,int>();
            for(int i=0;i<code.Count;i++){
                var op=code[i];
                if(op==null || op.labels==null || op.blocks==null || op.blocks.Count!=0)return null;
                foreach(var tag in op.labels){
                    if(hits.ContainsKey(tag))return null;
                    hits.Add(tag,i);
                }
            }
            return hits;
        }
        static bool SameOpcode(OpCode a,OpCode b)
        {
            return a==b || (a.OperandType==OperandType.ShortInlineBrTarget &&
                b.OperandType==OperandType.InlineBrTarget && a.Name==b.Name+".s");
        }
        static bool Value(object a,object b)
        {
            if(a==null || b==null)return a==null && b==null;
            if(a is LocalBuilder x && b is LocalBuilder y)
                return x.LocalIndex==y.LocalIndex && x.LocalType==y.LocalType && x.IsPinned==y.IsPinned;
            if(a is MethodBase ma && b is MethodBase mb)return ma==mb;
            if(a is FieldInfo fa && b is FieldInfo fb)return fa==fb;
            if(a is Type ta && b is Type tb)return ta==tb;
            if(a is float f && b is float g)
                return BitConverter.ToInt32(BitConverter.GetBytes(f),0)==BitConverter.ToInt32(BitConverter.GetBytes(g),0);
            if(a is double d && b is double e)return BitConverter.DoubleToInt64Bits(d)==BitConverter.DoubleToInt64Bits(e);
            return (a is string || a is int || a is long || a is byte || a is sbyte || a is short || a is ushort) &&
                a.GetType()==b.GetType() && a.Equals(b);
        }

        internal static bool Identical(List<CodeInstruction> raw,List<CodeInstruction> now)
        {
            if(raw==null || now==null || raw.Count==0 || raw.Count!=now.Count || raw.Count>512)return false;
            var a=Targets(raw);var b=Targets(now);
            if(a==null || b==null || a.Count!=b.Count)return false;
            var x=new HashSet<Label>();var y=new HashSet<Label>();
            for(int i=0;i<raw.Count;i++){
                var left=raw[i];var right=now[i];
                if(!SameOpcode(left.opcode,right.opcode) || left.labels.Count!=right.labels.Count)return false;
                switch(left.opcode.OperandType){
                case OperandType.ShortInlineBrTarget:
                case OperandType.InlineBrTarget:
                    if(!(left.operand is Label j) || !(right.operand is Label k) ||
                       !a.TryGetValue(j,out var u) || !b.TryGetValue(k,out var v) || u!=v)return false;
                    x.Add(j);y.Add(k);break;
                case OperandType.InlineSwitch:
                case OperandType.InlineSig:return false;
                default:
                    if(!Value(left.operand,right.operand))return false;
                    break;
                }
            }
            return x.Count==a.Count && y.Count==b.Count;
        }
    }
}
