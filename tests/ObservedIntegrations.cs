using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using OathforgePerformance;
using UnityEngine;

static class ObservedIntegrations
{
    static int passed;
    static void Expect(bool value,string msg){
        if(!value)throw new Exception("Check "+passed+" "+msg);
        passed++;
    }
    static int Main(string[] args){
        AppDomain.CurrentDomain.AssemblyResolve+=(sender,ctx)=>{
            string name=new AssemblyName(ctx.Name).Name+".dll";
            foreach(var dir in args.Take(2)){
                string f=Path.Combine(dir,name);
                if(File.Exists(f))return Assembly.LoadFrom(f);
            }
            return null;
        };
        if(args[2]=="synthetic"){
            Synthetic(args[3],args[4]);
            System.Console.WriteLine("Synthetic 6.0.5 "+args[4]+": "+passed+" checks passed");
            return 0;
        }
        TestTrader(args[2]);TestBoat(args[3]);Scratch();
        Expect(System.Text.RegularExpressions.Regex.IsMatch(TraderScan.Report(),
            @"^Trader daily scans=\d+ repeated negatives=\d+ possible=\d+ .*checked=\d+ eligible=\d+"),
            "preserve the stable trader counters for the tester and Swarm");
        if(args.Length==8){
            Assembly.LoadFrom(args[7]);
            TestUpdate(args[3],args[4],args[5],args[6]);
        }
        System.Console.WriteLine("Integration checks passed "+passed);
        return 0;
    }
    // Inspect operations only. Never load a game session or call any plugin entry point.
    static List<CodeInstruction> Read(MethodInfo m,ILGenerator il){
        var manipulator=typeof(PatchProcessor).Assembly.GetType("HarmonyLib.Internal.Patching.ILManipulator",true);
        using var source=Mono.Cecil.ModuleDefinition.ReadModule(m.Module.FullyQualifiedName);
        var body=source.GetType(m.DeclaringType.FullName).Methods.Single(x=>x.Name==m.Name).Body;
        const BindingFlags opts=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        var reader=Activator.CreateInstance(manipulator,opts,null,new object[]{body,false},null);
        var get=manipulator.GetMethod("GetInstructions",opts,null,new[]{typeof(ILGenerator),typeof(MethodBase)},null);
        return (List<CodeInstruction>)get.Invoke(reader,new object[]{il,m});
    }
    const BindingFlags staticType=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
    static void Synthetic(string dir,string scenario){
        var v=new System.Version(6,0,5);
        var vehicles=Assembly.LoadFrom(Path.Combine(dir,"ValheimVehicles.dll"));
        var host=Assembly.LoadFrom(Path.Combine(dir,"ValheimRAFT.dll"));
        var root=host.GetType("ValheimRAFT.ValheimRaftPlugin",true);
        bool paired=scenario!="mixed";
        Expect((RaftReview.Resolve(root,v,new[]{host,vehicles})==vehicles)==paired,"coherent host and module");
        Expect(RaftReview.Resolve(root,v,new[]{host})==null,"missing companion");
        Expect(RaftReview.Resolve(root,v,new[]{host,vehicles,vehicles})==null,"duplicate companion");
        Expect(RaftReview.Resolve(root,v,new[]{host,host,vehicles})==null,"duplicate host");
        Expect(RaftReview.Resolve(root,new System.Version(6,0,4),new[]{host,vehicles})==null,"wrong plugin metadata");
        Expect(!RaftReview.Pair(v,vehicles.ManifestModule.ModuleVersionId,new Guid("c3533e4c-90e3-4869-97f5-d9d3560c7f9c")),"crossed identities");
        Expect(!RailHashes.Review(vehicles,out _,out _),"rail isolated");
        if(!paired)return;
        List<CodeInstruction> Code(MethodInfo m)=>Type.GetType("Mono.Runtime")!=null?
            PatchProcessor.GetOriginalInstructions(m):Read(m,new DynamicMethod("review",typeof(void),Type.EmptyTypes).GetILGenerator());
        var query=ShipScratch.Target(vehicles);
        var raw=Code(query);
        Expect(RaftReview.Query(query,raw),"synthetic query recognition");
        var hook=vehicles.GetType("ValheimVehicles.ValheimVehicles.Patches.ZDO_Patch",true).GetMethod("ZDO_GetPrefab_AliasMigrationPatch",staticType);
        var resolve=RaftReview.Resolver(vehicles);
        var a=Code(hook);
        var b=Code(resolve);
        bool good=scenario=="good";
        Expect(RaftReview.Alias(hook,resolve,a,b)==good,"independent alias decision");
        Patch Owner(string id)=>new Patch(hook,0,id,400,Array.Empty<string>(),Array.Empty<string>(),false,false,null);
        var none=Array.Empty<Patch>();
        var owned=new[]{Owner("zolantris.ValheimRAFT")};
        var foreign=new[]{Owner("other")};
        Expect(ShipScratch.Bare(null) && ShipScratch.Bare(new PatchInfo()),"unpatched dependencies");
        Expect(!ShipScratch.Bare(new PatchInfo{prefixes=foreign}),"late helper prefix");
        Expect(!ShipScratch.Bare(new PatchInfo{postfixes=foreign}),"late helper postfix");
        Expect(!ShipScratch.Bare(new PatchInfo{transpilers=foreign}),"late helper transpiler");
        Expect(!ShipScratch.Bare(new PatchInfo{ilmanipulators=foreign}),"late helper manipulator");
        Expect(!ShipScratch.Bare(new PatchInfo{finalizers=foreign}),"late helper finalizer");
        Expect(!ShipScratch.Bare(new PatchInfo{prefixes=null}),"unexpected owner structure");
        Expect(TraderScan.VerifiedAlias(new Patches(none,owned,none,none,none),vehicles,Code)==good,"trader activation proof");
        Expect(!TraderScan.VerifiedAlias(new Patches(none,owned,none,none,none),host,Code),"unexpected alias assembly");
        Expect(!TraderScan.VerifiedAlias(new Patches(foreign,owned,none,none,none),vehicles,Code),"late owner disables trader reuse");
        Expect(TraderScan.AliasHook(new Patches(none,owned,none,none,none))==hook,"expected alias owner");
        Expect(TraderScan.AliasHook(new Patches(none,foreign,none,none,none))==null,"changed owner");
        Expect(TraderScan.AliasHook(new Patches(foreign,owned,none,none,none))==null,"late prefix");
        Expect(TraderScan.AliasHook(new Patches(none,owned,none,none,foreign))==null,"late manipulator");
        Expect(RaftReview.Owns(new Patches(none,none,owned,none,none),"zolantris.ValheimRAFT",hook),"single verified ticket");
        var retained=new Patches(none,none,owned,none,none);
        var claim=new RaftReview.Registration("zolantris.ValheimRAFT",hook);
        Expect(!claim.Current(retained),"unbound identity cannot own a method");
        Expect(claim.Bind(retained) && claim.Current(retained),"hold original registration object");
        Expect(claim.Current(new Patches(none,none,owned,none,none)),"new wrapper preserves existing owner");
        var replacement=new Patches(none,none,new[]{Owner("zolantris.ValheimRAFT")},none,none);
        Expect(!claim.Current(replacement) && !claim.Bind(replacement),"same text and method do not restore a replaced patch");
        Expect(!claim.Current(null) && !claim.Current(new Patches(foreign,none,owned,none,none)),"missing or shared target cannot retire by name");
        Expect(!RaftReview.Owns(new Patches(foreign,none,owned,none,none),"zolantris.ValheimRAFT",hook),"late owner");
        Expect(!RaftReview.Owns(new Patches(none,none,owned,none,none),"zolantris.ValheimRAFT",resolve),"same owner other method");
        typeof(ShipScratch).GetField("installing",staticType).SetValue(null,query);
        var result=ShipScratch.Edit(raw,query).ToList();
        Expect(result.Count==55,"ship reuse survives independently");
        Expect(ReferenceEquals(ShipScratch.Edit(raw,query),raw),"late rebuild uses original method");
        if(good){RejectVariants(a,x=>RaftReview.Alias(hook,resolve,x,b));RejectVariants(b,x=>RaftReview.Alias(hook,resolve,a,x));}
        RejectVariants(raw,x=>RaftReview.Query(query,x));
    }
    static void TestTrader(string f){
        var a=Assembly.LoadFrom(f);
        var method=a.GetType("TradersExtended.TraderCoins",true).GetMethod("UpdateTradersCoinsDaily",staticType);
        var original=a.GetType("TradersExtended.TradersExtended",true).GetMethod("TraderName",staticType,null,new[]{typeof(string)},null);
        Expect(a.ManifestModule.ModuleVersionId==new Guid("5bbeeaa4-770f-4833-8cf6-e58d173bdb43"),"trader identity");
        typeof(TraderScan).GetField("normalize",staticType).SetValue(null,original);
        var il=new DynamicMethod("verifyNames",typeof(void),Type.EmptyTypes).GetILGenerator();
        var raw=Read(method,il);
        Expect(TraderScan.Match(raw),"daily anchors");
        foreach(int dest in new[]{54,55,66,67,71}){
            var edited=raw.Select(x=>new CodeInstruction(x)).ToList();
            edited[0]=new CodeInstruction(OpCodes.Br,raw[dest].labels.Single());
            Expect(!TraderScan.Match(edited),"additional branch to existing label "+dest);
            edited[0]=new CodeInstruction(OpCodes.Switch,new[]{raw[dest].labels.Single()});
            Expect(!TraderScan.Match(edited),"additional switch to existing label "+dest);
        }
        foreach(int[] group in new[]{new[]{46},new[]{55,56,60,71},new[]{67,68}}){
            var edited=raw.Select(x=>new CodeInstruction(x)).ToList();
            foreach(int n in group)edited[n].operand=raw[41].operand;
            Expect(!TraderScan.Match(edited),"unrelated local "+group[0]);
        }
        foreach(int n in new[]{57,59,60,61,62}){
            var edited=raw.Select(x=>new CodeInstruction(x)).ToList();
            edited[n]=new CodeInstruction(OpCodes.Nop);
            Expect(!TraderScan.Match(edited),"rejected modified "+n);
        }
        Expect(TraderScan.Match(raw),"prefab match");
        foreach(int n in Enumerable.Range(45,28)){
            var edited=raw.Select(x=>new CodeInstruction(x)).ToList();
            edited[n]=new CodeInstruction(OpCodes.Nop);
            Expect(!TraderScan.Match(edited),"changed prefab loop "+n);
        }
        foreach(int n in new[]{50,53,58,65,69,70})
        {
            var edited=raw.Select(x=>new CodeInstruction(x)).ToList();
            edited[n].operand=il.DefineLabel();
            Expect(!TraderScan.Match(edited),"changed branch "+n);
        }
        foreach(int n in Enumerable.Range(46,25)){
            var edited=raw.Select(x=>new CodeInstruction(x)).ToList();
            edited[n].labels.Add(il.DefineLabel());
            Expect(!TraderScan.Match(edited),"extra entry "+n);
        }
        var all=raw.Select(x=>new CodeInstruction(x)).ToList();
        var archived=new List<CodeInstruction>(all);
        Expect(TraderScan.Rewrite(all,il),"matched live prefab code");
        Expect(all.Count==220,"prefab insertions");
        int count=0;
        foreach(var i in all)if(count<archived.Count && ReferenceEquals(i,archived[count]))count++;
        Expect(count==197,"original operations and order retained");
        var table=new TraderScan.Pass();
        var ptr=new object();var other=new object();
        var eligible=TraderScan.Eligible;
        table.Reject(ptr,12);
        Expect(!table.Seen(other,12,12) && TraderScan.Eligible==eligible,"same id, changed object is ineligible");
        Expect(!table.Seen(ptr,12,12),"replacement retires a stale negative");
        table.Reject(ptr,12);
        Expect(table.Seen(ptr,12,12) && TraderScan.Eligible==eligible+1,"one matching repeat");
        Expect(!table.Seen(ptr,22,12) && !table.Seen(ptr,12,12),"migration clears the whole pass");
        Expect(TraderScan.Eligible==eligible+1,"migration is ineligible");
        table.Reject(ptr,12);
        Expect(!table.Seen(null,12,12) && !table.Seen(ptr,12,12),"absent prefab retires stale entry");
        for(int n=0;n<50000;n++){
            int key=n%2==0?-n:n;
            table.Reset();
            Expect(!table.Seen(ptr,key,key),"empty");
            table.Reject(ptr,key);
            Expect(table.Seen(ptr,key,key),"known nontrader");
            Expect(!table.Seen(ptr,key+1024,key+1024),"same object, different colliding prefab ID");
            Expect(!table.Seen(other,key,key),"prefab changed");
            Expect(!table.Seen(ptr,key+1,key),"invalidate on migration");
            table.Reject(ptr,key);
            table.Reject(other,key+1024);
            Expect(!table.Seen(ptr,key,key),"hash collision");
            table.Reset();
            Expect(!table.Seen(other,key,key),"clear after possible interaction");
        }
        Expect(!TraderScan.Match(Read(method,il)),"reused generator shifted the local slots");
        il=new DynamicMethod("verifyEntry",typeof(void),Type.EmptyTypes).GetILGenerator();
        typeof(TraderScan).GetField("installing",staticType).SetValue(null,true);
        var inserted=TraderScan.Edit(Read(method,il),il).ToList();
        Expect(inserted.Count==220,"verified entry point");
        Expect(ReferenceEquals(TraderScan.Edit(raw,il),raw) && !TraderScan.Active,"late trader rebuild on original path");
        System.Console.WriteLine("Trader loop retained "+raw.Count+" existing operations.");
    }
    static void TestBoat(string f){
        var a=Assembly.LoadFrom(f);
        var method=a.GetType("ValheimVehicles.Helpers.WaterZoneUtils",true).GetMethod("HasShipInDirection",staticType);
        Expect(a.ManifestModule.ModuleVersionId==new Guid("a97e7d60-1119-4204-b2c4-4f74185d14a8") ||
               a.ManifestModule.ModuleVersionId==new Guid("ee6dc9d2-94f1-44de-aa25-158972b51f2f"),"boat identity");
        var il=new DynamicMethod("verifyBoat",typeof(void),Type.EmptyTypes).GetILGenerator();
        var raw=Read(method,il);
        Expect(ShipScratch.Match(raw),"query anchors");
        Expect(RaftReview.Query(method,raw),"complete shape");
        RejectVariants(raw,x=>RaftReview.Query(method,x));
        foreach(int n in new[]{3,4,5,8,9,10,11,12,13,14,15,16,17,18,27,29,51,52}){
            var edited=raw.Select(x=>new CodeInstruction(x)).ToList();
            edited[n]=new CodeInstruction(OpCodes.Nop);
            Expect(!ShipScratch.Match(edited),"rejected changed "+n);
        }
        foreach(int n in new[]{19,25,28,35,49}){
            var edited=raw.Select(x=>new CodeInstruction(x)).ToList();
            edited[n]=new CodeInstruction(OpCodes.Ldloc_0);
            Expect(!ShipScratch.Match(edited),"unexpected buffer reader "+n);
        }
        var changed=raw.Select(x=>new CodeInstruction(x)).ToList();
        changed[52].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
        Expect(!ShipScratch.Match(changed),"return crossed exception boundary");
        Expect(ReferenceEquals(ShipScratch.Edit(raw,method),raw),"inactive without an approved install");
        typeof(ShipScratch).GetField("installing",staticType).SetValue(null,method);
        var result=ShipScratch.Edit(raw,method).ToList();
        Expect(ReferenceEquals(ShipScratch.Edit(raw,method),raw),"do not share buffers after a rebuild");
        Expect(result.Count==55,"query operation count");
        for(int i=0;i<raw.Count;i++)if(i!=4 && i!=11)Expect(ReferenceEquals(raw[i],result[i==52?54:i]),"retained query "+i);
        System.Console.WriteLine("Checked actual query, retained original raycast, layer and hit iteration.");
    }
    static void RejectVariants(List<CodeInstruction> raw,Func<List<CodeInstruction>,bool> match){
        for(int n=0;n<raw.Count;n++){
            var changed=raw.Select(x=>new CodeInstruction(x)).ToList();
            changed[n]=new CodeInstruction(OpCodes.Nop);
            Expect(!match(changed),"altered instruction "+n);
            if(raw[n].operand==null)continue;
            changed=raw.Select(x=>new CodeInstruction(x)).ToList();
            changed[n].operand=null;
            Expect(!match(changed),"altered operand "+n);
        }
    }
    static void TestUpdate(string file,string root,string version,string community){
        var module=Assembly.LoadFrom(file);
        var plugin=Assembly.LoadFrom(root);
        var v=new System.Version(version);
        Expect(RaftReview.Modules(plugin,module,v),"pair review");
        Expect(RaftReview.Resolve(plugin.GetType("ValheimRAFT.ValheimRaftPlugin",true),v,new[]{plugin,module})==module,"plugin identity");
        Expect(!RaftReview.Modules(plugin,module,new System.Version(6,0,5)),"incorrect metadata");
        Expect(!RaftReview.Pair(v,Guid.NewGuid(),module.ManifestModule.ModuleVersionId),"root changed");
        Expect(!RaftReview.Pair(v,plugin.ManifestModule.ModuleVersionId,Guid.NewGuid()),"companion changed");
        Expect(!RaftReview.Pair(new System.Version(6,1,0),Guid.NewGuid(),Guid.NewGuid()),"unknown family");
        Expect(RaftReview.Pair(new System.Version(6,0,5),Guid.NewGuid(),Guid.NewGuid()),"next patch requires full review");
        var hook=module.GetType("ValheimVehicles.ValheimVehicles.Patches.ZDO_Patch",true).GetMethod("ZDO_GetPrefab_AliasMigrationPatch",staticType);
        var resolve=RaftReview.Resolver(module);
        var a=Read(hook,new DynamicMethod("alias",typeof(void),Type.EmptyTypes).GetILGenerator());
        var b=Read(resolve,new DynamicMethod("lookup",typeof(void),Type.EmptyTypes).GetILGenerator());
        Expect(RaftReview.Alias(hook,resolve,a,b),"alias review");
        RejectVariants(a,x=>RaftReview.Alias(hook,resolve,x,b));
        RejectVariants(b,x=>RaftReview.Alias(hook,resolve,a,x));
        var type=Assembly.LoadFrom(community).GetType("ValheimCommunityPatch.Patches.Performance.ZdoPrefabIndexPatch+SetPrefabHook",true);
        Patch Make(string name,string id="MidnightsFX.ValheimCommunityPatch")=>
            new Patch(type.GetMethod(name,staticType),0,id,400,Array.Empty<string>(),Array.Empty<string>(),false,false,null);
        var pre=new[]{Make("Prefix")};var post=new[]{Make("Postfix")};var none=Array.Empty<Patch>();
        var reader=type.Assembly.GetType("ValheimCommunityPatch.Patches.Performance.ZdoReadLookupPatch",true)
            .GetMethod("AccessorTranspiler",staticType);
        Patch[] Reader(string owner)=>new[]{new Patch(reader,0,owner,400,Array.Empty<string>(),Array.Empty<string>(),false,false,null)};
        var own=Reader("MidnightsFX.ValheimCommunityPatch");
        Expect(ObjectReads.CommunityRead(new Patches(none,none,own,none,none)),"existing community read hook");
        Expect(!ObjectReads.CommunityRead(null),"no read owner");
        Expect(!ObjectReads.CommunityRead(new Patches(none,none,Reader("other"),none,none)),"other read owner");
        Expect(!ObjectReads.CommunityRead(new Patches(none,none,pre,none,none)),"other method from the same community plugin");
        Expect(!ObjectReads.CommunityRead(new Patches(pre,none,own,none,none)),"mixed read owners");
        Expect(!ObjectReads.CommunityRead(new Patches(none,none,new[]{own[0],own[0]},none,none)),"duplicate read hooks");
        Expect(RaftReview.SetterHooks(new Patches(pre,post,none,none,none)),"prefab index");
        Expect(!RaftReview.SetterHooks(new Patches(new[]{Make("Prefix","other")},post,none,none,none)),"foreign prefix");
        Expect(!RaftReview.SetterHooks(new Patches(pre,post,post,none,none)),"extra transpiler");
        Expect(!RaftReview.SetterHooks(new Patches(pre,post,none,pre,none)),"extra finalizer");
        Expect(!RaftReview.SetterHooks(new Patches(pre,post,none,none,post)),"extra manipulator");
        System.Console.WriteLine("Verified RAFT "+version+" alias, query, pairing and setter owners");
    }
    static void Scratch(){
        for(int n=0;n<10000;n++){
            RaycastHit[] one=ShipScratch.Rent(5);
            Expect(one.Length==5 && one[1].distance==0,"fresh five");
            one[1].distance=22;
            RaycastHit[] two=ShipScratch.Rent(5);
            Expect(two.Length==5 && two[1].distance==0 && !ReferenceEquals(one,two),"nested five");
            for(int i=0;i<5;i++){
                two[i].distance=99;
                two[i].point=new Vector3(1f,2f,3f);
                two[i].normal=new Vector3(4f,5f,6f);
            }
            ShipScratch.Give(two);
            Expect(one[1].distance==22,"stable outer");
            ShipScratch.Give(one);
            var next=ShipScratch.Rent(5);
            Expect(ReferenceEquals(two,next) && next.All(h=>h.distance==0 && h.point.x==0 && h.normal.z==0),"cleared every inner slot");
            ShipScratch.Give(next);
            Expect(ShipScratch.Rent(3).Length==3 && ShipScratch.NameSlot(1).Length==1,"length");
        }
        var enabled=typeof(ShipScratch).GetField("enabled",staticType);
        var helper=typeof(ShipScratch).GetField("raycast",staticType);
        var valid=helper.GetValue(null);
        helper.SetValue(null,null);
        enabled.SetValue(null,true);
        var previous=ShipScratch.Labels(1);
        var held=ShipScratch.Rent(5);
        held[3].distance=4;
        var replacement=ShipScratch.Borrow(5);
        ShipScratch.Return(held);
        Expect(!ShipScratch.Active && held[3].distance==4 && !ReferenceEquals(held,replacement) &&
            !ReferenceEquals(previous,ShipScratch.Labels(1)),"retired path no longer clears borrowed storage");
        helper.SetValue(null,valid);
        ShipScratch.Clear();
    }
}
