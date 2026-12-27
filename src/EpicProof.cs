using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using BepInEx;
using HarmonyLib;

namespace OathforgePerformance
{
    // Only consulted during installation and Harmony regeneration. No delegate,
    // plugin instance, handler array or per-frame compatibility check is retained.
    internal static class EpicProof
    {
        internal const string Id="randyknapp.mods.epicloot";
        const string Manager="EpicLoot.AnimationSpeedManager";
        // Normalized live 0.16.4 wrapper, closure, delegate, marker and initializer.
#if OFFLINE_PROOF
        internal const string Reviewed="71BE8D6FE102939EDC99DB56025038F474B8A884D570F69AD7F4FE00E3BC562B";
#endif
        // The installed Unity Mono runtime reports ParameterAttributes.Retval
        // where the desktop proof host reports None. Match each complete
        // fingerprint separately, without masking any bits of the metadata.
        internal const string ReviewedMono="D7448ED2856679894B997F1CA5AAE39E733AA0489A925049A335758670BEBA6B";
        // MonoMod pins the target before Harmony invokes our transpiler.
        // This digest is for exactly the wrapper-only NoInlining transition.
        internal const string PinnedMono="CF9D49D70CAB02C0940B8C5B8EA220F6274EACEF268D632B4EDCE60D71B160F7";
        static readonly Guid Legacy=new Guid("56d9b7ee-ff22-4e70-83e5-f84c96a431ba");
        static readonly Guid Current=new Guid("b26549c0-7263-4a94-8f6f-46f42be22440");
        const BindingFlags Local=BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.Static|
                                 BindingFlags.Public|BindingFlags.NonPublic;

        // No bypass for a mispaired pinned release, a downgrade, another version
        // family or a new game, Unity, BepInEx, LINQ or Harmony build.
        internal static bool Candidate(string id,System.Version actual,Guid module)
            =>id==Id && actual!=null && actual.Major==0 && actual.Minor==16 &&
              actual.Build>4 && actual.Revision==-1 && module!=Guid.Empty && module!=Legacy && module!=Current;

        internal static bool Runtime(Guid core,Guid linq)
            =>core==new Guid("b614edc3-7372-4a61-a1d1-a1bf528f0724") &&
              linq==new Guid("c12759fc-9eab-4b08-b9c1-12adb65af1ca") &&
              typeof(Character).Module.ModuleVersionId==new Guid("b3cf4adf-0876-4019-8324-77f50fd4f5af") &&
              typeof(UnityEngine.Object).Module.ModuleVersionId==new Guid("f3cbccc0-a7a6-4989-ab38-1135c726b330") &&
              typeof(BepInPlugin).Module.ModuleVersionId==new Guid("fca32019-e8e4-4f4f-9f48-9fcb90a6b753") &&
              typeof(Harmony).Module.ModuleVersionId==new Guid("474744d6-5d8e-460f-a08c-d5fd82b5d65f");

        internal static System.Version Declared(Type plugin)
        {
            var attribute=plugin.GetCustomAttributesData().Single(a=>a.AttributeType==typeof(BepInPlugin));
            var args=attribute.ConstructorArguments;
            if(args.Count!=3 || attribute.NamedArguments.Count!=0 ||
               (string)args[0].Value!=Id || (string)args[1].Value!="Epic Loot")return null;
            var text=(string)args[2].Value;
            return System.Version.TryParse(text,out var version) && version.ToString()==text ? version : null;
        }

        // Compare the references supplied by the plugin too. A loader can bind
        // different reference versions to the same assembly already in memory.
        internal static bool References(AssemblyName[] references)
        {
            foreach(string expected in new[]{
                "mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089",
                "System.Core, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089",
                "BepInEx, Version=5.4.23.5, Culture=neutral, PublicKeyToken=null",
                "0Harmony, Version=2.9.0.0, Culture=neutral, PublicKeyToken=null",
                "assembly_valheim, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null",
                "UnityEngine.CoreModule, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null",
                "UnityEngine.AnimationModule, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null"}){
                string name=expected.Substring(0,expected.IndexOf(','));
                var same=references.Where(r=>r.Name==name).ToArray();
                if(same.Length!=1 || same[0].FullName!=expected)return false;
            }
            return true;
        }

