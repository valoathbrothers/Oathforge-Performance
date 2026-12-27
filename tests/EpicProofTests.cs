// Only inspect trusted inputs. No Epic Loot type is initialized and no game,
// plugin or generated fixture method is executed by these checks.
using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Linq;
using System.Collections.Generic;
using BepInEx;
using HarmonyLib;
using OathforgePerformance;
using VersionNumber=System.Version;
static class EpicProofTests
{
    static int assertions;
    const BindingFlags Local=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly;
    static void Assert(bool ok,string message)
    {
        ++assertions;
        if(!ok)throw new Exception(message);
    }
    static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve+=(sender,ctx)=>{
            var full=new AssemblyName(ctx.Name).Name+".dll";
            foreach(var dir in args.Take(2)){
                var dll=Path.Combine(dir,full);
                if(File.Exists(dll))return Assembly.LoadFrom(dll);
            }
            return null;
        };
        try{Check(args[1],args[2]);return 0;}
        catch(Exception e){System.Console.Error.WriteLine(e);return 1;}
    }
    static List<CodeInstruction> Read(MethodBase method,Mono.Cecil.MethodDefinition definition)
    {
        const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        var il=new DynamicMethod("inspect",typeof(void),Type.EmptyTypes).GetILGenerator();
        var loader=typeof(PatchProcessor).Assembly.GetType("HarmonyLib.Internal.Patching.ILManipulator",true);
        var reader=Activator.CreateInstance(loader,flags,null,new object[]{definition.Body,false},null);
        var get=loader.GetMethod("GetInstructions",flags,null,new[]{typeof(ILGenerator),typeof(MethodBase)},null);
        return (List<CodeInstruction>)get.Invoke(reader,new object[]{il,method});
    }
    static bool Same(MethodBase method,List<CodeInstruction> code)
    {
        try{
            using var w=new BinaryWriter(new MemoryStream());
            new MethodProof(w,method.Module).Body(method,code);
            return true;
        }catch(Exception){return false;}
    }
    static void Reject(MethodBase m,List<CodeInstruction> source,Action<List<CodeInstruction>> mutate,string why)
    {
        var test=source.Select(x=>new CodeInstruction(x)).ToList();
        mutate(test);
        var copy=test.Select(x=>x==null?null:new CodeInstruction(x)).ToArray();
        PackWork.Applied="stale";
        var result=PackWork.Handlers(test,m).ToList();
        Assert(PackWork.Applied==null && result.SequenceEqual(test),why+" did not fall back");
        for(int i=0;i<test.Count;i++){
            var a=copy[i];var b=test[i];
            Assert(a==null ? b==null : a.opcode==b.opcode && Equals(a.operand,b.operand) &&
                a.labels.SequenceEqual(b.labels) && a.blocks.SequenceEqual(b.blocks),why+" modified original");
        }
    }
    static Guid ModuleId(string folder,string file)
    {
        using var module=Mono.Cecil.ModuleDefinition.ReadModule(Path.Combine(folder,file));
        return module.Mvid;
    }
    static void Check(string managed,string path)
    {
        var known=new Guid("b26549c0-7263-4a94-8f6f-46f42be22440");
        var legacy=new Guid("56d9b7ee-ff22-4e70-83e5-f84c96a431ba");
        var core=ModuleId(managed,"mscorlib.dll");
        var linq=ModuleId(managed,"System.Core.dll");
        Assert(EpicProof.Runtime(core,linq),"unexpected managed runtime");
        Assert(EpicProof.Expected(EpicProof.ReviewedMono,core,linq),"reviewed Unity signature");
        Assert(!EpicProof.Expected(EpicProof.Reviewed,core,linq),"do not accept desktop flags as Unity");
        Assert(!EpicProof.Expected(EpicProof.ReviewedMono,Guid.NewGuid(),linq),"changed runtime");
        Assert(!EpicProof.Expected(EpicProof.ReviewedMono,core,Guid.NewGuid()),"changed LINQ");
        Assert(!EpicProof.Expected("",core,linq) && !EpicProof.Expected(null,core,linq),"missing proof");
        for(int i=0;i<64;i++){
            var chars=EpicProof.ReviewedMono.ToCharArray();chars[i]=chars[i]=='0'?'1':'0';
            Assert(!EpicProof.Expected(new string(chars),core,linq),"changed Unity signature");
        }
        Assert(!EpicProof.Runtime(Guid.NewGuid(),linq) && !EpicProof.Runtime(core,Guid.NewGuid()),"runtime mismatch");
        var updated=new VersionNumber("0.16.5");
        var id=EpicProof.Id;
        foreach(var guid in new[]{known,legacy,Guid.Empty})Assert(!EpicProof.Candidate(id,updated,guid),"pinned MVID cannot move");
        foreach(var text in new[]{"0.16","0.16.2","0.16.3","0.16.4","0.16.5.1","0.17.0","1.16.5"})
            Assert(!EpicProof.Candidate(id,new VersionNumber(text),Guid.NewGuid()),"unexpected candidate "+text);
        Assert(!EpicProof.Candidate("wrong",updated,Guid.NewGuid()) && !EpicProof.Candidate(id,null,Guid.NewGuid()),"metadata rejected");
        var assembly=Assembly.LoadFrom(path);
        var references=assembly.GetReferencedAssemblies();
        Assert(EpicProof.References(references),"declared collaborator versions");
        var harmony=references.Single(r=>r.Name=="0Harmony");
        Assert(!EpicProof.References(references.Concat(new[]{harmony}).ToArray()),"ambiguous collaborator");
        Assert(!EpicProof.References(references.Where(r=>r!=harmony).ToArray()),"missing collaborator");
        harmony.Version=new VersionNumber("2.9.1.0");
        Assert(!EpicProof.References(references),"changed collaborator");
        var owner=assembly.GetType("EpicLoot.AnimationSpeedManager",true);
        var wrapper=owner.GetMethod("wrapper",Local);
        using var source=Mono.Cecil.ModuleDefinition.ReadModule(path);
        Assert(wrapper.Module.ModuleVersionId==known && source.Mvid==known,"unrecognized reference assembly");
        var meta=source.GetType("EpicLoot.EpicLoot").CustomAttributes.Single(a=>a.AttributeType.FullName==typeof(BepInPlugin).FullName);
        Assert((string)meta.ConstructorArguments[0].Value==id && (string)meta.ConstructorArguments[2].Value=="0.16.4","reviewed metadata");
        var real=source.GetType(owner.FullName);
        var input=Read(wrapper,real.Methods.Single(fn=>fn.Name==wrapper.Name));
        Assert(EpicProof.Fingerprint(wrapper,null)==EpicProof.Fingerprint(wrapper,input),"live and Harmony signatures differ");
        Assert(EpicProof.Allowed(wrapper,input),"recognized real wrapper");
        Assert(!EpicProof.Adaptive(assembly.GetType("EpicLoot.EpicLoot"),id,updated,wrapper),"pinned build must not adapt");
        // Detached patch metadata only. The normal runtime requires the exact
        // registration before it is allowed to change even a recognized method.
        Assert(PackWork.Handlers(input,wrapper).SequenceEqual(input) && PackWork.Applied==null,"missing owner");
        var registry=typeof(Harmony).Assembly.GetType("HarmonyLib.Public.Patching.PatchManager",true);
        var state=(PatchInfo)registry.GetMethod("ToPatchInfo",Local).Invoke(null,new object[]{wrapper});
        var fold=typeof(PackWork).GetMethod(nameof(PackWork.Handlers),Local);
        var registration=typeof(PatchInfo).GetField("transpilers",Local);
        Assert(registration?.FieldType==typeof(Patch[]) && ((Patch[])registration.GetValue(state)).Length==0,"fixture registry");
        registration.SetValue(state,new[]{new Patch(fold,0,Plugin.Id,400,Array.Empty<string>(),Array.Empty<string>(),false,false,null)});
        Assert(PackWork.Handlers(input,wrapper).SequenceEqual(input) && PackWork.Applied==null,"untracked owner");
        var watch=new EpicRecheck();
        watch.Begin(wrapper,assembly.GetType("EpicLoot.EpicLoot",true),new VersionNumber(0,16,4),null);
        var rewritten=PackWork.Handlers(input,wrapper).ToList();
        var bound=watch.Bind();
        watch.Finish(bound);
        Assert(bound,"exact owner could not be registered");
        Assert(PackWork.Applied=="Handlers" && rewritten.Count==input.Count,"unmodified loop did not bind");
        for(int i=0;i<input.Count;i++){
            if(new[]{0,1,2,3,4,37,38}.Contains(i))Assert(rewritten[i].opcode==OpCodes.Nop,"wrong removed instruction");
            else if(i==36)Assert(rewritten[i].opcode==OpCodes.Ldarg_0,"wrong capture");
            else if(i==39)Assert(rewritten[i].opcode==OpCodes.Call && rewritten[i].operand is MethodInfo f &&
                 f.DeclaringType==typeof(PackWork) && f.Name=="Fold" && f.GetGenericArguments()[1]==typeof(Character),"wrong call");
            else Assert(ReferenceEquals(rewritten[i],input[i]),"unrelated instruction changed");
        }
        for(int i=0;i<input.Count;i++){
            int index=i;
            Reject(wrapper,input,b=>b[index].opcode=OpCodes.Nop,"opcode "+i);
            if(input[i].operand!=null)Reject(wrapper,input,b=>b[index].operand=null,"operand "+i);
        }
        Reject(wrapper,input,b=>b[15].operand=b[18].operand,"retargeted jump");
        Reject(wrapper,input,b=>b[8].operand=BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits((double)b[8].operand)+1),"one-bit constant");
        Reject(wrapper,input,b=>b[29].operand=b[28].operand,"field");
        Reject(wrapper,input,b=>b[37].operand=wrapper,"method");
        Reject(wrapper,input,b=>b[0].labels.Add(b[19].labels.Single()),"duplicate label");
        Reject(wrapper,input,b=>b[19].labels.Clear(),"missing jump label");
        Reject(wrapper,input,b=>b[8].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock)),"exception block");
        Reject(wrapper,input,b=>b[2]=null,"unreadable instruction");
        Reject(wrapper,input,b=>b.RemoveAt(42),"truncated body");
        Reject(wrapper,input,b=>b.Add(new CodeInstruction(OpCodes.Ret)),"extra instruction");
        Reject(null,input,b=>{},"missing original");
        Reject(owner.GetMethod("markerPatch",Local),input,b=>{},"wrong target");
        Assert(PackWork.Handlers(input,wrapper).Count()==input.Count && PackWork.Applied=="Handlers","bound rewrite lost");
        watch.Stop();
        Assert(PackWork.Handlers(input,wrapper).SequenceEqual(input) && PackWork.Applied==null,"abandoned rewrite");
        registration.SetValue(state,Array.Empty<Patch>());
        Assert(EpicProof.Clean(wrapper),"metadata cleanup");
        foreach(int site in new[]{0,37}){
            var method=(MethodBase)input[site].operand;
            var nested=real.NestedTypes.Single(t=>t.Name==method.DeclaringType.Name);
            var code=Read(method,nested.Methods.Single(m=>m.Name==method.Name));
            Assert(Same(method,code),"unmodified lambda or constructor rejected");
            for(int i=0;i<code.Count;i++){
                var changed=code.Select(x=>new CodeInstruction(x)).ToList();
                changed[i].opcode=OpCodes.Nop;
                Assert(!Same(method,changed),"changed closure body "+i);
            }
        }
        FactoryChecks();
        Ownership();
        System.Console.WriteLine("Epic Loot proof passed "+assertions+" checks.");
    }
    static void Ownership()
    {
        var method=typeof(PackWork).GetMethod("Handlers",Local);
        var other=typeof(EpicProofTests).GetMethod("FactoryChecks",Local);
        var empty=Array.Empty<Patch>();
        Patch Entry(MethodInfo fn,string owner)=>new Patch(fn,0,owner,400,Array.Empty<string>(),Array.Empty<string>(),false,false,null);
        var own=Entry(method,Plugin.Id);
        var foreign=Entry(other,"fixture");
        var ours=new[]{own};
        var extra=new[]{foreign};
        var core=new Guid("b614edc3-7372-4a61-a1d1-a1bf528f0724");
        var linq=new Guid("c12759fc-9eab-4b08-b9c1-12adb65af1ca");
        var only=new Patches(empty,empty,ours,empty,empty);
        var pinned=EpicProof.PinnedMono;
        var flag=MethodImplAttributes.NoInlining;
        Assert(!EpicProof.Expected(pinned,core,linq),"cannot accept pre-pinned code on first inspection");
        Assert(EpicProof.Pinned(pinned,core,linq,flag,only),"MonoMod target during own rewrite");
        foreach(var wrong in new Patches[]{null,new Patches(empty,empty,empty,empty,empty),
                new Patches(empty,empty,extra,empty,empty),new Patches(empty,empty,new[]{own,own},empty,empty),
                new Patches(extra,empty,ours,empty,empty),new Patches(empty,extra,ours,empty,empty),
                new Patches(empty,empty,ours,extra,empty),new Patches(empty,empty,ours,empty,extra)})
            Assert(!EpicProof.Pinned(pinned,core,linq,flag,wrong),"other or missing owner on pinned wrapper");
        Assert(!EpicProof.Pinned(pinned,Guid.NewGuid(),linq,flag,only) &&
               !EpicProof.Pinned(pinned,core,Guid.NewGuid(),flag,only),"changed runtime on pinned wrapper");
        Assert(!EpicProof.Pinned(pinned,core,linq,0,only) &&
               !EpicProof.Pinned(pinned,core,linq,flag|MethodImplAttributes.NoOptimization,only),"unexpected flags");
        for(int i=0;i<64;i++){
            var alt=pinned.ToCharArray();alt[i]=alt[i]=='0'?'1':'0';
            Assert(!EpicProof.Pinned(new string(alt),core,linq,flag,only),"different pinned method");
        }
        Assert(EpicProof.Owner(null),"first installation");
        Assert(EpicProof.Owner(new Patches(empty,empty,ours,empty,empty)),"own transpiler during generation");
        Assert(!EpicProof.Owner(new Patches(extra,empty,ours,empty,empty)),"foreign prefix");
        Assert(!EpicProof.Owner(new Patches(empty,extra,ours,empty,empty)),"foreign postfix");
        Assert(!EpicProof.Owner(new Patches(empty,empty,new[]{own,foreign},empty,empty)),"foreign transpiler");
        Assert(!EpicProof.Owner(new Patches(empty,empty,ours,extra,empty)),"foreign finalizer");
        Assert(!EpicProof.Owner(new Patches(empty,empty,ours,empty,extra)),"foreign IL manipulator");
        Assert(!EpicProof.Owner(new Patches(empty,empty,new[]{Entry(other,Plugin.Id)},empty,empty)),"impostor transpiler");
        Assert(!EpicProof.Owner(new Patches(empty,empty,new[]{Entry(method,"other")},empty,empty)),"wrong owner");
    }

    // These independent toy assemblies contain no third-party method bodies.
    // Shift field and method tokens, vary the version and leave the IL equivalent.
    static Type Factory(int build,string change="")
    {
        var name=new AssemblyName("Fixture"){Version=new VersionNumber(1,0,build,0)};
        var assembly=AssemblyBuilder.DefineDynamicAssembly(name,AssemblyBuilderAccess.Run);
        var module=assembly.DefineDynamicModule("Fixture");
        var t=module.DefineType("Fixture.Host",TypeAttributes.Public|TypeAttributes.Sealed);
        var attr=typeof(BepInPlugin).GetConstructor(new[]{typeof(string),typeof(string),typeof(string)});
        t.SetCustomAttribute(new CustomAttributeBuilder(attr,new object[]{change=="id"?"other":EpicProof.Id,
            change=="title"?"other":"Epic Loot",change=="metadata"?"0.16.05":"0.16."+build}));
        if(build>4){
            t.DefineField("Unrelated",typeof(bool),FieldAttributes.Public);
            t.DefineMethod("Unrelated",MethodAttributes.Public|MethodAttributes.Static,typeof(void),Type.EmptyTypes)
                .GetILGenerator().Emit(OpCodes.Ret);
        }
        var value=t.DefineField(change=="field"?"Other":"Value",typeof(double),FieldAttributes.Public);
        var init=t.DefineConstructor(MethodAttributes.Public,CallingConventions.Standard,Type.EmptyTypes);
        var g=init.GetILGenerator();
        g.Emit(OpCodes.Ldarg_0);
        g.Emit(OpCodes.Call,typeof(object).GetConstructor(Type.EmptyTypes));
        if(change=="ctor"){g.Emit(OpCodes.Ldarg_0);g.Emit(OpCodes.Ldc_R8,5d);g.Emit(OpCodes.Stfld,value);}
        g.Emit(OpCodes.Ret);
        var lambda=t.DefineMethod("Lambda",MethodAttributes.Public,typeof(double),new[]{typeof(double)});
        g=lambda.GetILGenerator();
        g.Emit(OpCodes.Ldarg_1);g.Emit(OpCodes.Ldarg_0);g.Emit(OpCodes.Ldfld,value);
        g.Emit(change=="lambda"?OpCodes.Sub:OpCodes.Add);g.Emit(OpCodes.Ret);
        var loop=t.DefineMethod("Loop",MethodAttributes.Public,typeof(double),new[]{typeof(double)});
        g=loop.GetILGenerator();
        g.DeclareLocal(change=="local"?typeof(int):typeof(bool));
        var first=g.DefineLabel();var second=g.DefineLabel();
        g.Emit(OpCodes.Br_S,change=="branch"?second:first);
        g.MarkLabel(first);g.Emit(OpCodes.Nop);g.MarkLabel(second);
        g.Emit(OpCodes.Ldarg_0);g.Emit(OpCodes.Ldarg_1);g.Emit(OpCodes.Call,lambda);
        g.Emit(OpCodes.Ldc_R8,change=="constant"?-2d:2d);
        g.Emit(change=="loop"?OpCodes.Div:OpCodes.Mul);g.Emit(OpCodes.Ret);
        return t.CreateType();
    }
    static byte[] Proof(Type type)
    {
        using var buffer=new MemoryStream();
        using var writer=new BinaryWriter(buffer);
        var proof=new MethodProof(writer,type.Module);
        proof.Owner(type);
        proof.Body(type.GetConstructor(Type.EmptyTypes),null);
        proof.Body(type.GetMethod("Loop"),null);
        proof.Body(type.GetMethod("Lambda"),null);
        writer.Flush();return buffer.ToArray();
    }
    static void FactoryChecks()
    {
        var first=Factory(4);
        var next=Factory(5);
        Assert(first.Module.ModuleVersionId!=next.Module.ModuleVersionId,"fixture MVID");
        Assert(first.GetMethod("Lambda").MetadataToken!=next.GetMethod("Lambda").MetadataToken &&
               first.GetField("Value").MetadataToken!=next.GetField("Value").MetadataToken,"fixture tokens");
        Assert(EpicProof.Declared(next)==new VersionNumber("0.16.5") &&
               EpicProof.Candidate(EpicProof.Id,EpicProof.Declared(next),next.Module.ModuleVersionId),"rebuild metadata");
        var reference=Proof(first);
        Assert(reference.SequenceEqual(Proof(next)),"equivalent recompiled methods rejected");
        foreach(string change in new[]{"field","ctor","lambda","local","branch","constant","loop"})
            Assert(!reference.SequenceEqual(Proof(Factory(5,change))),"missed "+change);
        foreach(string change in new[]{"id","title","metadata"})
            Assert(EpicProof.Declared(Factory(5,change))==null,"missed "+change);
        Assert(!EpicProof.Adaptive(next,EpicProof.Id,EpicProof.Declared(next),next.GetMethod("Loop")),"toy assembly must not be installed");
    }
}
