using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using OathforgePerformance;

static class PackGuardTests
{
    static int count;
    static void Check(bool ok){if(!ok)throw new Exception("Pack ownership case "+count);++count;}
    static void Example(){}
    static ILGenerator Fresh()=>new DynamicMethod("unit",typeof(void),Type.EmptyTypes).GetILGenerator();

    static List<CodeInstruction> Body(int length,int from,int dest,int filler=0,bool wide=false)
    {
        var g=Fresh();
        for(int i=0;i<filler;++i)g.DefineLabel();
        var end=g.DefineLabel();
        var code=new List<CodeInstruction>();
        for(int i=0;i<length;++i)
        {
            var c=i==from?new CodeInstruction(wide?OpCodes.Br:OpCodes.Br_S,end):new CodeInstruction(OpCodes.Nop);
            if(i==dest)c.labels.Add(end);
            code.Add(c);
        }
        return code;
    }
    static void Owners()
    {
        BindingFlags options=BindingFlags.Static|BindingFlags.NonPublic;
        var other=typeof(PackGuardTests).GetMethod(nameof(Example),options);
        var none=Array.Empty<Patch>();
        Patch Ticket(MethodInfo m,string id)=>new Patch(m,0,id,400,Array.Empty<string>(),Array.Empty<string>(),false,false,null);
        foreach(string name in new[]{"SlotKeys","Horse","Focus"}){
            var edit=typeof(PackWork).GetMethod(name,options);
            var own=new[]{Ticket(edit,Plugin.Id)};
            var alien=new[]{Ticket(other,"example")};
            var clean=new Patches(none,none,own,none,none);
            Check(PackGuard.Exclusive(clean,edit));
            string pin=name=="Horse"?PackGuard.PinnedHorse:PackGuard.PinnedFocus;
            const MethodImplAttributes edge=MethodImplAttributes.NoInlining;
            Check(PackGuard.OwnedPin(name,pin,edge,clean)==(name!="SlotKeys"));
            Check(!PackGuard.OwnedPin(name,name=="Horse"?PackGuard.PinnedFocus:PackGuard.PinnedHorse,edge,clean));
            Check(!PackGuard.OwnedPin(name,pin,edge,null));
            Check(!PackGuard.OwnedPin(name,pin.Substring(1),edge,clean));
            for(int bit=0;bit<16;++bit)
                Check(!PackGuard.OwnedPin(name,pin,edge^(MethodImplAttributes)(1<<bit),clean));
            Check(!PackGuard.Exclusive(clean,other));
            Check(!PackGuard.Exclusive(clean,null));
            foreach(var bad in new Patches[]{null,new Patches(none,none,none,none,none),
                new Patches(alien,none,own,none,none),new Patches(none,alien,own,none,none),
                new Patches(none,none,own,alien,none),new Patches(none,none,own,none,alien),
                new Patches(none,none,new[]{own[0],own[0]},none,none),
                new Patches(none,none,new[]{own[0],alien[0]},none,none),
                new Patches(none,none,new[]{Ticket(other,Plugin.Id)},none,none),
                new Patches(none,none,new[]{Ticket(edit,"example")},none,none)})
            {
                Check(!PackGuard.Exclusive(bad,edit));
                Check(!PackGuard.OwnedPin(name,pin,edge,bad));
            }
            Check(!PackGuard.Allow(other,name,Body(40,1,30)));
            Check(!PackGuard.Allow(null,name,null));
        }
    }

