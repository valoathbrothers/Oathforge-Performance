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
        TestTrader(args[2]);TestBoat(args[3]);Scratch();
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
    static void TestTrader(string f){
        var a=Assembly.LoadFrom(f);
        var method=a.GetType("TradersExtended.TraderCoins",true).GetMethod("UpdateTradersCoinsDaily",staticType);
        var original=a.GetType("TradersExtended.TradersExtended",true).GetMethod("TraderName",staticType,null,new[]{typeof(string)},null);
        Expect(a.ManifestModule.ModuleVersionId==new Guid("5bbeeaa4-770f-4833-8cf6-e58d173bdb43"),"trader identity");
        typeof(TraderScan).GetField("normalize",staticType).SetValue(null,original);
        var il=new DynamicMethod("verifyNames",typeof(void),Type.EmptyTypes).GetILGenerator();
        var raw=Read(method,il);
        Expect(TraderScan.Match(raw),"daily anchors");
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
        var inserted=TraderScan.Edit(Read(method,il),il).ToList();
        Expect(inserted.Count==220,"verified entry point");
        System.Console.WriteLine("Trader loop retained "+raw.Count+" existing operations.");
    }
    static void TestBoat(string f){
        var a=Assembly.LoadFrom(f);
        var method=a.GetType("ValheimVehicles.Helpers.WaterZoneUtils",true).GetMethod("HasShipInDirection",staticType);
        Expect(a.ManifestModule.ModuleVersionId==new Guid("a97e7d60-1119-4204-b2c4-4f74185d14a8"),"boat identity");
        var il=new DynamicMethod("verifyBoat",typeof(void),Type.EmptyTypes).GetILGenerator();
        var raw=Read(method,il);
        Expect(ShipScratch.Match(raw),"query anchors");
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
    static void Scratch(){
        for(int n=0;n<10000;n++){
            RaycastHit[] one=ShipScratch.Rent(5);
            Expect(one.Length==5 && one[1].distance==0,"fresh five");
            one[1].distance=22;
            RaycastHit[] two=ShipScratch.Rent(5);
            Expect(two.Length==5 && two[1].distance==0 && !ReferenceEquals(one,two),"nested five");
            two[1].distance=99;
            ShipScratch.Give(two);
            Expect(one[1].distance==22,"stable outer");
            ShipScratch.Give(one);
            var next=ShipScratch.Rent(5);
            Expect(ReferenceEquals(two,next) && next[1].distance==0,"cleared inner");
            ShipScratch.Give(next);
            Expect(ShipScratch.Rent(3).Length==3 && ShipScratch.NameSlot(1).Length==1,"length");
        }
        ShipScratch.Clear();
    }
}
