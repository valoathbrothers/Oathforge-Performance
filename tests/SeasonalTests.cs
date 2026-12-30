using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using OathforgePerformance;

static class SeasonalTests
{
    static int tests,constructors;
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);++tests;}
    // Stand-in for newobj and ldfld so the inserted stack and both branches
    // can execute under Mono without invoking game or Unity callbacks.
    sealed class Row
    {
        public readonly List<string> Values;
        public Row(string text){++constructors;Values=text.Split(new[]{','}).ToList();}
    }
    static void Save(List<string> list,string text)=>SeasonalNames.Learn(text,list);
    static void Branches(List<CodeInstruction> source)
    {
        var method=new DynamicMethod("ReadNames",typeof(List<string>),new[]{typeof(string)},typeof(SeasonalTests),true);
        var il=method.GetILGenerator();
        var code=SeasonalRoute.Insert(source,il);
        Check(code.Count==source.Count+10 && source[13].labels.Count==0,"original code changed");
        Check(code[8].opcode==OpCodes.Br && code[18].operand==source[11].operand &&
              code[19].operand==source[12].operand && code[23].labels.Count==1,"branch layout");
        var reader=AccessTools.DeclaredMethod(typeof(SeasonalRoute),"Names");
        var save=AccessTools.DeclaredMethod(typeof(SeasonalRoute),"Capture");
        int helpers=0;
        il.Emit(OpCodes.Ldarg_0);
        for(int i=11;i<=23;i++){
            var op=code[i];
            foreach(var label in op.labels)il.MarkLabel(label);
            if(i==23){il.Emit(OpCodes.Ret);break;}
            if(op.operand is LocalBuilder slot)il.Emit(op.opcode,slot);
            else if(op.operand is Label mark)il.Emit(op.opcode,mark);
            else if(op.opcode==OpCodes.Newobj)il.Emit(op.opcode,typeof(Row).GetConstructor(new[]{typeof(string)}));
            else if(op.opcode==OpCodes.Ldfld)il.Emit(op.opcode,typeof(Row).GetField("Values"));
            else if(op.Calls(reader)){il.Emit(OpCodes.Call,AccessTools.DeclaredMethod(typeof(SeasonalNames),"Reuse"));helpers++;}
            else if(op.Calls(save)){il.Emit(OpCodes.Call,AccessTools.DeclaredMethod(typeof(SeasonalTests),"Save"));helpers++;}
            else if(op.operand==null)il.Emit(op.opcode);
            else throw new Exception("Unexpected injected operand");
        }
        Check(helpers==2,"unmatched helpers");
        var read=(Func<string,List<string>>)method.CreateDelegate(typeof(Func<string,List<string>>));
        SeasonalNames.Enable();
        try{
            var key="Beech1, Beech1,,wood,";
            var first=read(key);
            first.Clear();
            var second=read(key);
            Check(constructors==1 && second.SequenceEqual(key.Split(',')),"miss or hit changed list");
            Check(!ReferenceEquals(second,read(key)) && constructors==1,"reused list identity");
            Check(read("new").Single()=="new" && constructors==2,"missed edit");
            Check(read(key).Count==5 && constructors==3,"missed revert");
            SeasonalNames.Clear();
            Check(read(key).Count==5 && constructors==4,"failed to fall back");
            SeasonalNames.Enable();
            foreach(var mismatch in new[]{new[]{"Beech1"},new[]{"Beech1"," Beech1",null,"wood",""},
                    new[]{key},new[]{"Beech1"," Beech1","","wood"},new[]{"Beech1"," Beech1","","wood"," "}}){
                SeasonalNames.Learn(key,mismatch.ToList());
                Check(SeasonalNames.Reuse(key)==null,"mismatched parse accepted");
            }
        }finally{SeasonalNames.Clear();}
    }
    static int Main()
    {
        try{
            var path=Path.GetFullPath(Path.Combine(Environment.CurrentDirectory,
                @"RustyMods-Seasonality\Seasonality.dll"));
            var a=Assembly.LoadFrom(path);
            var awake=AccessTools.DeclaredMethod(a.GetType("Seasonality.RandomColors",true),"Awake",Type.EmptyTypes);
            var body=PatchProcessor.GetOriginalInstructions(awake);
            var ctor=(ConstructorInfo)body[11].operand;
            var init=PatchProcessor.GetOriginalInstructions(ctor);
            MethodBase[] Review(List<CodeInstruction> b,List<CodeInstruction> i,MethodBase deny=null)=>
                SeasonalRoute.Proof(awake,b,c=>c.Equals(ctor)?i:null,m=>!Equals(m,deny) && EpicProof.Clean(m));
            var deps=Review(body,init);
            Check(deps?.Length==9 && SeasonalRoute.Unchanged(deps),"current seasonal contract");
            foreach(var dep in deps)Check(Review(body,init,dep)==null,"unexpected owner on "+dep.Name);
            foreach(var set in new[]{body,init}){
                for(int n=0;n<set.Count;n++){
                    var edit=set.Select(c=>new CodeInstruction(c)).ToList();
                    edit[n].opcode=OpCodes.Throw;
                    Check((set==body?Review(edit,init):Review(body,edit))==null,"accepted opcode "+n);
                }
            }
            foreach(int n in new[]{9,10,11,12,14,15,16,17,18}){
                var edit=body.Select(c=>new CodeInstruction(c)).ToList();
                edit[n].operand=null;
                Check(Review(edit,init)==null,"accepted operand "+n);
            }
            foreach(int n in new[]{1,6,9,11,12,13}){
                var edit=init.Select(c=>new CodeInstruction(c)).ToList();
                edit[n].operand=n==9?(object)(sbyte)59:null;
                Check(Review(body,edit)==null,"accepted constructor change "+n);
            }
            Branches(body);
            if(Environment.GetEnvironmentVariable("OATHFORGE_MONO_GUARD")== "1"){
                var key=String.Join(",",Enumerable.Range(0,22).Select(i=>"config_value_"+i));
                var values=new List<double>();
                for(int run=0;run<13;run++){
                    SeasonalNames.Enable();
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    for(int call=0;call<3872;call++){
                        if(!SeasonalRoute.Unchanged(deps))throw new Exception("Changed dependencies");
                        if(SeasonalNames.Reuse(key)==null)SeasonalNames.Learn(key,key.Split(',').ToList());
                    }
                    timer.Stop();
                    if(run>1)values.Add(timer.Elapsed.TotalMilliseconds);
                }
                SeasonalNames.Clear();
                System.Console.WriteLine("Local owner checks and parsing median ms "+values.OrderBy(v=>v).ElementAt(5));
            }
            System.Console.WriteLine(tests+" seasonal compatibility and branch checks passed");
            return 0;
        }catch(Exception e){System.Console.Error.WriteLine(e.GetBaseException());return 1;}
    }
}