    internal static void Run()
    {
        Check(PackGuard.PinnedHorse.Length==64 && PackGuard.PinnedFocus.Length==64 && PackGuard.PinnedHorse!=PackGuard.PinnedFocus);
        Owners();
        const string baseline="TherzieLibrary, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null";
        foreach(string tag in new[]{"1.0.0.0","1.0.1.0","1.0.17.0","1.0.1.1","1.1.1.0","2.0.0.0"}){
            var name=new AssemblyName(baseline.Replace("1.0.0.0",tag));
            Check(PackGuard.ReferenceIdentity(name,true)==
                  (name.Version.Major==1 && name.Version.Minor==0 && name.Version.Revision==0?baseline:name.FullName));
            Check(PackGuard.ReferenceIdentity(name,false)==name.FullName);
        }
        foreach(var input in new[]{"Other","TherzieLibraryClone","therzielibrary"}){
            var name=new AssemblyName(baseline.Replace("TherzieLibrary",input).Replace("1.0.0.0","1.0.1.0"));
            Check(PackGuard.ReferenceIdentity(name,true)==name.FullName);
        }
        // Inspect metadata only, without constructing Unity objects.
        var unity=typeof(UnityEngine.Object);
        var eq=unity.GetMethod("op_Equality",new[]{unity,unity});
        var ne=unity.GetMethod("op_Inequality",new[]{unity,unity});
        var component=typeof(UnityEngine.Component);
        var game=component.GetProperty("gameObject").GetGetMethod();
        var ui=Assembly.Load("UnityEngine.UI").GetType("UnityEngine.EventSystems.EventSystem",true);
        var current=ui.GetProperty("current").GetGetMethod();
        Check(PackGuard.LookupShape(game,eq,true));
        Check(PackGuard.LookupShape(current,ne,false));
        foreach(var get in new[]{null,game,current,component.GetProperty("transform").GetGetMethod(),
                                   typeof(PackGuardTests).GetMethod(nameof(Example),BindingFlags.Static|BindingFlags.NonPublic)})
            foreach(var equality in new[]{null,eq,ne,game,current})
                foreach(bool horse in new[]{true,false})
                    Check(PackGuard.LookupShape(get,equality,horse)==(horse?(get==game && equality==eq):(get==current && equality==ne)));
        Check(!PackGuard.Identical(null,null));
        Check(!PackGuard.Identical(new List<CodeInstruction>(),new List<CodeInstruction>()));
        foreach(int size in new[]{34,40,75}){
            var clean=Body(size,1,size-1);
            Check(PackGuard.Identical(clean,Body(size,1,size-1,11,true)));
            Check(!PackGuard.Identical(clean,Body(size-1,1,size-2)));
            for(int i=0;i<size;i++){
                var changed=Body(size,1,size-1);
                changed[i].opcode=OpCodes.Ldarg_1;
                Check(!PackGuard.Identical(clean,changed));
                changed=Body(size,1,size-1);
                changed[i].operand=42;
                Check(!PackGuard.Identical(clean,changed));
                changed=Body(size,1,size-1);
                changed[i].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
                Check(!PackGuard.Identical(clean,changed));
                changed=Body(size,1,size-1);
                changed[i].labels.Add((Label)changed[1].operand);
                Check(!PackGuard.Identical(clean,changed));
                if(i!=size-1)Check(!PackGuard.Identical(clean,Body(size,1,i)));
            }
            var branch=Body(size,1,size-1);
            branch[2]=new CodeInstruction(OpCodes.Brfalse_S,branch[1].operand);
            branch[3].labels.Add((Label)Body(size,1,7,6)[1].operand);
            branch[1].operand=branch[3].labels[0];
            var swap=new List<CodeInstruction>();
            foreach(var ins in branch)swap.Add(new CodeInstruction(ins));
            Check(PackGuard.Identical(branch,swap));
            object temp=swap[1].operand;swap[1].operand=swap[2].operand;swap[2].operand=temp;
            Check(!PackGuard.Identical(branch,swap));
            var locals=Fresh();
            var left=Body(size,1,size-1);var right=Body(size,1,size-1);
            left[0]=new CodeInstruction(OpCodes.Ldloc,locals.DeclareLocal(typeof(int)));
            right[0]=new CodeInstruction(OpCodes.Ldloc,Fresh().DeclareLocal(typeof(int)));
            Check(PackGuard.Identical(left,right));
            right[0].operand=locals.DeclareLocal(typeof(int));
            Check(!PackGuard.Identical(left,right));
            right[0].operand=Fresh().DeclareLocal(typeof(long));
            Check(!PackGuard.Identical(left,right));
        }
        System.Console.WriteLine("Pack ownership and instruction checks passed "+count);
    }
}
