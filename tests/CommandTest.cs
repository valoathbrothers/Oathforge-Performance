// Load the staged method as data. Do not construct a plugin or execute its update.
using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Linq;
using HarmonyLib;
using OathforgePerformance;
static class CommandTest
{
    static int Main(string[] args){
        AppDomain.CurrentDomain.AssemblyResolve+=(sender,ctx)=>{
            var full=new AssemblyName(ctx.Name).Name+".dll";
            foreach(var dir in args.Take(2)){
                var dll=Path.Combine(dir,full);
                if(File.Exists(dll))return Assembly.LoadFrom(dll);
            }
            System.Console.WriteLine("Missing "+full);return null;
        };
        Equipment();
        Contacts(null);
        Contacts(args[3]);
        for(int i=4;i<args.Length;i++)Shortcut(args[i]);
        return Check(args[2]);
    }
    static void Contacts(string file){
        bool vehicle=file!=null;
        int site=vehicle?18:30, finish=vehicle?124:149;
        var type=vehicle ? Assembly.LoadFrom(file).GetType("ValheimVehicles.Patches.Character_Patch",true) : typeof(Character);
        var m=type.GetMethod("OnCollisionStay",BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
        var il=new DynamicMethod("inspectContacts",typeof(void),Type.EmptyTypes).GetILGenerator();
        var loader=typeof(PatchProcessor).Assembly.GetType("HarmonyLib.Internal.Patching.ILManipulator",true);
        using var source=Mono.Cecil.ModuleDefinition.ReadModule(m.Module.FullyQualifiedName);
        if(source.Mvid!=new Guid(vehicle?"a97e7d60-1119-4204-b2c4-4f74185d14a8":"b3cf4adf-0876-4019-8324-77f50fd4f5af") ||
           typeof(UnityEngine.Collision).Module.ModuleVersionId!=new Guid("cac413da-cc88-40e8-a163-a80118b45fbf"))
            throw new Exception("Contact implementation changed");
        var body=source.GetType(type.FullName).Methods.Single(x=>x.Name==m.Name).Body;
        const BindingFlags opts=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        var reader=Activator.CreateInstance(loader,opts,null,new object[]{body,false},null);
        var get=loader.GetMethod("GetInstructions",opts,null,new[]{typeof(ILGenerator),typeof(MethodBase)},null);
        var code=(System.Collections.Generic.List<CodeInstruction>)get.Invoke(reader,new object[]{il,m});
        foreach(int edit in new[]{0,site-1,site,site+1,site+5,site+7,finish-4,finish-3,finish,150,151,152}){
            var copy=code.Select(ins=>new CodeInstruction(ins)).ToList();
            if(edit==150)copy.RemoveAt(54);
            else if(edit==151)copy[finish].labels.Add(il.DefineLabel());
            else if(edit==152)copy[60]=new CodeInstruction(OpCodes.Ret);
            else if(edit!=0)copy[edit]=new CodeInstruction(OpCodes.Nop);
            var result=ContactBuffer.Rewrite(copy).ToList();
            if(edit!=0){
                if(ContactBuffer.Installed || !result.SequenceEqual(copy))throw new Exception("Bad contact guard "+edit);
                continue;
            }
            if(!ContactBuffer.Installed || result.Count!=code.Count+1 ||
               !(result[site].operand is MethodInfo read) || read.Name!="Read" ||
               read.ReturnType!=typeof(UnityEngine.ContactPoint[]) ||
               read.GetParameters()[0].ParameterType!=typeof(UnityEngine.Collision) ||
               !(result[finish].operand is MethodInfo end) || end.Name!="End")
                throw new Exception("Contact buffer signature");
            for(int i=0;i<code.Count;i++){
                if(i==site)continue;
                var x=result[i>=finish?i+1:i];
                if(x.opcode!=code[i].opcode || !Equals(x.operand,code[i].operand) ||
                    !x.labels.SequenceEqual(code[i].labels) || !x.blocks.SequenceEqual(code[i].blocks))
                    throw new Exception("Unexpected grounding instruction "+i);
            }
        }
        System.Console.WriteLine(type.Name+" preserved the grounding loop and rejected 11 changed contact paths.");
    }
    static void Shortcut(string file){
        var typeName=file.EndsWith("TeleportBoats.dll") ? "TeleportBoats.BoatShortcutInput" : "TeleportCarts.CartShortcutInput";
        var m=Assembly.LoadFrom(file).GetType(typeName,true).GetMethod("TrySuppress",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static);
        var loader=typeof(PatchProcessor).Assembly.GetType("HarmonyLib.Internal.Patching.ILManipulator",true);
        using var source=Mono.Cecil.ModuleDefinition.ReadModule(file);
        var body=source.GetType(typeName).Methods.Single(x=>x.Name=="TrySuppress").Body;
        const BindingFlags opts=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        var helper=Activator.CreateInstance(loader,opts,null,new object[]{body,false},null);
        var get=loader.GetMethod("GetInstructions",opts,null,new[]{typeof(ILGenerator),typeof(MethodBase)},null);
        var il=new DynamicMethod("inspectGate",typeof(void),Type.EmptyTypes).GetILGenerator();
        var original=(System.Collections.Generic.List<CodeInstruction>)get.Invoke(helper,new object[]{il,m});
        foreach(int damage in new[]{0,1,2,3,4,5,6,7,8,9}){
            var code=original.Select(x=>new CodeInstruction(x)).ToList();
            if(damage==1)code[19].operand=null;
            if(damage==2)code[23].operand=code[19].operand;
            if(damage==3)code[46].labels.Clear();
            if(damage==4)code[25].labels.Add(il.DefineLabel());
            if(damage==5)code[43].operand=il.DefineLabel();
            if(damage==6)code[19].opcode=OpCodes.Ldftn;
            if(damage==7)code[22].opcode=OpCodes.Ldftn;
            if(damage==8)code[23].operand=typeof(object).GetMethod("ToString",Type.EmptyTypes);
            if(damage==9)code[18].operand=typeof(string).GetProperty("Length").GetGetMethod();
            if(InputNames.DeferIdleReads(code)!=(damage==0))throw new Exception("Invalid decision for "+typeName+" "+damage);
            if(damage!=0)continue;
            var order=Enumerable.Range(0,17).Concat(Enumerable.Range(25,21)).Concat(Enumerable.Range(17,8)).Concat(Enumerable.Range(46,139)).ToArray();
            for(int j=0;j<order.Length;j++){
                var before=original[order[j]];
                if(code[j].opcode!=before.opcode || !Equals(code[j].operand,before.operand))throw new Exception("Unexpected gate edit");
            }
            foreach(int site in new[]{31,33,35})
                if(!code[38].labels.Contains((Label)code[site].operand))throw new Exception("Key read bypass");
            if(code[37].opcode!=OpCodes.Ret || code[46].labels.Count!=0)throw new Exception("Unexpected gate return");
        }
        var first=InputNames.Rewrite(original.Select(x=>new CodeInstruction(x)),m).ToList();
        if(first.Count!=original.Count || InputNames.Replaced!=3)throw new Exception("Unmatched shortcut "+typeName);
        var late=original.Select(x=>new CodeInstruction(x)).ToList();
        if(!ReferenceEquals(InputNames.Rewrite(late,m),late) || InputNames.Replaced!=0)
            throw new Exception("Reapplied shortcut after owner change "+typeName);
        System.Console.WriteLine(typeName+" retained all three active branches, rejected nine modified layouts and declined a rebuild.");
    }
    static void Equipment(){
        var m=typeof(VisEquipment).GetMethod("UpdateLodgroup",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly);
        var il=new DynamicMethod("inspectEquipment",typeof(void),Type.EmptyTypes).GetILGenerator();
        var loader=typeof(PatchProcessor).Assembly.GetType("HarmonyLib.Internal.Patching.ILManipulator",true);
        using var source=Mono.Cecil.ModuleDefinition.ReadModule(m.Module.FullyQualifiedName);
        if(source.Mvid!=new Guid("b3cf4adf-0876-4019-8324-77f50fd4f5af") ||
           typeof(UnityEngine.LOD).Module.ModuleVersionId!=new Guid("f3cbccc0-a7a6-4989-ab38-1135c726b330"))
            throw new Exception("Unknown body");
        var body=source.GetType("VisEquipment").Methods.Single(x=>x.Name==m.Name).Body;
        const BindingFlags opts=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        var helper=Activator.CreateInstance(loader,opts,null,new object[]{body,false},null);
        var get=loader.GetMethod("GetInstructions",opts,null,new[]{typeof(ILGenerator),typeof(MethodBase)},null);
        var code=(System.Collections.Generic.List<CodeInstruction>)get.Invoke(helper,new object[]{il,m});
        var rejected=0;
        foreach(int edit in new[]{0,7,8,9,10,22,32,42,47,67,68,69,70,71,72,73,74,78,79,80,81,82}){
            var copy=code.Select(ins=>new CodeInstruction(ins)).ToList();
            if(edit==80)copy.RemoveAt(17);
            else if(edit==81)copy[73].labels.Add(il.DefineLabel());
            else if(edit==82)copy[8].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
            else if(edit!=0)copy[edit]=new CodeInstruction(OpCodes.Nop);
            EquipmentLists.NeedsReview=false;
            var list=EquipmentLists.Rewrite(copy).ToList();
            if(!EquipmentLists.NeedsReview)throw new Exception("Equipment patch requires a new owner review");
            if(edit!=0){
                if(EquipmentLists.Installed || !list.SequenceEqual(copy))throw new Exception("Bad equipment guard "+edit);
                ++rejected;continue;
            }
            if(!EquipmentLists.Installed || list.Count!=82 || !(list[8].operand is MethodInfo take) ||
               take.Name!="Take" || list[9].opcode!=OpCodes.Nop || list[74].opcode!=OpCodes.Ldloc_1 ||
               list[32].opcode!=OpCodes.Ldloc_0 || !(list[33].operand is MethodInfo nested) ||
               nested.Name!="Nested" || nested.ReturnType!=typeof(UnityEngine.LOD[]) ||
               nested.GetParameters()[0].ParameterType!=typeof(UnityEngine.LODGroup) ||
               nested.GetParameters()[1].ParameterType!=take.ReturnType ||
               !(list[75].operand is MethodInfo done) || done.Name!="Publish" ||
               take.ReturnType!=typeof(System.Collections.Generic.List<UnityEngine.Renderer>) ||
               take.GetParameters()[0].ParameterType!=typeof(UnityEngine.GameObject) ||
               done.GetParameters()[0].ParameterType!=take.ReturnType || done.GetParameters()[1].ParameterType!=typeof(UnityEngine.LOD[]) ||
               done.ReturnType!=typeof(UnityEngine.Renderer[]))throw new Exception("Equipment list signature");
            for(int i=0;i<code.Count;++i){
                if(i==8 || i==9 || i==32 || i==73)continue;
                var x=list[i+(i>73?2:i>32?1:0)];
                if(x.opcode!=code[i].opcode || !Equals(x.operand,code[i].operand) ||
                   !x.labels.SequenceEqual(code[i].labels) || !x.blocks.SequenceEqual(code[i].blocks))
                    throw new Exception("Unexpected equipment instruction "+i);
            }
        }
        System.Console.WriteLine($"Equipment guard preserved traversal, nested membership and assignment. Rejected {rejected} invalid paths.");
    }
    static int Check(string file){
        var type=Assembly.LoadFrom(file).GetType("MagicPlugin.Plugin",true);
        var m=type.GetMethod("Update",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly);
        var il=new DynamicMethod("inspect",typeof(void),Type.EmptyTypes).GetILGenerator();
        var loader=typeof(PatchProcessor).Assembly.GetType("HarmonyLib.Internal.Patching.ILManipulator",true);
        using var source=Mono.Cecil.ModuleDefinition.ReadModule(file);
        var body=source.GetType(type.FullName).Methods.Single(x=>x.Name=="Update").Body;
        const BindingFlags opts=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        var helper=Activator.CreateInstance(loader,opts,null,new object[]{body,false},null);
        var get=loader.GetMethod("GetInstructions",opts,null,new[]{typeof(ILGenerator),typeof(MethodBase)},null);
        var code=(System.Collections.Generic.List<CodeInstruction>)get.Invoke(helper,new object[]{il,m});
        SummonInput.Target=m;
        SummonInput.Binding=type.GetField("_unSummonKey");
        var rejected=0;
        var checkedArms=0;
        foreach(int edit in new[]{0,1,2,3,4,5,6,7,8,9}){
            var copy=code.Select(ins=>new CodeInstruction(ins)).ToList();
            if(edit==1){
                copy[8].opcode=OpCodes.Brtrue_S;
                copy[59].opcode=OpCodes.Leave_S;
            }
            if(edit==2)copy[8].operand=il.DefineLabel();
            if(edit==3)copy[59].operand=il.DefineLabel();
            if(edit==4)copy[65].labels.Clear();
            if(edit==5)copy[66].operand=null;
            if(edit==6)copy[55].operand=null;
            if(edit==7)copy[47].blocks.Clear();
            if(edit==8)copy[67].operand=null;
            if(edit==9)copy.RemoveAt(200);
            SummonInput.NeedsReview=false;
            var list=SummonInput.Rewrite(copy,il).ToList();
            if(!SummonInput.NeedsReview)throw new Exception("Input patch requires a new owner review");
            if(edit>1){
                if(SummonInput.Installed || list.Count!=copy.Count)throw new Exception("Accepted an invalid command path "+edit);
                ++rejected;continue;
            }
            if(!SummonInput.Installed || list.Count!=219 || !Equals(list[10].operand,SummonInput.Binding) ||
                !list[10].labels.Contains((Label)list[8].operand) || (list[11].operand as MethodInfo)?.Name!="Quiet" ||
                list[12].opcode!=OpCodes.Brtrue || !list[68].labels.Contains((Label)list[12].operand) ||
                !list[68].labels.Contains((Label)list[62].operand) || (list[68].operand as MethodInfo)?.Name!="Resume" ||
                (list[13].operand as MethodInfo)?.Name!="GetAllCharacters" ||
                (list[58].operand as MethodInfo)?.Name!="UnSummon" || (list[71].operand as MethodInfo)?.Name!="GetDoodadController")
                throw new Exception("Broken continuation");
            for(int i=0;i<code.Count;i++){
                var p=list[i+(i<10?0:i<65?3:4)];
                if((i!=8 && i!=59 && p.opcode!=code[i].opcode) || !Equals(p.operand,code[i].operand) ||
                    p.blocks.Count!=code[i].blocks.Count)throw new Exception("Changed instruction "+i);
            }
            checkedArms++;
        }
        System.Console.WriteLine($"Loader check preserved {code.Count} original instructions in {checkedArms} encodings and rejected {rejected} invalid paths.");
        return checkedArms==2 && rejected==8?0:1;
    }
}
