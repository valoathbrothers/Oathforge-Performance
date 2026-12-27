using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace OathforgePerformance
{
    // The supported vehicle integration does two consecutive read-only walks
    // over the same live dictionary when there are no destroyed views. Use
    // one walk in that case. Run its full recovery path on the first stale
    // reference. Leave all retention, callbacks and removal code as installed.
    internal static class ViewScan
    {
        internal static bool Installed,Enabled;
        internal static int Sweeps,Recovery,Failures,Checks;
        internal static long Visits,Candidates;
        internal static FieldInfo Pending;
        internal static MethodInfo Purge;
        // The 6.0.4 package moved the destroyed list to a private readonly
        // purger. We only inspect its count. Never mutate a watcher's state.
        internal static List<ZDO> WatcherEmpty;
        internal static MethodInfo[] Dependencies;
        internal static MethodInfo VehicleHook;
        internal static int OwnerChanges;
        internal static void Release()
        {
            Installed=Enabled=false;
            Dependencies=null;
            Pending=null;
            Purge=VehicleHook=null;
            WatcherEmpty=null;
            scratch=null;
            selected.Clear();
        }
        internal static bool SoloTranspiler(PatchInfo info)
        {
            if(info==null || info.prefixes?.Length!=0 || info.postfixes?.Length!=0 ||
               info.finalizers?.Length!=0 || info.ilmanipulators?.Length!=0 ||
               info.transpilers?.Length!=1)return false;
            var sole=info.transpilers[0];
            return sole!=null && sole.owner==Plugin.Id && sole.PatchMethod?.DeclaringType==typeof(ViewScan) &&
                   sole.PatchMethod.Name==nameof(Rewrite);
        }
        private static bool Current()
        {
            if(Dependencies==null)return true;
            try{
                if(!SoloTranspiler(HarmonyLib.Public.Patching.PatchManager.GetPatchInfo(VehicleHook)))return false;
                foreach(var m in Dependencies)
                    if(!ShipScratch.Bare(HarmonyLib.Public.Patching.PatchManager.GetPatchInfo(m)))return false;
                return true;
            }
            catch{return false;}
        }
        static readonly List<ZNetView> selected=new List<ZNetView>();
        static ZNetView[] scratch;
        static bool inside;
        internal static long CopyTicks,DirectTicks,CopyCalls,DirectCalls;
        static bool PreferBulk => CopyCalls<32 || (DirectCalls>=32 &&
            CopyTicks/(double)CopyCalls < .97*DirectTicks/DirectCalls);
        static bool Select(ZNetView view,byte frame)
        {
            if(!view){++Recovery;return false;}
            var data=view.GetZDO();
            if(data!=null && data.TempRemoveEarmark!=frame)selected.Add(view);
            return true;
        }
        static bool Gather(Dictionary<ZDO,ZNetView> all,List<ZNetView> target,byte frame,List<ZDO> stale)
        {
            if(!Enabled || !Installed || all==null || target==null || stale==null || stale.Count!=0 ||
               !ZNet.instance || !ZNet.instance.IsServer() || ZNet.IsOpenServer() || !Player.m_localPlayer ||
               all.Count<64 || all.Count>50000 || selected.Count!=0 || inside)return false;
            if(!Current()){Enabled=false;++OwnerChanges;return false;}
            inside=true;
            int copied=0;
            try{
                // No cross-frame cache. Compare paired traversal costs per entry
                // in the populated world, preserving every liveness check.
                bool trial=all.Count>=1024 && (CopyCalls<32 || DirectCalls<32);
                bool bulk=all.Count>=1024 && (trial ? CopyCalls<=DirectCalls : PreferBulk);
                int count=all.Count;
                if(bulk && (scratch==null || scratch.Length<count))
                    scratch=new ZNetView[Math.Min(50000,count+512)];
                long start=trial ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                if(bulk){
                    copied=count;
                    all.Values.CopyTo(scratch,0);
                    for(int i=0;i<count;i++)if(!Select(scratch[i],frame))return false;
                    Array.Clear(scratch,0,count);
                    copied=0;
                    if(all.Count!=count)return false;
                }else{
                    foreach(var view in all.Values)if(!Select(view,frame))return false;
                }
                if(trial){
                    long cost=(System.Diagnostics.Stopwatch.GetTimestamp()-start)*10000/count;
                    if(bulk){CopyTicks+=cost;++CopyCalls;}
                    else{DirectTicks+=cost;++DirectCalls;}
                }
                // Compare ordered identities to the original key/value walk
                // before touching the integration's scratch list.
                if(trial || Sweeps<4 || (Sweeps & 255)==0){
                    int index=0;
                    foreach(var pair in all){
                        var view=pair.Value;
                        if(!view){++Recovery;return false;}
                        var data=view.GetZDO();
                        if(data==null || data.TempRemoveEarmark==frame)continue;
                        if(index>=selected.Count || !ReferenceEquals(selected[index++],view)){
                            ++Failures;Enabled=false;return false;
                        }
                    }
                    if(index!=selected.Count){++Failures;Enabled=false;return false;}
                    ++Checks;
                }
                target.Clear();
                if(selected.Count>0)target.AddRange(selected);
                ++Sweeps;
                Visits+=all.Count;
                Candidates+=selected.Count;
                return true;
            }
            catch(Exception){++Failures;Enabled=false;return false;}
            finally{
                if(copied>0)Array.Clear(scratch,0,copied);
                selected.Clear();
                inside=false;
            }
        }
        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions,ILGenerator il)
        {
            Installed=false;
            var b=new List<CodeInstruction>(instructions);
            if(Pending==null || Purge==null)return b;
            const BindingFlags local=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly;
            const BindingFlags member=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly;
            var get=typeof(ZNetView).GetMethod("GetZDO",member,null,Type.EmptyTypes,null);
            var mark=typeof(ZDO).GetProperty("TempRemoveEarmark",member)?.GetGetMethod(true);
            if(get==null || mark==null)return b;
            bool current=Dependencies!=null;
            if(b.Count!=(current?150:139) || b[45].opcode!=OpCodes.Ldarg_0 || b[45].blocks.Count!=0 || b[45].labels.Count!=0 ||
               b[46].opcode!=OpCodes.Ldloc_0 || !b[47].Calls(Purge) ||
               !(b[48].operand is FieldInfo temp) || temp.Name!="TempRemovedRef" ||
               !(b[53].operand is FieldInfo all) || all.Name!="InstancesRef" ||
               b[52].opcode!=OpCodes.Stloc_1 || b[57].opcode!=OpCodes.Stloc_2 ||
               b[60].opcode!=OpCodes.Ldloc_2 || !b[61].Calls(typeof(Dictionary<ZDO,ZNetView>).GetMethod("GetEnumerator")) ||
               !b[74].Calls(get) || !b[79].Calls(mark) ||
               b[92].opcode!=OpCodes.Endfinally || b[93].opcode!=(current?OpCodes.Ldloc_1:OpCodes.Ldc_I4_0) ||
               b[93].blocks.Count!=0)return b;
            if(current && (!b[94].Calls(typeof(List<ZNetView>).GetProperty("Count").GetGetMethod()) ||
                (b[95].opcode!=OpCodes.Brtrue_S && b[95].opcode!=OpCodes.Brtrue) ||
                b[96].opcode!=OpCodes.Ldc_I4_0 || b[97].opcode!=OpCodes.Ret ||
                !(b[100].operand is MethodInfo collect) || collect.Name!="CollectActivePlayerRetainedIds" ||
                !(b[120].operand is MethodInfo retain) || retain.Name!="ShouldRetainZNetView" ||
                b[149].opcode!=OpCodes.Ret))return b;
            for(int i=48;i<=57;i++)if(b[i].labels.Count!=0 || b[i].blocks.Count!=0)return b;
            var full=il.DefineLabel();var done=il.DefineLabel();
            b[45].labels.Add(full);
            b[93].labels.Add(done);
            var path=new List<CodeInstruction>{
                new CodeInstruction(OpCodes.Ldsfld,typeof(ViewScan).GetField(nameof(Enabled),local)),
                new CodeInstruction(OpCodes.Brfalse,full)
            };
            // Use the integration's existing accessors for its scratch list and scene map.
            for(int i=48;i<=57;i++)path.Add(new CodeInstruction(b[i].opcode,b[i].operand));
            path.Add(new CodeInstruction(OpCodes.Ldloc_2));
            path.Add(new CodeInstruction(OpCodes.Ldloc_1));
            path.Add(new CodeInstruction(OpCodes.Ldloc_0));
            path.Add(new CodeInstruction(OpCodes.Ldsfld,Pending));
            path.Add(new CodeInstruction(OpCodes.Call,typeof(ViewScan).GetMethod(nameof(Gather),local)));
            path.Add(new CodeInstruction(OpCodes.Brtrue,done));
            b.InsertRange(45,path);
            Installed=true;return b;
        }
    }
}
