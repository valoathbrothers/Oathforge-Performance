using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using OathforgePerformance;

// Offline metadata and pure game string helper tests. No game scene, network,
// plugin entry point, prefab field initializer or live Harmony patch is run.
static class RailHashTests
{
    const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic;
    static readonly string[] Names={"ValheimVehicles_RailRelaySpire","ValheimVehicles_VehicleStation","ValheimVehicles_RailVehicle"};
    static int count;
    static void Check(bool ok,string label)
    {
        if(!ok)throw new InvalidOperationException(label);
        count++;
    }
    static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve+=(s,ctx)=>{
            string file=new AssemblyName(ctx.Name).Name+".dll";
            foreach(var path in args){
                string full=Path.Combine(path,file);
                if(File.Exists(full))return Assembly.LoadFrom(full);
            }
            return null;
        };
        Verify(args[2]);
        Bench();
        System.Console.WriteLine("PASS Rail checks="+count);
    }
    static List<CodeInstruction> Read(MethodInfo m,ILGenerator il)
    {
        var t=typeof(PatchProcessor).Assembly.GetType("HarmonyLib.Internal.Patching.ILManipulator",true);
        using var source=Mono.Cecil.ModuleDefinition.ReadModule(m.Module.FullyQualifiedName);
        var body=source.GetType(m.DeclaringType.FullName).Methods.Single(x=>x.Name==m.Name).Body;
        const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        var reader=Activator.CreateInstance(t,flags,null,new object[]{body,false},null);
        var get=t.GetMethod("GetInstructions",flags,null,new[]{typeof(ILGenerator),typeof(MethodBase)},null);
        return (List<CodeInstruction>)get.Invoke(reader,new object[]{il,m});
    }
    static void Set(string key,object value)=>typeof(RailHashes).GetField(key,Static).SetValue(null,value);
    static long Hits()=>(long)typeof(RailHashes).GetField("hits",Static).GetValue(null);
    static void Verify(string dir)
    {
        Set("owner","owner");
        Patch Hook(string name,string id="owner")=>(Patch)Activator.CreateInstance(typeof(Patch),new object[]{
            typeof(RailHashes).GetMethod(name,Static),0,id,Priority.Normal,Array.Empty<string>(),Array.Empty<string>(),false,false,""});
        var empty=Array.Empty<Patch>();
        var edit=new[]{Hook("Edit")};
        var enter=new[]{Hook("Begin")};
        var exit=new[]{Hook("End")};
        Check(RailHashes.Hooks(new Patches(empty,empty,edit,empty,empty),true),"known step");
        Check(RailHashes.Hooks(new Patches(enter,empty,empty,exit,empty),false),"known scope");
        Check(!RailHashes.Bound(new Patches(enter,empty,empty,exit,empty),false),"prior to binding");
        Set("beginTicket",enter[0]);Set("endTicket",exit[0]);Set("editTicket",edit[0]);
        Check(RailHashes.Bound(new Patches(enter,empty,empty,exit,empty),false),"bound scope");
        Check(RailHashes.Bound(new Patches(empty,empty,edit,empty,empty),true),"bound step");
        Check(!RailHashes.Bound(new Patches(enter,empty,empty,new[]{Hook("End")},empty),false),"replaced cleanup");
        Check(!RailHashes.Bound(new Patches(new[]{Hook("Begin")},empty,empty,exit,empty),false),"replaced entry");
        Check(!RailHashes.Bound(new Patches(empty,empty,new[]{Hook("Edit")},empty,empty),true),"replaced step");
        Check(!RailHashes.Hooks(new Patches(enter,empty,empty,empty,empty),false),"missing cleanup");
        Check(!RailHashes.Hooks(new Patches(enter,empty,empty,exit,edit),false),"extra owner");
        Check(!RailHashes.Hooks(new Patches(empty,empty,enter,empty,empty),true),"same owner, wrong method");
        Check(!RailHashes.Hooks(new Patches(empty,empty,new[]{Hook("Edit","other")},empty,empty),true),"other owner");
        var a=Assembly.LoadFrom(Path.Combine(dir,"ValheimVehicles.dll"));
        var root=Assembly.LoadFrom(Path.Combine(dir,"ValheimRAFT.dll"));
        Check(RaftReview.Modules(root,a,new System.Version(6,0,4)),"package");
        Check(!RailHashes.Review(root,out _,out _),"unknown module");
        Check(RailHashes.Review(a,out var scan,out var track),"raw rail and hash methods");
        var il=new DynamicMethod("railTest",typeof(void),Type.EmptyTypes).GetILGenerator();
        var raw=Read(track,il);
        Check(RailHashes.Match(track,raw),"incoming rail calls");
        Check(!RailHashes.Match(scan,raw),"wrong method");
        for(int i=6;i<=15;i++){
            var modified=raw.Select(x=>new CodeInstruction(x)).ToList();
            modified[i]=new CodeInstruction(OpCodes.Nop);
            Check(!RailHashes.Match(track,modified),"opcode "+i);
            if(i==6)continue;
            modified[i]=new CodeInstruction(raw[i]);
            modified[i].labels.Add(il.DefineLabel());
            Check(!RailHashes.Match(track,modified),"branch "+i);
            modified[i]=new CodeInstruction(raw[i]);
            modified[i].operand=null;
            Check(!RailHashes.Match(track,modified),"operand "+i);
        }
        Check(ReferenceEquals(raw,RailHashes.Edit(raw,track)),"not installing");
        Set("installing",track);
        var rewritten=RailHashes.Edit(raw,track).ToList();
        Check(rewritten.Count==raw.Count,"same length");
        for(int i=0;i<raw.Count;i++){
            if(i==9 || i==11 || i==13)Check(((MethodInfo)rewritten[i].operand).Name==
                (i==9?"Relay":i==11?"Station":"Vehicle"),"slot "+i);
            else Check(ReferenceEquals(rewritten[i],raw[i]),"unchanged "+i);
        }
        Check(ReferenceEquals(raw,RailHashes.Edit(raw,track)),"foreign rebuild");
        var slot=new RailHashes.Slot();
        foreach(string s in Names.Concat(new[]{"","x\0y","Säiling",new string('a',128)})){
            Check(slot.Get(s)==StringExtensionMethods.GetStableHashCode(s),"changed");
            Check(slot.Get(s)==StringExtensionMethods.GetStableHashCode(s),"repeat");
        }
        bool rejected=false;
        try{slot.Get(null);}catch(NullReferenceException){rejected=true;}
        Check(rejected,"null handling");
        RailHashes.Clear();
        var n=Hits();
        Check(Sum(false,12)==Sum(true,12) && n==Hits(),"disabled fallback");
        Set("enabled",true); Set("running",true);
        Check(Sum(false,12)==Sum(true,12) && Hits()==n+33,"reuse count");
        typeof(RailHashes).GetMethod("End",Static).Invoke(null,new object[]{false});
        Check(Sum(false,12)==Sum(true,12) && Hits()==n+33,"scope exit");
        RailHashes.Clear();
    }
    static int Sum(bool optimized,int n)
    {
        int sum=0;
        var names=Names;
        for(int i=0;i<n;i++){
            if(optimized)sum+=RailHashes.Relay(names[0])+RailHashes.Station(names[1])+RailHashes.Vehicle(names[2]);
            else sum+=StringExtensionMethods.GetStableHashCode(names[0])+
                      StringExtensionMethods.GetStableHashCode(names[1])+StringExtensionMethods.GetStableHashCode(names[2]);
        }
        return sum;
    }
    static void Bench()
    {
        double[] before=new double[7],after=new double[7];
        for(int i=0;i<7;i++){
            int check=0;
            for(int j=0;j<2;j++){
                bool fast=(i+j)%2==0;
                RailHashes.Clear();
                Set("running",fast);
                long n=Hits();
                var watch=Stopwatch.StartNew();
                int result=Sum(fast,90928);
                watch.Stop();
                if(j==0)check=result;else Check(result==check,"benchmark result");
                (fast?after:before)[i]=watch.Elapsed.TotalMilliseconds;
                Check(Hits()==n+(fast?272781:0),"benchmark count");
            }
        }
        RailHashes.Clear();
        Array.Sort(before);Array.Sort(after);
        System.Console.WriteLine("Pure name conversions only, desktop .NET. 90928 x 3 inputs, 7 paired samples. Median direct {0:F3} ms vs scoped {1:F3} ms.",before[3],after[3]);
    }
}
