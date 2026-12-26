using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    // Scratch storage only. Detach it during the entire physics call and all
    // subsequent component queries. A nested call gets its own clean result set.
    internal static class ShipScratch
    {
        const string Id="zolantris.ValheimRAFT";
        static readonly Guid Reviewed=new Guid("a97e7d60-1119-4204-b2c4-4f74185d14a8");
        [ThreadStatic] static RaycastHit[] available;
        [ThreadStatic] static string[] names;
        [ThreadStatic] static long created,reused,returned,labelHits;
        static bool applied;
        internal static string Report() => "Ship query arrays new="+created+" reused="+reused+" returned="+returned+" oneName="+labelHits;
        internal static RaycastHit[] Rent(int count)
        {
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
            Array.Clear(done,0,done.Length);
            available=done;
        }
        internal static void Clear(){available=null;names=null;}

        internal static void Install(Harmony harmony)
        {
            if(!Chainloader.PluginInfos.TryGetValue(Id,out var info) || info.Metadata.Version.ToString()!="5.1.4" ||
               typeof(RaycastHit).Module.ModuleVersionId!=new Guid("cac413da-cc88-40e8-a163-a80118b45fbf") ||
               typeof(LayerMask).Module.ModuleVersionId!=new Guid("f3cbccc0-a7a6-4989-ab38-1135c726b330"))
                throw new NotSupportedException("unverified query versions");
            Assembly a=null;
            foreach(var loaded in AppDomain.CurrentDomain.GetAssemblies()){
                if(loaded.IsDynamic || loaded.GetName().Name!="ValheimVehicles")continue;
                if(a!=null || loaded.ManifestModule.ModuleVersionId!=Reviewed)throw new NotSupportedException("query identity changed");
                a=loaded;
            }
            var t=a?.GetType("ValheimVehicles.Helpers.WaterZoneUtils");
            var part=a?.GetType("ValheimVehicles.Controllers.VehiclePiecesController");
            if(t==null || part==null)throw new NotSupportedException("query unavailable");
            var method=t.GetMethod("HasShipInDirection",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.DeclaredOnly,
                null,new[]{typeof(Vector3),typeof(Vector3),part.MakeByRefType()},null);
            if(method==null || method.ReturnType!=typeof(bool) || Harmony.GetPatchInfo(method)?.Owners.Count>0)
                throw new NotSupportedException("unexpected query hook");
            try{
                harmony.Patch(method,transpiler:new HarmonyMethod(typeof(ShipScratch),nameof(Edit)){priority=Priority.Last});
                if(!applied)throw new NotSupportedException("unexpected query body");
            }catch{
                harmony.Unpatch(method,HarmonyPatchType.Transpiler,harmony.Id);
                throw;
            }
        }
        internal static bool Match(List<CodeInstruction> a)
        {
            if(a==null || a.Count!=53 || a[3].opcode!=OpCodes.Ldc_I4_5 ||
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
            }
            return true;
        }
        internal static IEnumerable<CodeInstruction> Edit(IEnumerable<CodeInstruction> source)
        {
            applied=false;
            var a=new List<CodeInstruction>(source);
            if(!Match(a))return a;
            a[4]=new CodeInstruction(OpCodes.Call,typeof(ShipScratch).GetMethod(nameof(Rent),BindingFlags.NonPublic|BindingFlags.Static));
            a[11]=new CodeInstruction(OpCodes.Call,typeof(ShipScratch).GetMethod(nameof(NameSlot),BindingFlags.NonPublic|BindingFlags.Static));
            a.Insert(52,new CodeInstruction(OpCodes.Ldloc_0));
            a.Insert(53,new CodeInstruction(OpCodes.Call,typeof(ShipScratch).GetMethod(nameof(Give),BindingFlags.NonPublic|BindingFlags.Static)));
            applied=true;
            return a;
        }
    }
}
