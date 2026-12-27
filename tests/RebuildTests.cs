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
            if(args.Length!=3 || Type.GetType("Mono.Runtime")==null)return 2;
            Assembly.LoadFrom(args[2]);
            Inspect(args[0],false);
            Inspect(args[1],true);
            return 0;
        }catch(Exception e){System.Console.Error.WriteLine("Proof #"+checks+" "+e.GetBaseException().GetType().Name);return 1;}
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
        var version=horse?new System.Version(1,9,5):new System.Version(2,0,0);
        var patch=horse?new System.Version(1,9,6):new System.Version(2,0,1);
        var next=horse?new System.Version(1,10,0):new System.Version(2,1,0);
        Assert(PackGuard.Candidate(helper,id,patch));
        Assert(!PackGuard.Candidate(helper,id,next));
        Assert(!PackGuard.Candidate(helper,id,new System.Version(version.Major,version.Minor,version.Build,1)));
        Assert(!PackGuard.Candidate(helper,id,null));
        Assert(!PackGuard.Candidate(helper,"unknown",version));
        Assert(!PackGuard.Candidate("SlotKeys",id,version));
        Assert(!PackGuard.Reread(id,version,helper,method.Module.ModuleVersionId));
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
        System.Console.WriteLine("Checked helper "+helper+" total="+checks);
    }
}
