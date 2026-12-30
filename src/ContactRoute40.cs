using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using System.Threading;
using BepInEx.Bootstrap;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using UnityEngine;

namespace OathforgePerformance
{
    // The reviewed RAFT prefix handles grounding itself and returns false.
    // The community patch's separate rewrite of the game body stays installed.
    // Only change the one local array read in this exact prefix.
    internal static class ContactRoute40
    {
        const string Raft="zolantris.ValheimRAFT", Community="MidnightsFX.ValheimCommunityPatch";
        const string Vehicles="ee6dc9d2-94f1-44de-aa25-158972b51f2f", Vcp="e276780a-b3ae-428d-8b2b-e4008422f368";
        const string Physics="cac413da-cc88-40e8-a163-a80118b45fbf";
        const int Max=16;
        static MethodInfo character,handler;
        static Patch raft,community,mine;
        static MethodInfo[] dependencies;
        static AccessTools.FieldRef<Collision,ContactPoint[]> existing;
        static volatile bool ready;
        [ThreadStatic] static MethodInfo installing;
        static bool applied;
        static int main,sampled;
        static long reads,hits,points,checks,legacy,bypass,failures,retired;
        static Pool pool;

        // Check out the entire slot. Reentry of the same size goes through the
        // getter. An exception leaves that slot empty, never aliased by a later call.
        internal sealed class Pool
        {
            readonly ContactPoint[][] slots=new ContactPoint[Max+1][];
            internal Pool(){for(int i=1;i<=Max;i++)slots[i]=new ContactPoint[i];}
            internal ContactPoint[] Take(int count){
                if(count<1 || count>Max)return null;
                var item=slots[count];
                slots[count]=null;
                return item;
            }
            internal void Put(ContactPoint[] item){if(item!=null)slots[item.Length]=item;}
        }
        static bool Pinned(MethodInfo m,string module,int token,string digest)
        {
            if(m==null || m.Module.ModuleVersionId!=new Guid(module) || m.MetadataToken!=token ||
                m.IsGenericMethod || m.Module.Assembly.IsDynamic || m.Module!=m.Module.Assembly.ManifestModule)return false;
            var body=m.GetMethodBody();
            if(body==null || body.ExceptionHandlingClauses.Count!=0)return false;
            using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(body.GetILAsByteArray())).Replace("-","")==digest;
        }
        internal static bool Pair(Patches hooks)
        {
            if(hooks==null || hooks.Prefixes.Count!=1 || hooks.Transpilers.Count!=1 ||
                hooks.Postfixes.Count!=0 || hooks.Finalizers.Count!=0 || hooks.ILManipulators.Count!=0)return false;
            var pre=hooks.Prefixes[0];var edit=hooks.Transpilers[0];
            return pre.owner==Raft && edit.owner==Community &&
                pre.PatchMethod?.DeclaringType?.FullName=="ValheimVehicles.Patches.Character_Patch" &&
                pre.PatchMethod.Name=="OnCollisionStay" &&
                edit.PatchMethod?.DeclaringType?.FullName=="ValheimCommunityPatch.Patches.Performance.CollisionContactsAllocPatch" &&
                edit.PatchMethod.Name=="CharacterOnCollisionStayTranspiler";
        }
        internal static MethodInfo[] Review(MethodInfo game,Patches hooks,Func<MethodBase,bool> clean)
        {
            if(!Pair(hooks) || !EpicProof.Runtime(typeof(object).Module.ModuleVersionId,typeof(Enumerable).Module.ModuleVersionId) ||
               !Pinned(game,"b3cf4adf-0876-4019-8324-77f50fd4f5af",0x0600007e,"15BBE4C82C170B474FA85A2688099CC3FA7ACD57E8047932CF04734CF8FC1B86"))return null;
            var prefix=hooks.Prefixes[0].PatchMethod;
            var transpiler=hooks.Transpilers[0].PatchMethod;
            var ignore=AccessTools.DeclaredMethod(prefix.Module.GetType("ValheimVehicles.Helpers.WaterZoneUtils",true),
                "IgnoreColliderIfAttachedAndOnVehicle",new[]{typeof(Character),typeof(Collision)});
            var read=AccessTools.PropertyGetter(typeof(Collision),"contacts");
            var count=AccessTools.PropertyGetter(typeof(Collision),"contactCount");
            var fill=AccessTools.DeclaredMethod(typeof(Collision),"GetContacts",new[]{typeof(ContactPoint[])});
            var extract=AccessTools.DeclaredMethod(typeof(Collision).Module.GetType("UnityEngine.ContactPair",true),
                "ExtractContactsArray",new[]{typeof(ContactPoint[]),typeof(bool)});
            var field=AccessTools.DeclaredField(typeof(Collision),"m_LegacyContacts");
            if(!prefix.IsStatic || !prefix.IsPrivate || prefix.ReturnType!=typeof(bool) ||
               !prefix.GetParameters().Select(p=>p.ParameterType).SequenceEqual(new[]{typeof(Character),typeof(Collision)}) ||
               field?.FieldType!=typeof(ContactPoint[]) || field.IsStatic || !clean(prefix) ||
               !Pinned(prefix,Vehicles,0x0600097f,"D5416B9161E9BC58301DDA5D9D8FC99D5C58FF51924A8D0325C44E7F316E0BEE") ||
               !Pinned(ignore,Vehicles,0x060012f2,"A27D86E29D2EF68F30D60E6D3AF939B86D0195940E56A52E818FE565608F4A1B") ||
               !Pinned(transpiler,Vcp,0x06000149,"9E304435ADE7ED58A6803BA1F0CCA80268F3E4573CCF92ECC84EE2EDAB9A17CB") ||
               !Pinned(read,Physics,0x06000013,"EE1C105D24640D0E62D70ECD95F2E559A408EAD9D7A59EB64A2BDAA67AB99FCA") ||
               !Pinned(count,Physics,0x06000012,"94CAA257B02D61D3DE8C84B3B3AD0ABDD35D596D6DF56C9F4DB7387195CB0A96") ||
               !Pinned(fill,Physics,0x06000018,"64F243B9E3EB80A7B10141EA26F77541C7CBB7C73355AC5B16123BF815856896") ||
               !Pinned(extract,Physics,0x0600047d,"8E7E5B41671E60891877DAA82E0840A1CE5483EDC73FA9A50F31614B43BD7077"))return null;
            var calls=new[]{read,count,fill,extract,ignore,transpiler};
            return calls.All(clean)?calls:null;
        }
        internal static bool TryInstall(Harmony h,MethodInfo game,Patches hooks)
        {
            if(!Pair(hooks))return false;
            var pre=hooks.Prefixes[0];var edit=hooks.Transpilers[0];
            if(RaftReview.Live()!=pre.PatchMethod.Module.Assembly ||
               !Chainloader.PluginInfos.TryGetValue(Community,out var info) || !info.Instance ||
               info.Metadata.GUID!=Community || info.Metadata.Version.ToString()!="0.53.0" ||
               info.Instance.GetType().Module!=edit.PatchMethod.Module)return false;
            var calls=Review(game,hooks,EpicProof.Clean);
            if(calls==null)return false;
            character=game;handler=pre.PatchMethod;raft=pre;community=edit;dependencies=calls;
            existing=AccessTools.FieldRefAccess<Collision,ContactPoint[]>("m_LegacyContacts");
            var rewrite=AccessTools.DeclaredMethod(typeof(ContactRoute40),nameof(Rewrite));
            var binding=new RaftReview.Registration(h.Id,rewrite);
            try{
                applied=false;installing=handler;
                h.Patch(handler,transpiler:new HarmonyMethod(rewrite){priority=Priority.Last});
                var installed=Harmony.GetPatchInfo(handler);
                if(!binding.Bind(installed) || !applied)throw new NotSupportedException("Changed RAFT contact loop");
                mine=installed.Transpilers[0];
                if(!Current())throw new NotSupportedException("Changed RAFT contact owners");
                pool=new Pool();sampled=0;main=Thread.CurrentThread.ManagedThreadId;ready=true;
                return true;
            }catch{
                Stop();
                binding.Withdraw(h,handler);
                throw;
            }finally{installing=null;}
        }
        // HarmonyX's pinned public raw view avoids allocating Patches wrappers on
        // each contact. Read only. A replacement with the same owner still fails.
        internal static bool Same(PatchInfo info,Patch prefix,Patch edit)
        {
            if(info==null)return prefix==null && edit==null;
            return info.postfixes.Length==0 && info.finalizers.Length==0 && info.ilmanipulators.Length==0 &&
                   (prefix==null?info.prefixes.Length==0:info.prefixes.Length==1 && ReferenceEquals(info.prefixes[0],prefix)) &&
                   (edit==null?info.transpilers.Length==0:info.transpilers.Length==1 && ReferenceEquals(info.transpilers[0],edit));
        }
        static bool Current()
        {
            if(!Same(PatchManager.GetPatchInfo(character),raft,community) ||
               !Same(PatchManager.GetPatchInfo(handler),null,mine))return false;
            foreach(var dep in dependencies)if(!Same(PatchManager.GetPatchInfo(dep),null,null))return false;
            return true;
        }
        internal static void Stop(){if(ready)++retired;ready=false;pool=null;}
        internal static string Report()=>"RAFT contact arrays requested="+reads+" reused="+hits+" points="+points+
            " checked="+checks+" existing="+legacy+" fallback="+bypass+" retired="+retired+" failures="+failures;
        static ContactPoint[] Borrow(Collision hit)
        {
            if(!ready || Thread.CurrentThread.ManagedThreadId!=main || hit==null)return null;
            ++reads;
            try{
                if(!Current()){Stop();return null;}
                // Unity has already supplied its mutable contact array to a caller.
                // Preserve identity and any mutations by executing the original getter.
                if(existing(hit)!=null){++legacy;return null;}
                int n=hit.contactCount;
                var lease=pool.Take(n);
                if(lease==null){++bypass;return null;}
                if(hit.GetContacts(lease)!=n)throw new InvalidOperationException("Incomplete contact array");
                if((sampled&(1<<n))==0 || checks<16 || (reads&4095)==0){
                    var direct=hit.contacts;
                    if(direct.Length!=n)throw new InvalidOperationException("Changed contact count");
                    for(int i=0;i<n;i++)if(!lease[i].Equals(direct[i]))throw new InvalidOperationException("Contact order");
                    sampled|=1<<n;++checks;
                    pool.Put(lease);
                    return null;
                }
                ++hits;points+=n;
                return lease;
            }catch(Exception){++failures;Stop();return null;}
        }
        static void Return(ContactPoint[] item){if(ready && item!=null)pool?.Put(item);}