        static bool Rebuild(Type plugin,string id,System.Version actual,MethodInfo target)
        {
            return target!=null && plugin!=null && plugin.Module==target.Module &&
                   plugin.FullName=="EpicLoot.EpicLoot" && typeof(BaseUnityPlugin).IsAssignableFrom(plugin) &&
                   Candidate(id,actual,target.Module.ModuleVersionId) &&
                   Runtime(typeof(object).Module.ModuleVersionId,typeof(Enumerable).Module.ModuleVersionId) &&
                   Declared(plugin)==actual && References(plugin.Assembly.GetReferencedAssemblies());
        }

        internal static bool Adaptive(Type plugin,string id,System.Version actual,MethodInfo target)
        {
            try{
                return Rebuild(plugin,id,actual,target) && Clean(target) && Matches(target,null);
            }catch(Exception){return false;}
        }

        internal static bool Clean(MethodBase m)
        {
            if(m==null)return false;
            var info=Harmony.GetPatchInfo(m);
            return info==null || (NoOtherHooks(info) && info.Transpilers.Count==0);
        }
        static bool NoOtherHooks(Patches info)=>info.Prefixes.Count==0 && info.Postfixes.Count==0 &&
            info.Finalizers.Count==0 && info.ILManipulators.Count==0;
        internal static bool Owner(Patches info)=>info==null || (NoOtherHooks(info) &&
            (info.Transpilers.Count==0 || (info.Transpilers.Count==1 && info.Transpilers[0].owner==Plugin.Id &&
             info.Transpilers[0].PatchMethod==typeof(PackWork).GetMethod(nameof(PackWork.Handlers),Local))));

        internal static bool Allowed(MethodBase original,List<CodeInstruction> incoming)
        {
            try{
                if(!(original is MethodInfo m) || m.DeclaringType?.FullName!=Manager ||
                   m.Name!="wrapper" || !m.IsStatic || !Owner(Harmony.GetPatchInfo(m)))return false;
                // Even a known older module can have been processed by a loader.
                // Require a complete reviewed implementation on every generation.
                if(m.Module.ModuleVersionId!=Current && m.Module.ModuleVersionId!=Legacy){
                    var plugin=m.Module.Assembly.GetType("EpicLoot.EpicLoot",true);
                    if(!Rebuild(plugin,Id,Declared(plugin),m))return false;
                }
                return incoming!=null && Matches(m,incoming);
            }catch(Exception){return false;}
        }

        static bool Matches(MethodInfo m,List<CodeInstruction> incoming)
        {
            var module=m.Module;
            var identity=module.Assembly.GetName();
            if(module!=module.Assembly.ManifestModule || module.ScopeName!="EpicLoot.dll" ||
               identity.Name!="EpicLoot" || !string.IsNullOrEmpty(identity.CultureName) ||
               (identity.GetPublicKeyToken()?.Length??0)!=0 || m.DeclaringType?.FullName!=Manager ||
               m.Name!="wrapper" || !m.IsStatic)return false;
            var core=typeof(object).Module.ModuleVersionId;
            var linq=typeof(Enumerable).Module.ModuleVersionId;
            var signature=Fingerprint(m,incoming);
            if(Expected(signature,core,linq))return true;
            return incoming!=null && Pinned(signature,core,linq,m.GetMethodImplementationFlags(),Harmony.GetPatchInfo(m));
        }

        internal static bool Pinned(string signature,Guid core,Guid linq,MethodImplAttributes flags,Patches hooks)
            =>signature==PinnedMono && flags==MethodImplAttributes.NoInlining && Runtime(core,linq) &&
              hooks!=null && hooks.Transpilers.Count==1 && Owner(hooks);

