using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using HarmonyLib;
using OathforgePerformance;

// Decode only. No Unity objects, Harmony installation or plugin entry points.
static class VehicleFixture
{
    const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    static int tests;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);tests++;}
    static int Main(string[] args){
        AppDomain.CurrentDomain.AssemblyResolve+=(sender,ctx)=>{
            string name=new AssemblyName(ctx.Name).Name+".dll";
            foreach(var dir in args){
                string f=Path.Combine(dir,name);
                if(File.Exists(f))return Assembly.LoadFrom(f);
            }
            return null;
        };
        Inspect(args[2]);
        System.Console.WriteLine("Retained vehicle instruction checks passed "+tests);
        return 0;
    }
    static List<CodeInstruction> Read(MethodInfo method,ILGenerator gen){
        var type=typeof(PatchProcessor).Assembly.GetType("HarmonyLib.Internal.Patching.ILManipulator",true);
        using var mod=Mono.Cecil.ModuleDefinition.ReadModule(method.Module.FullyQualifiedName);
        var body=mod.GetType(method.DeclaringType.FullName).Methods.Single(m=>m.Name==method.Name).Body;
        var reader=Activator.CreateInstance(type,All,null,new object[]{body,false},null);
        return (List<CodeInstruction>)type.GetMethod("GetInstructions",All,null,new[]{typeof(ILGenerator),typeof(MethodBase)},null)
            .Invoke(reader,new object[]{gen,method});
    }
    static void Inspect(string folder){
        var watcher=Assembly.LoadFrom(Path.Combine(folder,"ZdoWatcher.dll"));
        var vehicles=Assembly.LoadFrom(Path.Combine(folder,"ValheimVehicles.dll"));
        Check(vehicles.ManifestModule.ModuleVersionId==new Guid("ee6dc9d2-94f1-44de-aa25-158972b51f2f"),"vehicle identity");
        Check(watcher.ManifestModule.ModuleVersionId==new Guid("f3c43e77-958a-4627-983e-a7da35a650ed"),"watcher identity");
        var method=vehicles.GetType("ValheimVehicles.Patches.ZNetScene_Patch",true).GetMethod("RemoveObjects_Prefix",All);
        var type=watcher.GetType("ZdoWatcher.ZdoWatcher.Config.InvalidZNetScenePatch",true);
        ViewScan.Purge=type.GetMethod("PurgeDestroyedInstances",All);
        var service=type.GetField("Purger",All);
        var destroyed=service.FieldType.GetField("_destroyed",All);
        var scan=service.FieldType.GetMethod("Purge",All);
        Check(service.IsInitOnly && service.IsStatic && destroyed.IsInitOnly && !destroyed.IsStatic &&
              destroyed.FieldType==typeof(List<ZDO>),"fixed service and list");
        Check(scan.GetMethodBody().GetILAsByteArray().Length==218 && ViewScan.Purge.GetMethodBody().GetILAsByteArray().Length==174
               && method.GetMethodBody().GetILAsByteArray().Length==385,"method bytes");
        ViewScan.Dependencies=new[]{scan};
        ViewScan.Pending=typeof(ViewScan).GetField("WatcherEmpty",All);
        var gen=new DynamicMethod("check",typeof(void),Type.EmptyTypes).GetILGenerator();
        foreach(var index in new[]{45,46,47,48,52,53,57,60,61,74,79,92,93,94,95,96,97,100,120,149,-1}){
            var code=Read(method,gen);
            Check(code.Count==150,"original length");
            if(index>=0)code[index]=new CodeInstruction(OpCodes.Nop);
            var rewritten=ViewScan.Rewrite(code,gen).ToList();
            if(index>=0){
                Check(!ViewScan.Installed && code.SequenceEqual(rewritten),"reject changed instruction "+index);
                continue;
            }
            Check(ViewScan.Installed,"reviewed branch");
            int inserted=rewritten.Count-code.Count;
            Check(inserted>0 && code.Take(45).SequenceEqual(rewritten.Take(45)) &&
                  code.Skip(45).SequenceEqual(rewritten.Skip(45+inserted)),"original methods remain reachable");
            Check(code[45].labels.Contains((Label)rewritten[46].operand),"off branch to original");
            Check(code[93].labels.Contains((Label)rewritten[44+inserted].operand),"resume before retention");
            Check(rewritten.Skip(45).Take(inserted).Count(op=>op.opcode==OpCodes.Call &&
                  (op.operand as MethodInfo)?.Name=="Gather")==1,"one helper");
        }
        // A watcher already in recovery must keep its original code path.
        // These inputs short-circuit before inspecting any Unity scene.
        var gather=typeof(ViewScan).GetMethod("Gather",All);
        ViewScan.Installed=ViewScan.Enabled=true;
        var all=new Dictionary<ZDO,ZNetView>();
        var output=new List<ZNetView>{null};
        var stale=new List<ZDO>{null};
        bool Branch(List<ZDO> pending)=>(bool)gather.Invoke(null,new object[]{all,output,(byte)3,pending});
        Check(!Branch(null),"missing purger");
        Check(!Branch(stale),"defer active recovery");
        Check(output.Count==1 && stale.Count==1 && ViewScan.Sweeps==0,"no input mutations");
        ViewScan.Enabled=false;
        Check(!Branch(new List<ZDO>()),"configuration off");
        ViewScan.Release();
        Check(!ViewScan.Enabled && !ViewScan.Installed && ViewScan.Dependencies==null && ViewScan.WatcherEmpty==null,"release");
    }
}
