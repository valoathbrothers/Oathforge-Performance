using System;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using BepInEx;
using HarmonyLib;
using OathforgePerformance;

internal static class RebuildTests
{
    const BindingFlags Declared=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
    static int Main(string[] args)
    {
        try{
            if((args.Length!=3 && args.Length!=6) || Type.GetType("Mono.Runtime")==null)return 2;
            Assembly.LoadFrom(args[2]);
            Inspect(args[0],false);
            Inspect(args[1],true);
            if(args.Length==6){
                Raft(args[3],args[4]);
                var trader=Assembly.LoadFrom(args[5]);
                var daily=trader.GetType("TradersExtended.TraderCoins",true).GetMethod("UpdateTradersCoinsDaily",Declared|BindingFlags.Public);
                var names=trader.GetType("TradersExtended.TradersExtended",true).GetMethod("TraderName",Declared|BindingFlags.Public,null,new[]{typeof(string)},null);
                typeof(TraderScan).GetField("normalize",Declared).SetValue(null,names);
                Assert(TraderScan.Match(PatchProcessor.GetOriginalInstructions(daily)));
                System.Console.WriteLine("Mono original daily trader method passed");
            }
            return 0;
        }catch(Exception e){System.Console.Error.WriteLine("Proof #"+checks+" "+e.GetBaseException());return 1;}
    }
    static void Raft(string root,string companion)
    {
        var asm=Assembly.LoadFrom(companion);
        var plugin=Assembly.LoadFrom(root);
        var rootType=plugin.GetType("ValheimRAFT.ValheimRaftPlugin",true);
        var metadata=rootType.GetCustomAttributesData().Single(x=>x.AttributeType==typeof(BepInPlugin));
        var args=metadata.ConstructorArguments;
        Assert(metadata.NamedArguments.Count==0 && args.Count==3 && (string)args[0].Value=="zolantris.ValheimRAFT" &&
               (string)args[1].Value=="ValheimRAFT");
        var version=new System.Version((string)args[2].Value);
        Assert(RaftReview.Modules(plugin,asm,version));
        var fn=asm.GetType("ValheimVehicles.Helpers.WaterZoneUtils",true).GetMethod("HasShipInDirection",Declared|BindingFlags.Public);
        Assert(RaftReview.Query(fn,PatchProcessor.GetOriginalInstructions(fn)));
        var hook=asm.GetType("ValheimVehicles.ValheimVehicles.Patches.ZDO_Patch",true).GetMethod("ZDO_GetPrefab_AliasMigrationPatch",Declared);
        var resolve=RaftReview.Resolver(asm);
        Assert(RaftReview.Alias(hook,resolve,PatchProcessor.GetOriginalInstructions(hook),PatchProcessor.GetOriginalInstructions(resolve)));
        System.Console.WriteLine("Mono RAFT pairing, metadata, original ship and alias checks passed "+version);
        var reviewed=RailHashes.Review(asm,out var loop,out var step);
        Assert(reviewed==(version==new System.Version(6,0,4)));
        if(reviewed)Assert(RailHashes.Match(step,PatchProcessor.GetOriginalInstructions(step)));
        System.Console.WriteLine("Mono rail scan eligibility="+reviewed);
    }

    static void Inspect(string path,bool horse)
    {
        var file=Assembly.LoadFrom(path);
        var module=file.ManifestModule;
        var root=module.GetType(horse?"OdinHorse.OdinHorse":"Warfare.WarfarePlugin",true);
        var attribute=root.GetCustomAttributesData().Single(d=>d.AttributeType==typeof(BepInPlugin));
        var type=module.GetType(horse?"OdinHorse.OdinHorse+MonsterAI_UpdateAI_WaitPatch":"Warfare.RuneForgeUIView",true);
        var method=type.GetMethod(horse?"Prefix":"FocusedField",Declared);
        Assert(attribute.ConstructorArguments.Count==3);
        var body=PatchProcessor.GetOriginalInstructions(method);
        Evidence(horse,root,method,body);
    }
    static int checks;
    static void Assert(bool ok){if(!ok)throw new Exception("proof "+checks);++checks;}