        // Startup temporarily caches a reflection lookup used in the manager's
        // unchanged static initializer. The wrapper optimization never replaces
        // this lookup. Still fingerprint the complete initializer, including this
        // exact operand. Reject every other hook and any additional owner.
        internal static bool StartupLookup(MethodBase caller,int index,MethodBase method,Patches hooks)
        {
            if(index!=10 || caller?.DeclaringType?.FullName!=Manager ||
               caller!=caller.DeclaringType.TypeInitializer || hooks==null || !NoOtherHooks(hooks) ||
               hooks.Transpilers.Count!=1 || hooks.Transpilers[0].owner!="oathforge.startup.metadata" ||
               method!=typeof(AccessTools).GetMethod("DeclaredMethod",
                   new[]{typeof(Type),typeof(string),typeof(Type[]),typeof(Type[])}))return false;
            var patch=hooks.Transpilers[0].PatchMethod;
            var type=patch?.DeclaringType;
            return type?.FullName=="Oathforge.StartupMetadata" &&
                   !type.Assembly.IsDynamic && type.Assembly.GetName().Name=="OathforgeStartupPublic" &&
                   patch.IsStatic && !patch.IsGenericMethod && patch.ReturnType==typeof(IEnumerable<CodeInstruction>) &&
                   patch==type.GetMethod("Rewrite",Local,null,
                      new[]{typeof(IEnumerable<CodeInstruction>),typeof(MethodBase)},null);
        }

        internal static bool Expected(string signature,Guid core,Guid linq)
        {
            if(Runtime(core,linq))return signature==ReviewedMono;
#if OFFLINE_PROOF
            if(typeof(object).Assembly.GetName().Name=="System.Private.CoreLib" &&
               core==typeof(object).Module.ModuleVersionId && linq==typeof(Enumerable).Module.ModuleVersionId)
                return signature==Reviewed;
#endif
            return false;
        }

        internal static string Fingerprint(MethodInfo m,List<CodeInstruction> incoming)
        {
            var owner=m.DeclaringType;
            var closure=owner.GetNestedType("<>c__DisplayClass13_0",Local);
            var handler=owner.GetNestedType("Handler",Local);
            var ctor=closure.GetConstructors(Local).Single();
            var lambda=closure.GetMethods(Local).Single();
            var invoke=handler.GetMethod("Invoke",Local);
            var marker=owner.GetMethod("markerPatch",Local);
            if(closure.TypeInitializer!=null || closure.BaseType!=typeof(object) || !closure.IsSealed ||
               closure.GetInterfaces().Length!=0 || closure.GetFields(Local).Length!=1 ||
               closure.GetCustomAttributesData().Single().AttributeType!=typeof(CompilerGeneratedAttribute) ||
               ctor.IsStatic || ctor.GetParameters().Length!=0 || lambda.Name!="<wrapper>b__0" ||
               handler.TypeInitializer!=null || handler.BaseType!=typeof(MulticastDelegate) ||
               !handler.IsSealed || handler.GetFields(Local).Length!=0 || handler.GetMethods(Local).Length!=3 ||
               handler.GetConstructors(Local).Length!=1 || !Clean(invoke) || !Clean(ctor) || !Clean(lambda) ||
               !Clean(marker) || !Clean(owner.TypeInitializer))
                throw new NotSupportedException();
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            using(var hash=SHA256.Create()){
                var proof=new MethodProof(writer,m.Module);
                proof.Owner(owner);
                proof.Owner(closure);
                proof.Owner(handler);
                proof.Method(handler.GetConstructors(Local).Single());
                proof.Method(invoke);
                proof.Method(handler.GetMethod("BeginInvoke",Local));
                proof.Method(handler.GetMethod("EndInvoke",Local));
                proof.Body(m,incoming);
                proof.Body(ctor,null);
                proof.Body(lambda,null);
                proof.Body(marker,null);
                proof.Body(owner.TypeInitializer,null);
                writer.Flush();
                return BitConverter.ToString(hash.ComputeHash(stream.ToArray())).Replace("-","");
            }
        }
    }

