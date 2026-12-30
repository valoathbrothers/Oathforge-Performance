using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Threading;
using HarmonyLib;

namespace OathforgePerformance
{
    // Keep the original rail scan, live prefab resolution and all rail actions.
    // Only the three stable name conversions are eligible, inside a single scan.
    internal static class RailHashes
    {
        const string Controller="ValheimVehicles.Integrations.RailSystem.RailTrackedZdoSyncController";
        const string Shared="ValheimVehicles.SharedScripts.";
        const BindingFlags Instance=BindingFlags.DeclaredOnly|BindingFlags.NonPublic|BindingFlags.Instance;
        const BindingFlags Static=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.DeclaredOnly;
        static readonly Guid VehicleId=new Guid("ee6dc9d2-94f1-44de-aa25-158972b51f2f");
        static readonly MethodInfo hash=typeof(StringExtensionMethods).GetMethod("GetStableHashCode",Static,null,new[]{typeof(string)},null);
        static MethodInfo track,scan;
        static Thread main;
        static string owner;
        static Patch beginTicket,endTicket,editTicket;
        static volatile bool enabled;
        static bool applied;
        [ThreadStatic] static MethodInfo installing;
        [ThreadStatic] static bool running;
        [ThreadStatic] static Slot relay,station,vehicle;
        [ThreadStatic] static long scans,hits;

        internal static string Report()=>"Rail scans="+scans+" name hash hits="+hits;
        internal static void Clear(){enabled=false;running=false;Reset();}
        static void Reset(){relay=station=vehicle=default(Slot);}