        static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions,ILGenerator generator,MethodBase __originalMethod)
        {
            var intended=installing;installing=null;
            if(intended==null || !intended.Equals(__originalMethod)){Stop();return instructions;}
            var code=instructions.ToList();
            if(!Match(code,PatchProcessor.GetOriginalInstructions(intended)))return code;
            var result=Insert(code,generator);
            applied=true;
            return result;
        }
        internal static bool Match(List<CodeInstruction> code,List<CodeInstruction> original)
        {
            if(code==null || original==null || code.Count!=126 || original.Count!=126)return false;
            for(int i=0;i<code.Count;i++){
                var a=code[i];var b=original[i];
                if(a==null || b==null || a.opcode!=b.opcode || a.blocks.Count!=0 || a.labels.Count!=b.labels.Count ||
                    (i==18 || i==19 || i==124) && a.labels.Count!=0)return false;
                if(b.operand is Label dest){
                    if(!(a.operand is Label label))return false;
                    for(int k=0;k<code.Count;k++)if(code[k].labels.Contains(label)!=original[k].labels.Contains(dest))return false;
                }else if(b.operand is LocalBuilder local){
                    if(!RaftReview.Local(a,local.LocalIndex,local.LocalType))return false;
                }else if(!Equals(a.operand,b.operand))return false;
            }
            return code[18].Calls(AccessTools.PropertyGetter(typeof(Collision),"contacts")) &&
                code[19].opcode==OpCodes.Stloc_0 && code[124].opcode==OpCodes.Ldc_I4_0;
        }
        internal static List<CodeInstruction> Insert(List<CodeInstruction> source,ILGenerator il)
        {
            var lease=il.DeclareLocal(typeof(ContactPoint[]));
            var direct=il.DefineLabel();var store=il.DefineLabel();
            var code=source.Select(i=>new CodeInstruction(i)).ToList();
            code[18].labels.Add(direct);
            code[19].labels.Add(store);
            code.InsertRange(124,new[]{new CodeInstruction(OpCodes.Ldloc,lease),
                new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(ContactRoute40),nameof(Return)))});
            code.InsertRange(18,new[]{
                new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(ContactRoute40),nameof(Borrow))),
                new CodeInstruction(OpCodes.Stloc,lease),new CodeInstruction(OpCodes.Ldloc,lease),
                new CodeInstruction(OpCodes.Brfalse,direct),new CodeInstruction(OpCodes.Pop),
                new CodeInstruction(OpCodes.Ldloc,lease),new CodeInstruction(OpCodes.Br,store)});
            return code;
        }
    }
}