    // A deliberately small IL reader. Unsupported operands, exception regions and
    // ambiguous metadata fail closed. Operands come from the loaded module, not a
    // replacement file on disk. Member tokens are compared by resolved signature.
    internal sealed class MethodProof
    {
        readonly BinaryWriter w;
        readonly Module home;
        static readonly Dictionary<short,OpCode> Opcodes=typeof(OpCodes).GetFields(BindingFlags.Public|BindingFlags.Static)
            .Where(f=>f.FieldType==typeof(OpCode)).Select(f=>(OpCode)f.GetValue(null))
            .GroupBy(o=>o.Value).ToDictionary(g=>g.Key,g=>g.First());

        readonly bool unityHelper;
        internal MethodProof(BinaryWriter writer,Module module,bool getterOnly=false){
            w=writer;home=module;unityHelper=getterOnly;
        }
        static void Require(bool ok){if(!ok)throw new NotSupportedException();}
        internal void Owner(Type t)
        {
            Require(t.Module==home);
            TypeId(t);
            TypeId(t.BaseType);
            w.Write((int)t.Attributes);
        }
        void TypeId(Type t)
        {
            Require(t!=null && !t.IsPointer && !t.IsByRef && !t.ContainsGenericParameters);
            if(t.IsArray){
                Require(t==t.GetElementType().MakeArrayType());
                w.Write("[]");TypeId(t.GetElementType());return;
            }
            var def=t.IsGenericType?t.GetGenericTypeDefinition():t;
            // The adaptive gate checks the runtime module IDs before this proof.
            w.Write(def.Module==home?"local":def.Module==typeof(object).Module?"core":
                    def.Module==typeof(Enumerable).Module?"linq":def.Module.ModuleVersionId.ToString("D"));
            w.Write(def.FullName);
            var args=t.GetGenericArguments();
            w.Write(args.Length);
            foreach(var arg in args)TypeId(arg);
        }
        void Parameter(ParameterInfo p)
        {
            Require(p.GetOptionalCustomModifiers().Length==0 && p.GetRequiredCustomModifiers().Length==0);
            // Only the separately reviewed OdinHorse signature can use ref bool.
            if(unityHelper && p.ParameterType==typeof(bool).MakeByRefType()){
                w.Write("byref");
                TypeId(typeof(bool));
            }else TypeId(p.ParameterType);
            w.Write((int)p.Attributes);
        }
        void Field(FieldInfo f)
        {
            Require(f.Module==home && f.GetCustomAttributesData().Count==0 &&
                    f.GetOptionalCustomModifiers().Length==0 && f.GetRequiredCustomModifiers().Length==0);
            TypeId(f.DeclaringType);w.Write(f.Name);TypeId(f.FieldType);w.Write((int)f.Attributes);
        }
        internal void Method(MethodBase m)
        {
            Require(!m.ContainsGenericParameters);
            TypeId(m.DeclaringType);w.Write(m.Name);w.Write((int)m.CallingConvention);
            w.Write(m.IsStatic);
            if(m.Module==home){
                var attributes=m.GetCustomAttributesData();
                if(unityHelper){
                    Require(attributes.Count<=2);
                    w.Write(attributes.Count);
                    foreach(var attr in attributes){
                        Require(attr.NamedArguments.Count==0);
                        if(attr.AttributeType==typeof(ExtensionAttribute)){
                            Require(attr.ConstructorArguments.Count==0);
                            w.Write("extension");
                        }else{
                            // Some merged DLLs qualify compiler metadata with a
                            // build GUID. Only that prefix can vary.
                            var name=attr.AttributeType.Name;
                            if(name.Length>38 && name[0]=='<' && name[37]=='>' &&
                               Guid.TryParseExact(name.Substring(1,36),"D",out var unique) && unique!=Guid.Empty){
                                name=name.Substring(38);
                                w.Write("merged");
                            }
                            Require(attr.AttributeType.Module==home &&
                                attr.AttributeType.Namespace=="System.Runtime.CompilerServices" &&
                                attr.AttributeType.BaseType==typeof(Attribute) && attr.AttributeType.IsSealed &&
                                name=="NullableContextAttribute" &&
                                attr.ConstructorArguments.Count==1 &&
                                attr.ConstructorArguments[0].ArgumentType==typeof(byte));
                            w.Write("nullable");
                            w.Write((byte)attr.ConstructorArguments[0].Value);
                        }
                    }
                }else Require(attributes.Count==0);
                w.Write((int)m.Attributes);w.Write((int)m.GetMethodImplementationFlags());
            }
            var args=m.IsGenericMethod?m.GetGenericArguments():Type.EmptyTypes;
            w.Write(args.Length);
            foreach(var arg in args)TypeId(arg);
            if(m is MethodInfo fn){w.Write(true);Parameter(fn.ReturnParameter);}
            else w.Write(false);
            var pars=m.GetParameters();
            w.Write(pars.Length);
            foreach(var p in pars)Parameter(p);
        }
        static bool SameCode(OpCode raw,OpCode code)
            =>raw==code || (raw.OperandType==OperandType.ShortInlineBrTarget &&
               code.OperandType==OperandType.InlineBrTarget && raw.Name==code.Name+".s");