    static void Evidence(bool horse,Type root,MethodInfo method,List<CodeInstruction> body)
    {
        var id=horse?"Raelaziel.OdinHorse":"Therzie.Warfare";
        var helper=horse?"Horse":"Focus";
        var version=horse?new System.Version(1,9,5):new System.Version(2,0,method.Module.ModuleVersionId==new Guid("e7da2730-8720-47e5-af4e-cf036bb50840")?1:0);
        var patch=horse?new System.Version(1,9,6):new System.Version(2,0,version.Build+1);
        var next=horse?new System.Version(1,10,0):new System.Version(2,1,0);
        Assert(PackGuard.Candidate(helper,id,patch));
        Assert(!PackGuard.Candidate(helper,id,next));
        Assert(!PackGuard.Candidate(helper,id,new System.Version(version.Major,version.Minor,version.Build,1)));
        Assert(!PackGuard.Candidate(helper,id,null));
        Assert(!PackGuard.Candidate(helper,"unknown",version));
        Assert(!PackGuard.Candidate("SlotKeys",id,version));
        Assert(PackGuard.Reread(id,version,helper,method.Module.ModuleVersionId)==(!horse && version.Build==1));
        Assert(AdaptiveRoute.KnownGetter(helper,version,method.Module.ModuleVersionId)==(!horse && version.Build==1));
        Assert(!AdaptiveRoute.KnownGetter(helper,version,Guid.NewGuid()));
        Assert(!AdaptiveRoute.KnownGetter(helper,patch,method.Module.ModuleVersionId));
        Assert(AdaptiveRoute.HelperFingerprint(id,version,helper,method)!=AdaptiveRoute.HelperFingerprint(id,patch,helper,method));
        Assert(!PackGuard.Reread(id,version,helper,Guid.Empty));
        Assert(PackGuard.Reread(id,version,helper,new Guid("d6d68725-e53f-44eb-9730-92c480573a69")));
        Assert(PackGuard.Reread(id,patch,helper,new Guid("d6d68725-e53f-44eb-9730-92c480573a69")));
        Assert(PackGuard.Reviewed(root,id,version,helper,method,null));
        Assert(PackGuard.FromAssembly(method,helper,body));
        Assert(!PackGuard.FromAssembly(method,horse?"Focus":"Horse",body));
        Assert(!PackGuard.FromAssembly(method,helper,null));
        Assert(!PackGuard.FromAssembly(method,"SlotKeys",body));
        Assert(!PackGuard.FromAssembly(null,helper,body));
        Assert(PackGuard.Reviewed(root,id,version,helper,method,body));
        Assert(!PackGuard.Reviewed(root,id,patch,helper,method,body));
        Assert(!PackGuard.Reviewed(root,id,next,helper,method,body));
        Assert(!PackGuard.Reviewed(root,id,version,helper,method,new List<CodeInstruction>()));
        Assert(!PackGuard.Reviewed(root,id,version,helper,method,body.Take(body.Count-1).ToList()));
        Assert(!PackGuard.Reviewed(typeof(RebuildTests),id,version,helper,method,body));
        for(int i=0;i<body.Count;i++){
            var changed=body.Select(x=>new CodeInstruction(x)).ToList();
            changed[i].opcode=changed[i].opcode==OpCodes.Nop?OpCodes.Ldnull:OpCodes.Nop;
            Assert(!PackGuard.Reviewed(root,id,version,helper,method,changed));
            Assert(!PackGuard.FromAssembly(method,helper,changed));
            if(body[i].operand is MethodInfo){
                var swapped=body.Select(x=>new CodeInstruction(x)).ToList();
                swapped[i].operand=typeof(RebuildTests).GetMethod("Evidence",Declared);
                Assert(!PackGuard.Reviewed(root,id,version,helper,method,swapped));
                Assert(!PackGuard.FromAssembly(method,helper,swapped));
            }
            if(body[i].operand is Label dest){
                var first=body.FindIndex(ins=>ins.labels.Contains(dest));
                Assert(first>=0);
                for(int j=0;j<body.Count;j++){
                    if(j==first)continue;
                    var moved=body.Select(x=>new CodeInstruction(x)).ToList();
                    moved[first].labels.Remove(dest);
                    moved[j].labels.Add(dest);
                    Assert(!PackGuard.Reviewed(root,id,version,helper,method,moved));
                    Assert(!PackGuard.FromAssembly(method,helper,moved));
                }
            }
        }
        Assert(PackGuard.Reviewed(root,id,version,helper,method,body));
        System.Console.WriteLine("Checked helper "+helper+" "+version+" total="+checks);
    }
}
