using System;
using System.Linq;
using System.Reflection;
using System.IO;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class EmitProbe
{
    static void Main(string[] args){
        AppDomain.CurrentDomain.AssemblyResolve+=(sender,e)=>{
            var name=new AssemblyName(e.Name).Name+".dll";
            foreach(var dir in args.Take(2)){
                var f=Path.Combine(dir,name);
                if(File.Exists(f))return Assembly.LoadFrom(f);
            }
            return null;
        };
        Generate(args[2]);
    }
    static void Generate(string dir){
        using var probe=ModuleDefinition.ReadModule(Path.Combine(dir,"SyntheticProbe.dll"));
        if(probe.Assembly.Name.Name!="SyntheticProbe")throw new InvalidOperationException();
        var t=probe.GetType("ValheimVehicles.ValheimVehicles.Patches.ZDO_Patch");
        var body=t.Methods.Single(x=>x.Name=="ZDO_GetPrefab_AliasMigrationPatch").Body;
        var prefab=probe.ImportReference(typeof(ZDO).GetField("m_prefab",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance));
        int count=0;
        foreach(var op in body.Instructions)
            if(op.OpCode==OpCodes.Call && ((MethodReference)op.Operand).Name=="ReadPrefab"){
                op.OpCode=OpCodes.Ldfld;
                op.Operand=prefab;
                count++;
            }
        if(count!=2)throw new InvalidOperationException();
        probe.Assembly.Name.Name="ValheimVehicles";
        probe.Name="ValheimVehicles.dll";
        probe.Write(Path.Combine(dir,probe.Name));
    }
}