        internal void Body(MethodBase m,List<CodeInstruction> input)
        {
            Require(m.Module==home);
            Method(m);
            var body=m.GetMethodBody();
            Require(body!=null && body.ExceptionHandlingClauses.Count==0);
            w.Write(body.InitLocals);w.Write(body.MaxStackSize);w.Write(body.LocalVariables.Count);
            foreach(var local in body.LocalVariables){
                w.Write(local.LocalIndex);w.Write(local.IsPinned);TypeId(local.LocalType);
            }
            var offsets=new Dictionary<int,int>();
            var targets=new List<int>();
            var labels=new Dictionary<Label,int>();
            var jumps=new List<Label>();
            if(input!=null){
                for(int i=0;i<input.Count;i++){
                    Require(input[i].blocks.Count==0);
                    foreach(var label in input[i].labels)labels.Add(label,i);
                }
            }
            var bytes=body.GetILAsByteArray();
            Require(bytes!=null && bytes.Length>0 && bytes.Length<=1024);
            using(var reader=new BinaryReader(new MemoryStream(bytes,false))){
                while(reader.BaseStream.Position<bytes.Length){
                    int index=offsets.Count;
                    offsets.Add((int)reader.BaseStream.Position,index);
                    byte first=reader.ReadByte();
                    var op=Opcodes[first==0xfe?unchecked((short)(0xfe00|reader.ReadByte())):(short)first];
                    w.Write(op.Value);
                    var code=input==null?null:input[index];
                    Require(code==null || SameCode(op,code.opcode));
                    object operand=code?.operand;
                    switch(op.OperandType){
                    case OperandType.InlineNone:Require(operand==null);break;
                    case OperandType.InlineField:
                        var field=home.ResolveField(reader.ReadInt32());
                        Require(input==null || field.Equals(operand));
                        Field(field);break;
                    case OperandType.InlineMethod:
                        var method=home.ResolveMethod(reader.ReadInt32());
                        Require(input==null || method.Equals(operand));
                        Require(EpicProof.Clean(method) ||
                                EpicProof.StartupLookup(m,index,method,Harmony.GetPatchInfo(method)));
                        if(method.IsGenericMethod)
                            Require(EpicProof.Clean(((MethodInfo)method).GetGenericMethodDefinition()));
                        Method(method);break;
                    case OperandType.InlineString:
                        var text=home.ResolveString(reader.ReadInt32());
                        Require(input==null || text.Equals(operand));
                        w.Write(text);break;
                    case OperandType.InlineTok:
                        var type=home.ResolveType(reader.ReadInt32());
                        Require(input==null || type.Equals(operand));
                        TypeId(type);break;
                    case OperandType.InlineR:
                        long bits=reader.ReadInt64();
                        Require(input==null || (operand is double d && BitConverter.DoubleToInt64Bits(d)==bits));
                        w.Write(bits);break;
                    case OperandType.ShortInlineR:
                        int single=reader.ReadInt32();
                        Require(input==null || (operand is float f && BitConverter.ToInt32(BitConverter.GetBytes(f),0)==single));
                        w.Write(single);break;
                    case OperandType.ShortInlineBrTarget:
                    case OperandType.InlineBrTarget:
                        int delta=op.OperandType==OperandType.ShortInlineBrTarget?reader.ReadSByte():reader.ReadInt32();
                        targets.Add(checked((int)reader.BaseStream.Position+delta));
                        if(input!=null)jumps.Add((Label)operand);
                        break;
                    default:throw new NotSupportedException();
                    }
                }
            }
            Require(input==null || (input.Count==offsets.Count && labels.Count==jumps.Distinct().Count()));
            w.Write(offsets.Count);w.Write(targets.Count);
            for(int i=0;i<targets.Count;i++){
                int destination=offsets[targets[i]];
                Require(input==null || labels[jumps[i]]==destination);
                w.Write(destination);
            }
        }
    }
}