        internal struct Slot
        {
            string name;
            int value;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal int Get(string current)
            {
                if(current!=null && ReferenceEquals(name,current)){ref long count=ref hits;count++;return value;}
                return Miss(current);
            }
            [MethodImpl(MethodImplOptions.NoInlining)]
            private int Miss(string current)
            {
                // Keep null handling and any changed name on the game's own path.
                int result=StringExtensionMethods.GetStableHashCode(current);
                value=result;
                name=current;
                return result;
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static int Relay(string s)=>running?relay.Get(s):StringExtensionMethods.GetStableHashCode(s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static int Station(string s)=>running?station.Get(s):StringExtensionMethods.GetStableHashCode(s);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static int Vehicle(string s)=>running?vehicle.Get(s):StringExtensionMethods.GetStableHashCode(s);
        static bool Bare(MethodBase m)=>m!=null && !(Harmony.GetPatchInfo(m)?.Owners.Count>0);
        static bool IsOurHook(Patch patch,string name)
        {
            return patch!=null && patch.owner==owner && Equals(patch.PatchMethod,typeof(RailHashes).GetMethod(name,Static));
        }
        internal static bool Hooks(Patches p,bool step)=>
            p!=null && p.ILManipulators.Count==0 && p.Postfixes.Count==0 &&
            (step ? p.Transpilers.Count==1 && p.Prefixes.Count==0 && p.Finalizers.Count==0 &&
                    IsOurHook(p.Transpilers[0],nameof(Edit)) :
                    p.Transpilers.Count==0 && p.Prefixes.Count==1 && p.Finalizers.Count==1 &&
                    IsOurHook(p.Prefixes[0],nameof(Begin)) && IsOurHook(p.Finalizers[0],nameof(End)));
        internal static bool Bound(Patches p,bool step)
        {
            if(!Hooks(p,step))return false;
            return step?ReferenceEquals(editTicket,p.Transpilers[0]):
                ReferenceEquals(beginTicket,p.Prefixes[0]) && ReferenceEquals(endTicket,p.Finalizers[0]);
        }
        static bool Own(MethodBase m)=>Bound(Harmony.GetPatchInfo(m),m==track);
        static void Begin(out bool __state)
        {
            __state=running;
            running=false;
            if(__state || !enabled || Thread.CurrentThread!=main)return;
            try{
                if(!Bare(hash) || !Own(track) || !Own(scan)){Clear();return;}
                Reset();
                scans++;
                running=true;
            }catch{Clear();}
        }
        static void End(bool __state)
        {
            running=enabled && __state;
            if(!__state)Reset();
        }
        static bool Body(MethodInfo m,int token,string expected)
        {
            if(m==null || m.MetadataToken!=token || m.IsGenericMethod || m.ContainsGenericParameters)return false;
            var body=m.GetMethodBody();
            if(body==null || !body.InitLocals)return false;
            using(var h=SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(body.GetILAsByteArray())).Replace("-","")==expected;
        }
        internal static bool Review(Assembly a,out MethodInfo loop,out MethodInfo step)
        {
            loop=step=null;
            if(a==null || a.IsDynamic || a.ManifestModule.ModuleVersionId!=VehicleId ||
               typeof(ZDO).Module.ModuleVersionId!=new Guid("b3cf4adf-0876-4019-8324-77f50fd4f5af") ||
               typeof(StringExtensionMethods).Module.ModuleVersionId!=new Guid("a12c5259-df2c-44c7-a06f-8aba1b23683b"))return false;
            var type=a.GetType(Controller);
            loop=type?.GetMethod("ServerScanAllZdos",Instance,null,Type.EmptyTypes,null);
            step=type?.GetMethod("ServerTrackZdo",Instance,null,new[]{typeof(ZDO)},null);
            return loop?.ReturnType==typeof(void) && loop.IsPrivate && step?.ReturnType==typeof(void) && step.IsPrivate &&
                hash?.ReturnType==typeof(int) &&
                Body(loop,0x06000d2f,"7EA0BE5FBFA57B4E7001F4BCCBF92982153AFD68EF07675E04C3E924A777A3FE") &&
                Body(step,0x06000d30,"CFDA759750B84029DA6C89E4DD8B073BC1E702D7E23B9399897CEC27172FC83D") &&
                Body(hash,0x060001d6,"66A9358D5271D6E5768B3C0890B483530DEF208219990BDE8F5F1D685B03C4F3");
        }
        internal static void Install(Harmony h)
        {
            if(!Review(RaftReview.Live(),out scan,out track) || !Bare(scan) || !Bare(track) || !Bare(hash))
                throw new NotSupportedException("rail scan or stable hash changed");
            Clear();
            main=Thread.CurrentThread;
            owner=h.Id;
            beginTicket=endTicket=editTicket=null;
            applied=false;
            try{
                installing=track;
                h.Patch(track,transpiler:new HarmonyMethod(typeof(RailHashes),nameof(Edit)){priority=Priority.Last});
                var step=Harmony.GetPatchInfo(track);
                if(!Hooks(step,true))throw new NotSupportedException("rail owner changed");
                editTicket=step.Transpilers[0];
                if(!applied)throw new NotSupportedException("rail call sites changed");
                h.Patch(scan,prefix:new HarmonyMethod(typeof(RailHashes),nameof(Begin)),
                             finalizer:new HarmonyMethod(typeof(RailHashes),nameof(End)));
                var scope=Harmony.GetPatchInfo(scan);
                if(!Hooks(scope,false))throw new NotSupportedException("rail scope changed");
                beginTicket=scope.Prefixes[0];
                endTicket=scope.Finalizers[0];
                if(!Own(track) || !Own(scan) || !Bare(hash))throw new NotSupportedException("rail hooks changed");
                enabled=true;
            }catch{
                Clear();
                if(Own(scan))h.Unpatch(scan,HarmonyPatchType.All,owner);
                if(Own(track))h.Unpatch(track,editTicket.PatchMethod);
                throw;
            }finally{installing=null;}
        }
        internal static bool Match(MethodInfo m,List<CodeInstruction> a)
        {
            if(m==null || m.Module.ModuleVersionId!=VehicleId || m.MetadataToken!=0x06000d30 ||
               a==null || a.Count!=66)return false;
            var names=m.Module.GetType(Shared+"PrefabNames");
            var s=names?.GetField("VehicleStation",Static);
            var v=names?.GetField("RailVehicle",Static);
            var e=m.Module.GetType(Shared+"PrefabNameHashes")?.GetField("Mechanism_Power_Storage_Eitr",Static);
            var resolve=m.Module.GetType(Shared+"RailSystem.RailPowerZdoKindResolver")?.GetMethod("Resolve",Static);
            if(s?.FieldType!=typeof(string) || v?.FieldType!=typeof(string) || !s.IsInitOnly || !v.IsInitOnly ||
               e?.FieldType!=typeof(int) || resolve==null)return false;
            for(int i=0;i<a.Count;i++){
                var x=a[i];
                if(x==null || x.blocks.Count!=0 || (i>=7 && i<=15 && x.labels.Count!=0))return false;
                if(Equals(x.operand,hash)!=(i==9 || i==11 || i==13))return false;
            }
            return a[6].opcode==OpCodes.Ldarg_1 && a[7].opcode==OpCodes.Callvirt &&
                Equals(a[7].operand,typeof(ZDO).GetMethod("GetPrefab",Type.EmptyTypes)) &&
                a[8].opcode==OpCodes.Ldstr && Equals(a[8].operand,"ValheimVehicles_RailRelaySpire") &&
                a[9].opcode==OpCodes.Call && a[11].opcode==OpCodes.Call && a[13].opcode==OpCodes.Call &&
                a[10].opcode==OpCodes.Ldsfld && Equals(a[10].operand,s) &&
                a[12].opcode==OpCodes.Ldsfld && Equals(a[12].operand,v) &&
                a[14].opcode==OpCodes.Ldsfld && Equals(a[14].operand,e) &&
                a[15].opcode==OpCodes.Call && Equals(a[15].operand,resolve);
        }
        internal static IEnumerable<CodeInstruction> Edit(IEnumerable<CodeInstruction> source,MethodBase __originalMethod)
        {
            var target=installing;
            installing=null;
            // A late change to the patched method re-runs this transpiler.
            if(target==null || !target.Equals(__originalMethod)){Clear();return source;}
            var a=new List<CodeInstruction>(source);
            if(!Match(target,a))return a;
            a[9]=new CodeInstruction(OpCodes.Call,typeof(RailHashes).GetMethod(nameof(Relay),Static));
            a[11]=new CodeInstruction(OpCodes.Call,typeof(RailHashes).GetMethod(nameof(Station),Static));
            a[13]=new CodeInstruction(OpCodes.Call,typeof(RailHashes).GetMethod(nameof(Vehicle),Static));
            applied=true;
            return a;
        }
    }
}
