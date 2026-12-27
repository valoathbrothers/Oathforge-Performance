using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Diagnostics;
using System.IO;
using System.Linq;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using OathforgePerformance;

// Read synthetic dictionary data only. Never open a profile, run a mod
// entry point, install a hook or initialize a game scene.
static class ObjectChecks
{
    static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
            foreach(string d in args.Take(2)){
                var file=Path.Combine(d,new AssemblyName(e.Name).Name+".dll");
                if(File.Exists(file))return Assembly.LoadFrom(file);
            }
            return null;
        };
        Inspect();
        Bench();
        return 0;
    }
    static int passed;
    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException(why);
        ++passed;
    }
    static void Inspect()
    {
        ObjectReads.Installed=0;
        Check(typeof(ZDOID).Module.ModuleVersionId==new Guid("b3cf4adf-0876-4019-8324-77f50fd4f5af"),"game identity");
        Check(typeof(BinarySearchDictionary<int,int>).Module.ModuleVersionId==new Guid("a12c5259-df2c-44c7-a06f-8aba1b23683b"),"utility identity");
        Check(typeof(Harmony).Module.ModuleVersionId==new Guid("474744d6-5d8e-460f-a08c-d5fd82b5d65f"),"Harmony identity");
        var id=new ZDOID(0,1);
        var row=new BinarySearchDictionary<int,int>();
        row.Add(7,108);
        store=new Dictionary<ZDOID,BinarySearchDictionary<int,int>>{{id,row}};
        var plan=Prepare();
        int value=plan.Bit(Target(typeof(int),false)), output=plan.Bit(Target(typeof(int),true));
        int other=plan.Bit(Target(typeof(float),false));
        var own=typeof(ZDOHelper).GetMethod("GetValueOrDefault");
        var getter=own.MakeGenericMethod(typeof(int));
        Check(value!=0 && output!=0 && other!=0 && value!=output,"separate accessors");
        current=(ReadValue)Rewrite(false);
        var read=(ReadOutput)Rewrite(true);
        Check(current(id,7,-5)==108 && read(id,7,out var v) && v==108 && originalCalls==0,"active results");
        Check(current(id,8,-5)==-5 && !read(id,8,out var d) && d==0,"absent key");
        Check(current(default,7,-4)==-4 && !read(default,7,out var r) && r==0,"missing object");
        plan.Observe(typeof(string).GetMethod("ToString",Type.EmptyTypes),m=>false);
        plan.Observe(getter,m=>true);
        Check(current(id,7,0)==108 && originalCalls==0,"unrelated and inspection-only activity");
        var patches=new[]{new Patch(getter,0,"example",400,Array.Empty<string>(),Array.Empty<string>(),false,false,null)};
        Check(ObjectReads.Unowned(null) && ObjectReads.Unowned(new PatchInfo()),"clean metadata");
        foreach(var owners in new[]{new PatchInfo{prefixes=patches},new PatchInfo{postfixes=patches},
            new PatchInfo{transpilers=patches},new PatchInfo{finalizers=patches},new PatchInfo{ilmanipulators=patches},
            new PatchInfo{postfixes=null}})
            Check(!ObjectReads.Unowned(owners),"reject changed or invalid owner shape");
        plan.Observe(getter,m=>ObjectReads.Unowned(new PatchInfo{prefixes=patches}));
        Check((plan.Active&value)==0 && (plan.Active&output)!=0 && (plan.Active&other)!=0,"closed owner only");
        Check(current(id,7,0)==108 && read(id,7,out _) && originalCalls==1,"original helper invoked once");
        plan.Observe(getter,m=>true);plan.Enable(4095);
        Check((plan.Active&value)==0,"do not resurrect retired grant");
        plan.Review(plan.Active,m=>m!=own);
        Check((plan.Active&other)==0 && (plan.Active&output)!=0,"open owner at boundary");
        plan.Review(plan.Active,m=>m==typeof(ZDOID).GetMethod("GetHashCode",Type.EmptyTypes)?throw new Exception():true);
        Check(plan.Active==0 && read(id,7,out _) && originalCalls==2,"shared dependency failure");
        plan=Prepare();
        Check(plan.Active==4095,"new complete proof can activate again");
        ObjectReads.Suspend();
        Check(plan.Active==0,"paused writes through original route");
        plan.Observe(getter,m=>false);
        ObjectReads.Resume();
        Check((plan.Active&value)==0 && (plan.Active&output)!=0,"change while observer paused");
        plan=Prepare();
        var same=new List<CodeInstruction>();
        Check(ReferenceEquals(same,ObjectReads.Replace(same,null,Target(typeof(int),false))) &&
            (plan.Active&value)==0 && (plan.Active&output)!=0,"late rebuild keeps original stream and retires only its bit");
        ObjectReads.Stop();
        Check(plan.Active==0 && current(id,7,0)==108 && originalCalls==3,"disabled routes still call the original");
    }

    delegate int ReadValue(ZDOID id,int key,int fallback);
    delegate bool ReadOutput(ZDOID id,int key,out int result);
    static ReadValue current;
    static int originalCalls;
    static int OriginalValue(Dictionary<ZDOID,BinarySearchDictionary<int,int>> data,ZDOID id,int key,int fallback)
    {
        originalCalls++;
        return ZDOHelper.GetValueOrDefault(data,id,key,fallback);
    }
    static bool OriginalOutput(Dictionary<ZDOID,BinarySearchDictionary<int,int>> data,ZDOID id,int key,out int result)
    {
        originalCalls++;
        return ZDOHelper.GetValue(data,id,key,out result);
    }
    static MethodInfo Target(Type type,bool output)
    {
        string name=type==typeof(int)?"GetInt":type==typeof(float)?"GetFloat":type==typeof(long)?"GetLong":
            type==typeof(string)?"GetString":type==typeof(UnityEngine.Vector3)?"GetVec3":"GetQuaternion";
        return typeof(ZDOExtraData).GetMethod(name,new[]{typeof(ZDOID),typeof(int),output?type.MakeByRefType():type});
    }
    static ObjectReads.Plan Prepare()
    {
        var p=new ObjectReads.Plan();
        var z=typeof(ZDOID);
        const BindingFlags all=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance|BindingFlags.DeclaredOnly;
        var common=new[]{z.GetMethod("GetHashCode",Type.EmptyTypes),z.GetMethod("Equals",new[]{z}),
            z.GetMethod("GetUserID",all,null,new[]{typeof(ushort)},null),
            z.GetProperty("UserKey",all).GetGetMethod(true),z.GetProperty("ID",all).GetGetMethod(true)};
        foreach(var type in new[]{typeof(int),typeof(float),typeof(long),typeof(string),typeof(UnityEngine.Vector3),typeof(UnityEngine.Quaternion)})
        foreach(bool output in new[]{false,true}){
            var method=Target(type,output);
            var helper=typeof(ZDOHelper).GetMethod(output?"GetValue":"GetValueOrDefault").MakeGenericMethod(type);
            var row=typeof(BinarySearchDictionary<,>).MakeGenericType(typeof(int),type);
            var lookup=row.GetMethod(output?"TryGetValue":"GetValueOrDefault",
                new[]{typeof(int),output?type.MakeByRefType():type});
            Check(method!=null && helper!=null && lookup!=null,"fixture method");
            p.Add(method,helper,lookup,common);
        }
        ObjectReads.Start(p);
        ObjectReads.Enable(4095);
        ObjectReads.Boundary();
        Check(p.Active==4095,"clean owner list");
        return p;
    }

    // Compile the exact emitted branch in a detached method, substituting the
    // local dictionary field and a counted forwarding call at the two edges.
    // Never touch the game's data stores or install an actual Harmony patch.
    static Delegate Rewrite(bool output)
    {
        const BindingFlags f=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        var target=Target(typeof(int),output);
        var fn=typeof(ZDOHelper).GetMethod(output?"GetValue":"GetValueOrDefault").MakeGenericMethod(typeof(int));
        var data=typeof(ZDOExtraData).GetFields(f).First(x=>x.FieldType==store.GetType());
        var body=new[]{new CodeInstruction(OpCodes.Ldsfld,data),new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldarg_1),new CodeInstruction(OpCodes.Ldarg_2),
            new CodeInstruction(OpCodes.Call,fn),new CodeInstruction(OpCodes.Ret)};
        var dynamic=new DynamicMethod("Read",target.ReturnType,target.GetParameters().Select(x=>x.ParameterType).ToArray(),typeof(ObjectChecks),true);
        var il=dynamic.GetILGenerator();
        ObjectReads.Pending=target;
        var code=ObjectReads.Replace(body,il,target).ToList();
        Check(ObjectReads.Applied && code.Count==14 && fn.Equals(code[12].operand),"preserve fallback call");
        code[0].operand=typeof(ObjectChecks).GetField(nameof(store),f);
        code[12].operand=typeof(ObjectChecks).GetMethod(output?nameof(OriginalOutput):nameof(OriginalValue),f);
        foreach(var x in code){
            foreach(var label in x.labels)il.MarkLabel(label);
            if(x.operand==null)il.Emit(x.opcode);
            else if(x.operand is Label branch)il.Emit(x.opcode,branch);
            else if(x.operand is FieldInfo field)il.Emit(x.opcode,field);
            else if(x.operand is MethodInfo method)il.Emit(x.opcode,method);
            else if(x.operand is int bit)il.Emit(x.opcode,bit);
            else throw new Exception("operand");
        }
        return dynamic.CreateDelegate(output?typeof(ReadOutput):typeof(ReadValue));
    }
    static Dictionary<ZDOID,BinarySearchDictionary<int,int>> store;
    static ZDOID[] ids;
    static MethodInfo open,closed;
    static bool priorEnabled=true;
    static ReadValue normal,prior;
    static int Normal(int i)=>normal(ids[i&1023],i&7,-1);
    static int Fast(int i)=>prior(ids[i&1023],i&7,-1);
    static int Candidate(int i)=>current(ids[i&1023],i&7,-1);
    static int Checked(int i)=>PatchManager.GetPatchInfo(open)==null && PatchManager.GetPatchInfo(closed)==null?Fast(i):Normal(i);
    static ReadValue Baseline(bool optimized)
    {
        const BindingFlags f=BindingFlags.Static|BindingFlags.NonPublic;
        var method=new DynamicMethod("Baseline",typeof(int),new[]{typeof(ZDOID),typeof(int),typeof(int)},typeof(ObjectChecks),true);
        var g=method.GetILGenerator();
        g.Emit(OpCodes.Ldsfld,typeof(ObjectChecks).GetField(nameof(store),f));
        g.Emit(OpCodes.Ldarg_0);g.Emit(OpCodes.Ldarg_1);g.Emit(OpCodes.Ldarg_2);
        if(optimized){
            var fallback=g.DefineLabel();
            g.Emit(OpCodes.Ldsfld,typeof(ObjectChecks).GetField(nameof(priorEnabled),f));
            g.Emit(OpCodes.Brfalse,fallback);
            g.Emit(OpCodes.Call,typeof(ObjectReads).GetMethod(nameof(ObjectReads.Value),f).MakeGenericMethod(typeof(int)));
            g.Emit(OpCodes.Ret);
            g.MarkLabel(fallback);
        }
        g.Emit(OpCodes.Call,closed);
        g.Emit(OpCodes.Ret);
        return (ReadValue)method.CreateDelegate(typeof(ReadValue));
    }
    static void Bench()
    {
        open=typeof(ZDOHelper).GetMethod("GetValueOrDefault");
        closed=open.MakeGenericMethod(typeof(int));
        normal=Baseline(false);prior=Baseline(true);
        Check(priorEnabled,"earlier optimization on");
        const int N=65536, Rounds=9;
        ids=new ZDOID[1024];
        store=new Dictionary<ZDOID,BinarySearchDictionary<int,int>>();
        for(int i=0;i<ids.Length;i++){
            ids[i]=new ZDOID(0,(uint)(i+1));
            var row=new BinarySearchDictionary<int,int>();
            for(int j=0;j<8;j++)row.Add(j,i+j);
            store.Add(ids[i],row);
        }
        Prepare();
        current=(ReadValue)Rewrite(false);
        var cases=new Func<int,int>[]{Normal,Fast,Checked,Candidate};
        long expected=0;
        for(int i=0;i<N;i++)expected+=Normal(i);
        var samples=cases.Select(x=>new double[Rounds]).ToArray();
        for(int trial=-2;trial<Rounds;trial++)for(int step=0;step<cases.Length;step++){
            int k=(step+trial+cases.Length)%cases.Length;
            var item=cases[k];
            long sum=0;
            long start=Stopwatch.GetTimestamp();
            for(int i=0;i<N;i++)sum+=item(i);
            long elapsed=Stopwatch.GetTimestamp()-start;
            Check(sum==expected,"read mismatch");
            if(trial>=0)samples[k][trial]=(double)elapsed*1e9/Stopwatch.Frequency/N;
        }
        System.Console.WriteLine("{0} object reads: {1} assertions; {2} rotated samples of {3} calls.",
            Type.GetType("Mono.Runtime")!=null?"Mono":".NET",passed,Rounds,N);
        for(int k=0;k<cases.Length;k++){
            Array.Sort(samples[k]);
            System.Console.WriteLine("{0} median {1:F1} ns/read",cases[k].Method.Name,samples[k][Rounds/2]);
        }
        var boundaries=new double[Rounds];
        for(int n=0;n<Rounds;n++){
            long t=Stopwatch.GetTimestamp();
            for(int j=0;j<2048;j++)ObjectReads.Boundary();
            boundaries[n]=(Stopwatch.GetTimestamp()-t)*1e6/Stopwatch.Frequency/2048;
        }
        Array.Sort(boundaries);
        System.Console.WriteLine("Full active boundary median {0:F2} us/check",boundaries[Rounds/2]);
        ObjectReads.Stop();
    }
}