// Boundary checks only. Retain metadata about this installation, never a handler,
// character, delegate array or Epic Loot component. All Unity work is on Plugin's thread.
namespace OathforgePerformance
{
    internal sealed class EpicRecheck
    {
        internal enum Result { Idle, Healthy, Gone, Shared, Withdrawn, Unconfirmed }
        [ThreadStatic] static EpicRecheck installing;
        // Each optimization tracks only its own registration. A conflict on one
        // method cannot switch off any other integration.
        static readonly HarmonyLib.Patch[] blockedTickets=new HarmonyLib.Patch[4];
        readonly MethodInfo Edit;
        readonly string pluginId;
        readonly int slot;
        static int Slot(string helper)
        {
            switch(helper){
                case nameof(PackWork.Handlers):return 0;
                case nameof(PackWork.SlotKeys):return 1;
                case nameof(PackWork.Focus):return 2;
                case nameof(PackWork.Horse):return 3;
                default:throw new ArgumentException("Unknown helper");
            }
        }
        internal EpicRecheck():this(EpicProof.Id,nameof(PackWork.Handlers)){}
        internal EpicRecheck(string id,string name){
            slot=Slot(name);
            pluginId=id;
            Edit=typeof(PackWork).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.DeclaredOnly);
        }
        // A later generation can occur on another thread. Publish one immutable
        // record per successfully bound helper. No Unity objects, delegates from
        // game state, or instance comparisons are needed off the main thread.
        sealed class Grant
        {
            internal readonly MethodInfo Target;
            internal readonly HarmonyLib.Patch Ticket;
            internal readonly MethodBase[] Dependencies;
            internal Grant(MethodInfo target,HarmonyLib.Patch ticket,MethodBase[] dependencies)
            {
                Target=target;Ticket=ticket;
                Dependencies=(MethodBase[])dependencies.Clone();
            }
        }
        static readonly Grant[] bound=new Grant[4];
        Grant grant;
        void Release()
        {
            if(grant==null)return;
            System.Threading.Interlocked.CompareExchange(ref bound[slot],null,grant);
            grant=null;
        }
        void Retire()
        {
            if(ticket!=null)System.Threading.Volatile.Write(ref blockedTickets[slot],ticket);
            Release();
        }
        static bool Accept(int index,MethodInfo method,MethodBase[] methods)
        {
            if(Blocked(index,method))return false;
            foreach(var entry in methods)if(!EpicProof.Clean(entry))return false;
            var watch=installing;
            if(watch!=null && watch.target==method){
                if(watch.slot!=index || !watch.Track())return false;
                if(watch.dependencies!=null)return watch.dependencies.SequenceEqual(methods);
                watch.dependencies=(MethodBase[])methods.Clone();
                return true;
            }
            var permit=System.Threading.Volatile.Read(ref bound[index]);
            if(permit==null || permit.Target!=method || !permit.Dependencies.SequenceEqual(methods))return false;
            var info=Harmony.GetPatchInfo(method);
            return PackGuard.Exclusive(info,permit.Ticket.PatchMethod) &&
                   ReferenceEquals(permit.Ticket,info.Transpilers[0]) &&
                   ReferenceEquals(permit,System.Threading.Volatile.Read(ref bound[index]));
        }
        static bool Blocked(int index,MethodInfo method)
        {
            var blocked=System.Threading.Volatile.Read(ref blockedTickets[index]);
            if(blocked==null)return false;
            var p=Harmony.GetPatchInfo(method);
            if(p!=null)foreach(var t in p.Transpilers)if(ReferenceEquals(t,blocked))return true;
            return false;
        }
        internal static bool Record(MethodInfo method,string name,MethodBase[] methods)
        {
            var index=Slot(name);
            return index!=0 && method!=null && methods!=null && methods.Length>=2 && Accept(index,method,methods);
        }
        internal static void Observe(MethodBase method,string helper)
        {
            var watch=installing;
            if(watch!=null && watch.target==method && watch.Edit?.Name==helper)
                watch.Track();
        }
        internal bool Track()
        {
            if(!ReferenceEquals(installing,this) || target==null)return false;
            var p=Harmony.GetPatchInfo(target);
            if(!PackGuard.Exclusive(p,Edit))return false;
            if(ticket!=null && !ReferenceEquals(ticket,p.Transpilers[0]))return false;
            ticket=p.Transpilers[0];
            return true;
        }
        MethodInfo target;
        MethodBase[] dependencies;
        HarmonyLib.Patch ticket;
        Type plugin;
        System.Version version;
        Harmony harmony;
        int thread;
        bool listening,dirty,checking,uncertain;
        internal bool Pending {get;private set;}
        internal int Verified {get;private set;}
        internal int Declined {get;private set;}

