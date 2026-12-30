using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using OathforgePerformance;

internal static class FieldPolicyTests
{
    const string community="MidnightsFX.ValheimCommunityPatch";
    static int passed;
    static void Check(bool value,string message){
        if(!value)throw new Exception(message);
        ++passed;
    }
    // Use the helpers actually called by the rewritten loop, with an ordinary
    // object as the prefab. No game instance, Harmony installation or ZDO required.
    static void TraderCallbacks()
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
        var type=typeof(TraderScan);
        var duplicate=type.GetMethod("Duplicate",flags);
        var remember=type.GetMethod("Remember",flags);
        var interact=type.GetMethod("BeforeInteraction",flags);
        var active=type.GetField("active",flags);
        var prior=TraderScan.Report();
        var saved=new[]{"active","repeats","possible","eligible","checkedRows"}
            .Select(name=>type.GetField(name,flags)).ToDictionary(f=>f,f=>f.GetValue(null));
        var item=new object();
        void Record(TraderScan.Pass pass)=>remember.Invoke(null,new object[]{pass,item,123});
        bool Hit(TraderScan.Pass pass,int original=123)=>
            (bool)duplicate.Invoke(null,new object[]{pass,item,original,123});
        try{
            active.SetValue(null,true);
            var alias=new TraderScan.Pass();
            Record(alias);
            active.SetValue(null,false);
            var disabled=TraderScan.Report();
            Check(!Hit(alias) && !alias.Retired && TraderScan.Report()==disabled,"inactive route cannot use cached negatives");
            active.SetValue(null,true);
            Check(!Hit(null),"missing solo pass cannot reuse");
            Check(Hit(alias),"eligible name use before migration");
            Check(!Hit(alias,456) && alias.Retired,"changed alias retires pass before reuse");
            Record(alias);
            Check(!Hit(alias) && !alias.Seen(item,123,123),"migration ends reuse for the entire pass");

            var pass=new TraderScan.Pass();
            Record(pass);
            Check(Hit(pass),"eligible name use before interaction");
            interact.Invoke(null,new object[]{pass});
            Record(pass);
            Check(pass.Retired && !Hit(pass) && !pass.Seen(item,123,123),"interaction ends reuse");
            pass.Reset();
            Check(pass.Retired,"reset cannot revive retired pass");
            var fresh=new TraderScan.Pass();
            Record(fresh);
            Check(!fresh.Retired && Hit(fresh),"fresh pass isolated");
        }finally{
            foreach(var field in saved)field.Key.SetValue(null,field.Value);
        }
        Check(TraderScan.Report()==prior,"restored trader state and counters");
    }
    static int Main()
    {
        try{
            var path=Path.GetFullPath(Path.Combine(Environment.CurrentDirectory,
                @"MidnightMods-ValheimCommunityPatch\ValheimCommunityPatch.dll"));
            var vcp=Assembly.LoadFrom(path);
            Check(vcp.ManifestModule.ModuleVersionId==new Guid("e276780a-b3ae-428d-8b2b-e4008422f368"),"Unexpected fixture");
            var type=vcp.GetType("ValheimCommunityPatch.Patches.Performance.ZdoReadLookupPatch",true);
            var hook=AccessTools.DeclaredMethod(type,"AccessorTranspiler");
            Check(hook!=null,"Missing VCP hook");
            Patch Entry(MethodInfo m,string owner)=>new Patch(m,0,owner,400,Array.Empty<string>(),Array.Empty<string>(),false,false,null);
            var proper=new[]{Entry(hook,community)};
            var another=new[]{Entry(hook,"unsupported")};
            var otherName=new[]{Entry(AccessTools.DeclaredMethod(typeof(FieldPolicyTests),nameof(Main)),community)};
            var none=Array.Empty<Patch>();
            var only=new Patches(none,none,proper,none,none);
            Check(!ObjectReads.CommunityRead(only),"Old strict pin accepted a different build");
            Check(CompatibilityReport.ObservedAccessor(only),"0.53.0 diagnostic missing");
            Check(CompatibilityReport.Owners(only)=="Valheim Community Patch","Owner unavailable");
            foreach(var invalid in new Patches[]{
                null,new Patches(none,none,none,none,none),
                new Patches(none,none,another,none,none),new Patches(none,none,otherName,none,none),
                new Patches(none,none,new[]{proper[0],another[0]},none,none),
                new Patches(another,none,proper,none,none),new Patches(none,another,proper,none,none),
                new Patches(none,none,proper,another,none),new Patches(none,none,proper,none,another)})
                Check(!CompatibilityReport.ObservedAccessor(invalid),"Mixed or unknown owner");
            foreach(var owner in new[]{null,"","unknown","\r\n","file://user/example","tester@example.invalid",new string('z',8192)})
                Check(CompatibilityReport.Owner(owner)=="another plugin","Untrusted log text");
            var raft=new[]{Entry(hook,"zolantris.ValheimRAFT")};
            Check(CompatibilityReport.Owners(new Patches(raft,none,proper,none,none))==
                "Valheim Community Patch, ValheimRAFT","Mixed grounding owner summary");
            Check(CompatibilityReport.Blocked(hook,only).Contains("ZdoReadLookupPatch.AccessorTranspiler"),"Call site missing");
            Check(CompatibilityReport.Owner("oathforge.dungeons.local.forest")=="Oathforge Dungeons","Solo Dungeons owner");
            Check(CompatibilityReport.Owner("oathforge.dungeons.local.forest.extra")=="another plugin","Dungeons lookalike");
            Check(CompatibilityReport.Summary(18,10).Contains("active=18 skipped=10"),"Installation summary");
            Check(!CompatibilityReport.Summary(7,0).Contains("Skipped lines"),"No false skips");
            var setter=vcp.GetType("ValheimCommunityPatch.Patches.Performance.ZdoPrefabIndexPatch+SetPrefabHook",true);
            var pre=AccessTools.DeclaredMethod(setter,"Prefix");
            var post=AccessTools.DeclaredMethod(setter,"Postfix");
            var ver=new System.Version(0,53,0);
            var mvid=vcp.ManifestModule.ModuleVersionId;
            Check(SetterProof.Pair(ver,mvid),"current VCP");
            var newer=new Guid("332c9754-65d6-4d14-a082-864d33c7d230");
            Check(SetterProof.Pair(new System.Version(0,53,1),newer),"compatible patch review");
            Check(!SetterProof.Pair(ver,newer),"wrong current binary");
            Check(!SetterProof.Pair(new System.Version(0,53,1),mvid),"mismatched later release");
            Check(!SetterProof.Pair(new System.Version(0,54,0),newer),"unreviewed series");
            Check(!SetterProof.Pair(new System.Version(0,53,1),Guid.Empty),"empty identity");
            var inputs=new Dictionary<MethodBase,List<CodeInstruction>>();
            foreach(var m in new[]{pre,post,AccessTools.DeclaredMethod(setter.DeclaringType,"Track"),
                                                    AccessTools.DeclaredMethod(setter.DeclaringType,"Untrack")})
                inputs.Add(m,PatchProcessor.GetOriginalInstructions(m));
            var initializer=setter.DeclaringType.TypeInitializer;
            inputs.Add(initializer,PatchProcessor.GetOriginalInstructions(initializer));
            bool Valid()=>SetterProof.Review(ver,pre,post,m=>inputs[m],EpicProof.Clean);
            Check(Valid(),"Current setter prefix, postfix, index or cleanup declined");
            Check(!SetterProof.Review(ver,post,pre,m=>inputs[m],EpicProof.Clean),"swapped roles");
            foreach(var f in inputs){
                Check(!SetterProof.Review(ver,pre,post,m=>inputs[m],v=>!Equals(v,f.Key)),"competing owner "+f.Key);
                for(int i=0;i<(f.Key==initializer?4:f.Value.Count);i++){
                    var op=f.Value[i];
                    f.Value[i]=new CodeInstruction(System.Reflection.Emit.OpCodes.Nop);
                    Check(!Valid(),"unexpected instruction "+i+" in "+f.Key.Name);
                    f.Value[i]=op;
                    if(op.operand!=null){
                        var operand=op.operand;
                        op.operand=null;
                        Check(!Valid(),"unexpected operand "+i+" in "+f.Key.Name);
                        op.operand=operand;
                    }
                }
            }
            var setup=inputs[initializer];
            var final=setup[setup.Count-1];
            setup[setup.Count-1]=setup[1];
            Check(!Valid(),"Unexpected reinitialization");
            setup[setup.Count-1]=final;
            Check(Valid(),"restored expected proof");
            var traders=Assembly.LoadFrom(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path),
                @"..\shudnal-TradersExtended\TradersExtended.dll")));
            var normalize=traders.GetType("TradersExtended.TradersExtended",true).GetMethod("TraderName",
                BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public,null,new[]{typeof(string)},null);
            var verified=new HashSet<MethodBase>();
            Check(TraderScan.PlainNames(normalize,m=>EpicProof.Clean(m)&&verified.Add(m)) &&
                  verified.Count==4,"Current trader filter and string dependencies");
            foreach(var member in verified)
                Check(!TraderScan.PlainNames(normalize,m=>!Equals(member,m)),"Modified filter or name observer");
            Check(!TraderScan.PlainNames(null,m=>true),"Missing trader helper");
            Check(!TraderScan.PlainNames(pre,m=>true),"Wrong trader module");
            Check(!OathforgeAdaptive.Recovery.Enabled && !SetterProof.Live(pre,post),
                "disabled recovery declines the live setter route");
            TraderCallbacks();
            System.Console.WriteLine(passed+" compatibility and logging checks passed");
            return 0;
        }catch(Exception ex){System.Console.Error.WriteLine(ex.GetBaseException());return 1;}
    }
}
