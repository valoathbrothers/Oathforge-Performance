using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    // Scratch storage only. Detach it during the entire physics call and all
    // subsequent component queries. A nested call gets its own clean result set.
    internal static class ShipScratch
    {
        [ThreadStatic] static RaycastHit[] available;
        [ThreadStatic] static string[] names;
        [ThreadStatic] static long created,reused,returned,labelHits,eligible;
        [ThreadStatic] static MethodInfo installing;
        static MethodInfo getMask,raycast,installed;
        static RaftReview.Registration registration;
        static volatile bool enabled;
        static volatile bool applied;
        internal static bool Active=>enabled;
        internal static long Eligible=>eligible;
        internal static long Hits=>reused;
        internal static string Report() => "Ship query arrays new="+created+" reused="+reused+" returned="+returned+" oneName="+labelHits+" active="+enabled;
        internal static RaycastHit[] Rent(int count)
        {
            if(count==5 && returned>0)eligible++;
            var slot=available;
            if(count!=5 || slot==null){created++;return new RaycastHit[count];}
            available=null;
            reused++;
            return slot;
        }
        internal static string[] NameSlot(int count)
        {
            if(count!=1)return new string[count];
            if(names==null)names=new string[1];else labelHits++;
            return names; // the original instruction stores its literal unconditionally
        }
        internal static void Give(RaycastHit[] done)
        {
            if(done==null || done.Length!=5)return;
            returned++;
            if(available!=null)return;
            // Only five-element arrays can reach here. Clear the complete hit
            // structs so a later caller never inherits stale parts of a hit.
            done[0]=default;
            done[1]=default;
            done[2]=default;
            done[3]=default;
            done[4]=default;
            available=done;
        }
        internal static void Clear(){enabled=false;applied=false;available=null;names=null;}
        internal static void Boundary()
        {
            if(!enabled)return;
            try{
                if(installed==null || installed.Module.Assembly!=RaftReview.Live() ||
                   registration==null || !registration.Current(Harmony.GetPatchInfo(installed)) ||
                   !Dependencies())Clear();
            }catch{Clear();}
        }
        // Read-only HarmonyX lookup. Avoid rebuilding a Patches wrapper per
        // query after a dependency was briefly patched and then unpatched.
        internal static bool Bare(PatchInfo p)=>p==null ||
            (p.prefixes?.Length==0 && p.postfixes?.Length==0 && p.transpilers?.Length==0 &&
             p.finalizers?.Length==0 && p.ilmanipulators?.Length==0);
        static bool Dependencies()=>getMask!=null && raycast!=null &&
            Bare(HarmonyLib.Public.Patching.PatchManager.GetPatchInfo(getMask)) &&
            Bare(HarmonyLib.Public.Patching.PatchManager.GetPatchInfo(raycast));

        // A late observer may retain an array. Check before every checkout,
        // including a nested query. Never hold a Harmony lock during physics.
        internal static RaycastHit[] Borrow(int count)
        {
            if(enabled){
                try{
                    if(!Dependencies())Clear();
                }catch{Clear();}
            }
            return enabled?Rent(count):new RaycastHit[count];
        }
        internal static string[] Labels(int count)=>enabled?NameSlot(count):new string[count];
        internal static void Return(RaycastHit[] hits){if(enabled)Give(hits);}

        internal static MethodInfo Target(Assembly a)
        {
            if(typeof(RaycastHit).Module.ModuleVersionId!=new Guid("cac413da-cc88-40e8-a163-a80118b45fbf") ||
               typeof(LayerMask).Module.ModuleVersionId!=new Guid("f3cbccc0-a7a6-4989-ab38-1135c726b330"))
                throw new NotSupportedException("unverified query versions");
            var t=a?.GetType("ValheimVehicles.Helpers.WaterZoneUtils");
            var part=a?.GetType("ValheimVehicles.Controllers.VehiclePiecesController");
            if(t==null || part==null)throw new NotSupportedException("query unavailable");
            var method=t.GetMethod("HasShipInDirection",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.DeclaredOnly,
                null,new[]{typeof(Vector3),typeof(Vector3),part.MakeByRefType()},null);
            if(method==null || method.IsGenericMethod || method.ReturnType!=typeof(bool) ||
               Harmony.GetPatchInfo(method)?.Owners.Count>0)
                throw new NotSupportedException("unexpected query hook");
            return method;
        }
        internal static void Install(Harmony harmony,MethodInfo approved)
        {
            var method=Target(RaftReview.Live());
            if(!method.Equals(approved))throw new NotSupportedException("changed query between review and activation");
            registration=new RaftReview.Registration(harmony.Id,
                typeof(ShipScratch).GetMethod(nameof(Edit),BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic));
            try{
                Clear();
                applied=false;
                installing=method;
                harmony.Patch(method,transpiler:new HarmonyMethod(typeof(ShipScratch),nameof(Edit)){priority=Priority.Last});
                if(!applied || !registration.Current(Harmony.GetPatchInfo(method)))
                    throw new NotSupportedException("unexpected query body or owner");
                installed=method;
                enabled=true;
            }catch{
                Clear();
                registration.Withdraw(harmony,method);
                throw;
            }finally{installing=null;}
        }
        internal static bool Match(List<CodeInstruction> a)
        {
            if(a==null || a.Count!=53 || a[52].blocks.Count!=0 || a[3].opcode!=OpCodes.Ldc_I4_5 ||
               a[4].opcode!=OpCodes.Newarr || !Equals(a[4].operand,typeof(RaycastHit)) || a[5].opcode!=OpCodes.Stloc_0 ||
               a[8].opcode!=OpCodes.Ldloc_0 || a[9].opcode!=OpCodes.Ldc_R4 || !Equals(a[9].operand,5f) ||
               a[10].opcode!=OpCodes.Ldc_I4_1 || a[11].opcode!=OpCodes.Newarr || !Equals(a[11].operand,typeof(string)) ||
               a[12].opcode!=OpCodes.Dup || a[13].opcode!=OpCodes.Ldc_I4_0 ||
               a[14].opcode!=OpCodes.Ldstr || !Equals(a[14].operand,"piece") || a[15].opcode!=OpCodes.Stelem_Ref ||
               a[16].opcode!=OpCodes.Call || !(a[16].operand is MethodInfo mask) ||
               !mask.Equals(typeof(LayerMask).GetMethod("GetMask",new[]{typeof(string[])})) ||
               a[17].opcode!=OpCodes.Call || !(a[17].operand is MethodInfo cast) ||
               !cast.Equals(typeof(Physics).GetMethod("RaycastNonAlloc",new[]{typeof(Vector3),typeof(Vector3),typeof(RaycastHit[]),typeof(float),typeof(int)})) ||
               a[18].opcode!=OpCodes.Stloc_1 || a[27].opcode!=OpCodes.Ldloc_0 ||
               a[29].opcode!=OpCodes.Ldelem || !Equals(a[29].operand,typeof(RaycastHit)) ||
               a[51].opcode!=OpCodes.Ldloc_2 || a[52].opcode!=OpCodes.Ret || a[52].labels.Count!=0)return false;
            if(Harmony.GetPatchInfo(mask)?.Owners.Count>0 || Harmony.GetPatchInfo(cast)?.Owners.Count>0)return false;
            for(int i=0;i<52;i++){
                if(a[i].blocks.Count!=0 || a[i].opcode==OpCodes.Ret)return false;
                if(i>=3 && i<=18 && a[i].labels.Count!=0)return false;
                // No additional reader or assignment may let the temporary
                // result array escape its reviewed lifetime.
                if((a[i].opcode==OpCodes.Ldloc_0 && i!=8 && i!=27) ||
                   (a[i].opcode==OpCodes.Stloc_0 && i!=5))return false;
            }
            return true;
        }

        // Only the synchronous patch that passed Install's version and owner
        // checks may borrow storage. A later Harmony rebuild keeps its input.
        internal static IEnumerable<CodeInstruction> Edit(IEnumerable<CodeInstruction> source,MethodBase __originalMethod)
        {
            var approved=installing;
            installing=null;
            if(approved==null || !approved.Equals(__originalMethod) ||
               (registration!=null && !registration.Bind(Harmony.GetPatchInfo(approved)))){Clear();return source;}
            var input=new List<CodeInstruction>(source);
            if(!RaftReview.Query(approved,input)){Clear();return input;}
            return Rewrite(input);
        }
        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> source)
        {
            applied=false;
            var a=new List<CodeInstruction>(source);
            if(!Match(a))return a;
            getMask=(MethodInfo)a[16].operand;
            raycast=(MethodInfo)a[17].operand;
            a[4]=new CodeInstruction(OpCodes.Call,typeof(ShipScratch).GetMethod(nameof(Borrow),BindingFlags.NonPublic|BindingFlags.Static));
            a[11]=new CodeInstruction(OpCodes.Call,typeof(ShipScratch).GetMethod(nameof(Labels),BindingFlags.NonPublic|BindingFlags.Static));
            a.Insert(52,new CodeInstruction(OpCodes.Ldloc_0));
            a.Insert(53,new CodeInstruction(OpCodes.Call,typeof(ShipScratch).GetMethod(nameof(Return),BindingFlags.NonPublic|BindingFlags.Static)));
            applied=true;
            return a;
        }
    }
}