        // Called after version, module and instruction guards on every regeneration.
        // Inspect only methods actually bypassed or directly invoked by this fold.
        internal static bool Capture(MethodInfo method,List<CodeInstruction> code,MethodInfo invoke)
        {
            if(method==null || code.Count!=55 || !(code[0].operand is ConstructorInfo closure) ||
               !(code[37].operand is MethodInfo lambda) || !(code[38].operand is ConstructorInfo combine) ||
               !(code[39].operand is MethodInfo aggregate) || !aggregate.IsGenericMethod || invoke==null)
                return false;
            var methods=new MethodBase[]{closure,lambda,combine,aggregate,aggregate.GetGenericMethodDefinition(),invoke};
            return Accept(0,method,methods);
        }

        internal void Begin(MethodInfo wrapper,Type type,System.Version actual,Harmony owner)
        {
            if(installing!=null || target!=null || wrapper==null || type==null || actual==null ||
               System.Threading.Volatile.Read(ref bound[slot])!=null)
                throw new NotSupportedException("handler review unavailable");
            thread=System.Threading.Thread.CurrentThread.ManagedThreadId;
            target=wrapper; plugin=type; version=actual; harmony=owner;
            installing=this;
        }
        internal bool Bind()
        {
            if(dependencies==null || !Track())return false;
            // The reviewed HarmonyX returns the same Patch objects, even though
            // GetPatchInfo creates fresh read-only collections. Require that contract.
            if(Identity()!=Result.Healthy || grant!=null)return false;
            var proposed=new Grant(target,ticket,dependencies);
            if(System.Threading.Interlocked.CompareExchange(ref bound[slot],proposed,null)!=null)return false;
            grant=proposed;
            return true;
        }
        internal void Finish(bool installed)
        {
            if(ReferenceEquals(installing,this))installing=null;
            if(!installed || grant==null){
                if(ticket==null){Stop();return;}
                dirty=true;
                Retire();
            }
            Queue();
        }
        internal void Subscribe()
        {
            listening=true;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded+=Loaded;
        }
        void Loaded(UnityEngine.SceneManagement.Scene scene,UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if(mode==UnityEngine.SceneManagement.LoadSceneMode.Single)Queue();
        }
        internal void Queue(){if(target!=null)Pending=true;}

