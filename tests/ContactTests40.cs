using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using OathforgePerformance;
using UnityEngine;

static class ContactTests40
{
    const string Vcp="MidnightsFX.ValheimCommunityPatch", Raft="zolantris.ValheimRAFT";
    static int checks;
    static void Check(bool valid,string why){if(!valid)throw new Exception(why);checks++;}
    static Patch Hook(MethodInfo m,string owner)=>new Patch(m,0,owner,400,Array.Empty<string>(),Array.Empty<string>(),false,false,null);

    // Execute the real branch and lease locals in isolation. The stand-in
    // replaces only the three calls, without constructing an engine Collision.
    sealed class Fake
    {
        internal ContactPoint[] direct=new ContactPoint[2], lease;
        internal int calls;
    }
    static ContactPoint[] returned;
    static ContactPoint[] Read(Fake row){row.calls++;return row.direct;}
    static ContactPoint[] Borrow(Fake row)=>row.lease;
    static void Return(ContactPoint[] a)=>returned=a;
    static void Branches(List<CodeInstruction> input)
    {
        var method=new DynamicMethod("ReadScopedContacts",typeof(ContactPoint[]),new[]{typeof(Fake)},typeof(ContactTests40),true);
        var il=method.GetILGenerator();
        il.DeclareLocal(typeof(ContactPoint[]));
        var a=ContactRoute40.Insert(input,il);
        Check(a.Count==136 && input[18].labels.Count==0 && input[19].labels.Count==0,"source changed");
        Check(a[26].Calls(AccessTools.PropertyGetter(typeof(Collision),"contacts")) &&
              a[27].opcode==OpCodes.Stloc_0 && a[134].opcode==OpCodes.Ldc_I4_0 && a[135].opcode==OpCodes.Ret,"loop boundaries");
        for(int i=0;i<126;i++){
            var op=a[i+(i<18?0:i<124?8:10)];
            Check(op.opcode==input[i].opcode && Equals(op.operand,input[i].operand),"changed original "+i);
        }
        il.Emit(OpCodes.Ldarg_0);
        foreach(var i in Enumerable.Range(18,10).Concat(new[]{132,133})){
            var op=a[i];
            foreach(var label in op.labels)il.MarkLabel(label);
            if(op.operand is LocalBuilder local)il.Emit(op.opcode,local);
            else if(op.operand is Label branch)il.Emit(op.opcode,branch);
            else if(i==26)il.Emit(OpCodes.Call,AccessTools.DeclaredMethod(typeof(ContactTests40),nameof(Read)));
            else if(i==19 || i==133){
                var name=i==19?nameof(Borrow):nameof(Return);
                Check(op.Calls(AccessTools.DeclaredMethod(typeof(ContactRoute40),name)),"unexpected helper");
                il.Emit(OpCodes.Call,AccessTools.DeclaredMethod(typeof(ContactTests40),name));
            }else if(op.operand==null)il.Emit(op.opcode);
            else throw new Exception("Unexpected contact branch");
        }
        il.Emit(OpCodes.Ldloc_0);il.Emit(OpCodes.Ret);
        var run=(Func<Fake,ContactPoint[]>)method.CreateDelegate(typeof(Func<Fake,ContactPoint[]>));
        var fake=new Fake();
        Check(ReferenceEquals(run(fake),fake.direct) && fake.calls==1 && returned==null,"getter fallback");
        fake.lease=new ContactPoint[2];
        Check(ReferenceEquals(run(fake),fake.lease) && fake.calls==1 && returned==fake.lease,"lease branch");
        fake.lease=null;
        Check(ReferenceEquals(run(fake),fake.direct) && fake.calls==2 && returned==null,"stale lease");
    }
    static int Main()
    {
        try{
            var folder=Environment.CurrentDirectory;
            var vehicles=Assembly.LoadFrom(Path.Combine(folder,@"zolantris-ValheimRAFT\ValheimVehicles.dll"));
            var vcp=Assembly.LoadFrom(Path.Combine(folder,@"MidnightMods-ValheimCommunityPatch\ValheimCommunityPatch.dll"));
            var pre=AccessTools.DeclaredMethod(vehicles.GetType("ValheimVehicles.Patches.Character_Patch",true),"OnCollisionStay");
            var edit=AccessTools.DeclaredMethod(vcp.GetType("ValheimCommunityPatch.Patches.Performance.CollisionContactsAllocPatch",true),
                "CharacterOnCollisionStayTranspiler");
            var game=AccessTools.DeclaredMethod(typeof(Character),"OnCollisionStay",new[]{typeof(Collision)});
            var p=Hook(pre,Raft);var t=Hook(edit,Vcp);
            var none=Array.Empty<Patch>();var first=new[]{p};var last=new[]{t};
            var expected=new Patches(first,none,last,none,none);
            var deps=ContactRoute40.Review(game,expected,EpicProof.Clean);
            Check(deps?.Length==6,"current vehicle contact proof");
            foreach(var dep in deps.Concat(new[]{pre}))
                Check(ContactRoute40.Review(game,expected,m=>!Equals(m,dep))==null,"unexpected owner "+dep.Name);
            foreach(var invalid in new Patches[]{
                null,new Patches(none,none,last,none,none),new Patches(first,none,none,none,none),
                new Patches(new[]{Hook(pre,"other")},none,last,none,none),
                new Patches(first,none,new[]{Hook(edit,"other")},none,none),
                new Patches(new[]{Hook(edit,Raft)},none,last,none,none),
                new Patches(first,none,new[]{Hook(pre,Vcp)},none,none),
                new Patches(new[]{p,p},none,last,none,none),new Patches(first,none,new[]{t,t},none,none),
                new Patches(first,last,last,none,none),new Patches(first,none,last,first,none),
                new Patches(first,none,last,none,first)})
                Check(!ContactRoute40.Pair(invalid),"unknown owner set");
            var raw=new PatchInfo{prefixes=first,transpilers=last};
            Check(ContactRoute40.Same(raw,p,t),"known registration");
            Check(!ContactRoute40.Same(raw,p,Hook(edit,Vcp)) && !ContactRoute40.Same(raw,Hook(pre,Raft),t),"replacement registration");
            Check(!ContactRoute40.Same(raw,null,null) && !ContactRoute40.Same(null,p,t),"missing or borrowed owners");
            raw.finalizers=last;
            Check(!ContactRoute40.Same(raw,p,t),"late finalizer");
            var instructions=PatchProcessor.GetOriginalInstructions(pre);
            var against=PatchProcessor.GetOriginalInstructions(pre);
            Check(ContactRoute40.Match(instructions,against),"current grounding loop");
            for(int i=0;i<instructions.Count;i++){
                var bad=instructions.Select(op=>new CodeInstruction(op)).ToList();
                bad[i].opcode=OpCodes.Throw;
                Check(!ContactRoute40.Match(bad,against),"changed operation "+i);
                if(instructions[i].operand!=null){
                    bad[i]=new CodeInstruction(instructions[i]){operand=null};
                    Check(!ContactRoute40.Match(bad,against),"changed operand "+i);
                }
            }
            Branches(instructions);
            var pool=new ContactRoute40.Pool();
            for(int i=-2;i<=20;i++){
                var item=pool.Take(i);
                if(i<1 || i>16){Check(item==null,"out of bounds");continue;}
                Check(item?.Length==i && pool.Take(i)==null,"reentrant slot");
                pool.Put(null);
                Check(pool.Take(i)==null,"fallback returned an array");
                pool.Put(item);
                Check(ReferenceEquals(item,pool.Take(i)),"fresh lease");
            }
            System.Console.WriteLine(checks+" RAFT and VCP contact checks passed");
            return 0;
        }catch(Exception e){System.Console.Error.WriteLine(e.GetBaseException());return 1;}
        finally{returned=null;ContactRoute40.Stop();}
    }
}