        // Compare by object identity as well as owner and method. Never remove a
        // later installation with matching text. Never rebuild another owner's hooks.
        Result Identity()
        {
            var p=Harmony.GetPatchInfo(target);
            if(p!=null)foreach(var item in p.Transpilers){
                if(!ReferenceEquals(item,ticket))continue;
                if(item.owner!=Plugin.Id || item.PatchMethod!=Edit)return Result.Gone;
                return PackGuard.Exclusive(p,Edit)?Result.Healthy:Result.Shared;
            }
            return Result.Gone;
        }
        bool Registered()
        {
            return BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(pluginId,out var info) &&
                   info!=null && info.Metadata.GUID==pluginId && info.Metadata.Version==version &&
                   info.Instance!=null && info.Instance.GetType()==plugin && plugin.Module==target.Module;
        }
        internal Result Tick()
        {
            var result=Review(Registered,(wrapper,edit)=>harmony.Unpatch(wrapper,edit));
            if(result==Result.Healthy)Verified++;
            else if(result!=Result.Idle)Declined++;
            return result;
        }

        // Detour work is never done in a transpiler, scene callback, or worker.
        // A failed removal retries only at another boundary and only for this ticket.
        internal Result Review(Func<bool> registered,Action<MethodInfo,MethodInfo> remove)
        {
            if(!Pending || checking || thread!=System.Threading.Thread.CurrentThread.ManagedThreadId)
                return Result.Idle;
            checking=true;
            Pending=false;
            try{
                var state=Identity();
                if(state==Result.Gone)return Complete(uncertain?Result.Unconfirmed:Result.Gone);
                if(state==Result.Shared){
                    dirty=true;Retire();
                    return Result.Shared;
                }
                if(!dirty){
                    try{
                        dirty=!registered();
                        foreach(var method in dependencies)if(!EpicProof.Clean(method)){dirty=true;break;}
                    }catch(Exception){dirty=true;}
                }
                if(!dirty)return Result.Healthy;
                Retire();
                state=Identity();
                if(state==Result.Gone)return Complete(Result.Gone);
                if(state!=Result.Healthy)return Result.Shared;
                uncertain=true;
                remove(target,Edit);
                if(Identity()!=Result.Gone)return Result.Unconfirmed;
                uncertain=false;
                return Complete(Result.Withdrawn);
            }catch(Exception){
                dirty=true;Retire();
                return Result.Unconfirmed;
            }finally{checking=false;}
        }
        Result Complete(Result result){Stop();return result;}
        internal void Stop()
        {
            Release();
            if(listening){
                try{UnityEngine.SceneManagement.SceneManager.sceneLoaded-=Loaded;listening=false;}
                catch(Exception){/* Keep the callback inert. Retry on teardown. */}
            }
            if(ReferenceEquals(installing,this))installing=null;
            if(ticket!=null)System.Threading.Interlocked.CompareExchange(ref blockedTickets[slot],null,ticket);
            Pending=false;target=null;ticket=null;dependencies=null;
            plugin=null;version=null;harmony=null;dirty=false;uncertain=false;
        }
    }
}
