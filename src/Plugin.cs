using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using OathforgeAdaptive;
using UnityEngine;

[assembly: AssemblyTitle("Oathforge Performance")]
[assembly: AssemblyProduct("Oathforge Performance")]
[assembly: AssemblyVersion("3.7.1.0")]
[assembly: AssemblyFileVersion("3.7.1.0")]
[assembly: AssemblyInformationalVersion("3.7.1")]

namespace OathforgePerformance
{
    [BepInPlugin(Id,"Oathforge Performance","3.7.1")]
    public sealed class Plugin:BaseUnityPlugin
    {
        public const string Id="oathforge.performance";
        const string Boats="odinplus.TeleportBoats", Carts="odinplus.TeleportCarts";
        const string Game="b3cf4adf-0876-4019-8324-77f50fd4f5af";
        private Harmony patches;
        private int installedFeatures, skippedFeatures;
        readonly AdaptiveRoute ships=new AdaptiveRoute(false), traders=new AdaptiveRoute(true);
        readonly System.Collections.Generic.List<Action> helperReports=new System.Collections.Generic.List<Action>();
        bool recoveryStarted;
        private void FinishRecovery()
        {
            if(!recoveryStarted)return;
            recoveryStarted=false;
            try{
                ships.Summary();traders.Summary();
                foreach(var report in helperReports)report();
                Logger.LogInfo("Ship and trader review ticks="+ships.ReviewTicks+"/"+traders.ReviewTicks+
                    " frequency="+System.Diagnostics.Stopwatch.Frequency);
            }catch(Exception){}
            finally{try{Recovery.Stop();}catch(Exception){}}
        }
        private readonly SoloWorkers workers=new SoloWorkers();
        private readonly FrameQueue frames=new FrameQueue();
        private readonly EpicRecheck epic=new EpicRecheck();
        private readonly EpicRecheck slots=new EpicRecheck("htd.sam",nameof(PackWork.SlotKeys));
        private readonly EpicRecheck focus=new EpicRecheck("Therzie.Warfare",nameof(PackWork.Focus));
        private readonly EpicRecheck horse=new EpicRecheck("Raelaziel.OdinHorse",nameof(PackWork.Horse));
        static readonly Func<KeyCode,bool> ReadKey=k=>UnityInput.Current.GetKey(k);
        static long modifierCalls, unchanged;
        private bool EnabledFor(string key,string description)
        {
            return Config.Bind("Optimizations",key,true,description+" Restart to change.").Value;
        }

        private void Start()
        {
            try
            {
                if(Application.isBatchMode || Chainloader.PluginInfos.ContainsKey("valheimmods.ValPerfPatcher"))
                { Logger.LogInfo("Inactive on batch clients and with ValPerfPatcher.");return; }
                patches=new Harmony(Id);
                try{
                    Recovery.Start(this,"Performance",Config,s=>Logger.LogInfo(s));
                    recoveryStarted=true;
                }catch(Exception){Logger.LogInfo("Adaptive review unavailable. Keeping reviewed integrations only.");}
                if(Chainloader.PluginInfos.ContainsKey("zolantris.ValheimRAFT") &&
                   EnabledFor("ShipQueryBuffers","Reuse cleared storage for supported ship checks. Keep every collision query."))
                    Try("ShipQueryBuffers",()=>ships.Install(patches));
                if(Chainloader.PluginInfos.ContainsKey("zolantris.ValheimRAFT") &&
                   EnabledFor("RailScanHashes","Reuse three unchanged rail name hashes during supported RAFT scans. Keep all object and network checks."))
                    Try("RailScanHashes",()=>RailHashes.Install(patches));
                if(Chainloader.PluginInfos.ContainsKey("shudnal.TradersExtended") &&
                   EnabledFor("DailyTraderChecks","Avoid repeated name checks for non-traders during one solo day update."))
                    Try("DailyTraderChecks",()=>traders.Install(patches));
                if(Config.Bind("Optimizations","AllowExtraQueuedFrame",true,
                   "Allow a third queued frame in eligible solo play on high refresh Direct3D 11 with VSync. It can improve FPS and add input delay. Switch off to keep the original queue. Restart to change.").Value)
                {
                    Try("ExtraQueuedFrame",()=>{
                        frames.Arm();
                        Logger.LogInfo("Extra frame allowed in supported solo sessions. For lower input delay set AllowExtraQueuedFrame to false.");
                    });
                }
                else Logger.LogInfo("Keeping the original frame queue. AllowExtraQueuedFrame is false in this profile.");
                bool returns=EnabledFor("RoomReturn","Test brief single-player reuse of rooms containing only inert network templates and fresh terrain leaves.");
                if(Chainloader.PluginInfos.ContainsKey("RustyMods.Seasonality") &&
                   EnabledFor("SeasonalRemoval","Find the exact registered seasonal component before its normal ordered removal."))
                   Try("SeasonalRemoval",InstallOrderedRemoval);
                if(Chainloader.PluginInfos.ContainsKey("RustyMods.Seasonality") &&
                   EnabledFor("SeasonalNames","Reuse the last unchanged fall tree name setting in supported Seasonality builds. Keep every visual operation."))
                    Try("SeasonalNames",()=>SeasonalRoute.Install(patches));
                if(Chainloader.PluginInfos.ContainsKey("zolantris.ValheimRAFT") &&
                   Chainloader.PluginInfos.ContainsKey("zolantris.ZdoWatcher") &&
                   EnabledFor("VehicleScan","Combine two live scene scans only for supported vehicle and watcher versions in solo play."))
                    Try("VehicleScan",InstallViewScan);
                if(EnabledFor("ObjectValues","Read each live value store once per supported game lookup, preserving absent keys and defaults."))
                    Try("ObjectValues",InstallObjectReads);
                if(ShipScratch.Active || TraderScan.Active || SeasonalRoute.Active || ObjectReads.Current.Active!=0)
                    UnityEngine.SceneManagement.SceneManager.sceneLoaded+=ReviewRoutes;
                if(EnabledFor("TerrainWait","In a closed solo world, prioritize an exact nearby terrain job if the main thread is already blocked on it."))
                    Try("TerrainWait",InstallTerrainWait);
                if(EnabledFor("ExactNavOrder","In solo tests, preserve only entirely identical, unoccupied navigation edges when point ordering changes."))
                    Try("ExactNavOrder",InstallEdgeOrder);
                if(EdgeLinks.Enabled && EnabledFor("ExactNavPoints","In solo tests, retain verified identical points on an otherwise changed navigation edge."))
                    Try("ExactNavPoints",()=>EdgeLinks.Partial=true);
                if(Chainloader.PluginInfos.ContainsKey("blacks7ar.MagicPlugin") &&
                   EnabledFor("SummonInput","In supported solo games, avoid an idle character search until the bound unsummon key goes down."))
                    Try("SummonInput",InstallSummonInput);
                if(EnabledFor("ContactBuffer","Use exact-sized local buffers for character collision contacts."))
                    Try("ContactBuffer",InstallContacts);
                if(EnabledFor("EquipmentLists","Reuse empty collections for live equipment checks. Keep every LOD refresh.")){
                    EquipmentLists.Clients=EnabledFor("ClientEquipment","Allow local equipment rendering buffers when hosting or joining.");
                    Try("EquipmentLists",InstallEquipmentLists);
                }
                SceneWork.Enabled=true;
                if(EnabledFor("SceneLists","Scan live pending and retained object lists in their original order.")){
                    Try("PendingObjects",()=>Scene(typeof(ZNetScene),"CreateObjectsSorted",nameof(SceneWork.Near),()=>SceneWork.NearInstalled));
                    Try("RetainedObjects",()=>Scene(typeof(ZDOMan),"FindDistantObjects",nameof(SceneWork.Distant),()=>SceneWork.DistantInstalled));
                }
                if(Wave.Hook && EnabledFor("FarCreations","Spread unusually large distant scene bursts across consecutive frames in single player."))Try("FarCreations",InstallWaves);
                if(EnabledFor("RoomQueries","Use temporary lists for component searches during room placement."))
                    Try("RoomQueries",()=>Scene(typeof(DungeonGenerator),"PlaceRoom",nameof(SceneWork.Rooms),()=>SceneWork.RoomInstalled));
                if(returns && RoomReturn.Hook)Try("RoomReturn",InstallReturn);
                ZonePaths.Enabled=EnabledFor("ZoneTiles","Reuse verified regular tile coordinates and matching terrain color and UV data in memory.");
                if(EnabledFor("QueuedTerrain","Avoid terrain overlap scans only when every live tile reports no queued rebuild."))
                    Try("QueuedTerrain",()=>{
                        var type=typeof(Heightmap);
                        var target=AccessTools.DeclaredMethod(type,"HaveQueuedRebuild",new[]{typeof(Vector3),typeof(float)});
                        Verify(target,Game);
                        Verify(AccessTools.DeclaredMethod(type,"HaveQueuedRebuild",Type.EmptyTypes),Game);
                        Verify(AccessTools.DeclaredMethod(type,"FindHeightmap",new[]{typeof(Vector3),typeof(float),typeof(System.Collections.Generic.List<Heightmap>)}),Game);
                        Verify(AccessTools.DeclaredMethod(type,"IsPointInside",new[]{typeof(Vector3),typeof(float)}),Game);
                        Rewrite(target,typeof(PendingTerrain),nameof(PendingTerrain.CheckArea),()=>PendingTerrain.Installed);
                        PendingTerrain.Enabled=true;
                    });
                if(EnabledFor("TerrainGrid","Reuse the last regular terrain index sequence in memory."))
                    Try("TerrainGrid",()=>Terrain("RebuildCollisionMesh",nameof(Streaming.Grid)));
                SurfaceBasis.Enabled=EnabledFor("TerrainNormals","Reuse twice-verified terrain normals and tangents only on identical vertices, UVs and triangles.");
                if(ZonePaths.Enabled)
                {
                    Logger.LogInfo("Zone axes installed="+ZonePaths.AxesInstalled);
                    Try("ZoneTileColors",()=>{
                        var target=AccessTools.DeclaredMethod(typeof(Heightmap),"RebuildRenderMesh",Type.EmptyTypes);
                        Verify(target,Game);
                        ZonePaths.PreparePaint();
                        Rewrite(target,typeof(ZonePaths),nameof(ZonePaths.Paint),()=>ZonePaths.Installed);
                    });
                }
                if(EnabledFor("TerrainHeights","Copy complete equal-length terrain lists in bulk."))
                    Try("TerrainHeights",()=>Terrain("Generate",nameof(Streaming.Heights)));
                if(EnabledFor("ShortcutModifiers","Avoid enumerator allocations while checking live BepInEx shortcut modifiers."))
                    Try("ShortcutModifiers",InstallModifiers);
                InstallPackHelpers();
                if(EnabledFor("ShortcutNames","Reuse the text of two key codes for the verified boat and cart input helpers."))
                {
                    InstallNames(Boats,"0.1.8","627a3286-5f57-42a8-b7c0-413fa9a54f0d","TeleportBoats.BoatShortcutInput");
                    InstallNames(Carts,"0.3.0","79322d0e-2ef8-47d4-97fd-867d70c3873d","TeleportCarts.CartShortcutInput");
                }
                if(EnabledFor("LegacyChecks","Avoid building modifier lists for bindings which cannot be swapped legacy defaults."))
                {
                    InstallLegacy(Boats,"0.1.8","627a3286-5f57-42a8-b7c0-413fa9a54f0d","TeleportBoats");
                    InstallLegacy(Carts,"0.3.0","79322d0e-2ef8-47d4-97fd-867d70c3873d","TeleportCarts");
                }
                if(EnabledFor("SoloWorkers","Experiment with a smaller Unity job pool on eight-thread Windows clients after entering a closed solo world."))
                {
                    workers.Foreground=EnabledFor("SoloForeground","Temporarily use above-normal priority for the focused local solo game thread when its existing priority is normal.");
                    workers.Reserve=Config.Bind("Optimizations","SoloReserve",false,
                        "Experimental three-worker comparison for the verified seven-worker Windows configuration. Leave off for the automatic plan.").Value;
                    Try("SoloWorkers",()=>{
                        bool enabled=Config.Bind("Optimizations","SceneryWorkers",true,
                            "On a reviewed eight-thread solo client with FarLands and WeatherOverhaul, use six of seven job workers. Disable for the original four-worker plan. SoloReserve takes precedence.").Value;
                        workers.Scenery=Scenery40.Present(enabled,workers.Reserve);
                        workers.Arm();
                    });
                }
                if(recoveryStarted)Recovery.Seal();
                Logger.LogInfo(CompatibilityReport.Summary(installedFeatures,skippedFeatures));
            }
            catch(Exception e)
            {
                // A failed custom log listener must not prevent cleanup.
                try{ Logger.LogWarning("Initialization stopped: "+e.GetBaseException().Message); }
                finally{ StopPatches(); }
            }
        }

        private void Try(string label,Action enable)
        {
            try { enable(); }
            catch(Exception e){
                ++skippedFeatures;
                Logger.LogInfo("Skipped "+label+": "+e.GetBaseException().Message);
                return;
            }
            ++installedFeatures;
            Logger.LogInfo("Active "+label);
        }
        private void ReviewRoutes(UnityEngine.SceneManagement.Scene scene,UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            ObjectReads.Boundary();
            ShipScratch.Boundary();
            TraderScan.Boundary();
            SeasonalRoute.Boundary();
        }

        private static void Verify(MethodInfo method,string version)
        {
            if(method==null || method.Module.ModuleVersionId!=new Guid(version))
                throw new NotSupportedException("unrecognized implementation");
            var hooks=Harmony.GetPatchInfo(method);
            if(hooks?.Owners.Count>0)
                throw new NotSupportedException(CompatibilityReport.Blocked(method,hooks));
        }

        private void Rewrite(MethodInfo method,Type owner,string name,Func<bool> applied)
        {
            try
            {
                patches.Patch(method,transpiler:new HarmonyMethod(owner,name));
                if(!applied())throw new NotSupportedException("unrecognized instructions");
            }
            catch
            {
                patches.Unpatch(method,HarmonyPatchType.Transpiler,Id);
                throw;
            }
        }

        // HarmonyX tracks raw IL manipulators separately from transpilers.
        // These exceptions allow only the reviewed prefix and recovery shapes.
        internal static bool SinglePrefix(Patches info) =>
            info!=null && info.Prefixes.Count==1 && info.Postfixes.Count==0 && info.Transpilers.Count==0 &&
            info.Finalizers.Count==0 && info.ILManipulators.Count==0;
        internal static bool SceneHooks(Patches info) =>
            info!=null && info.Prefixes.Count>=1 && info.Prefixes.Count<=2 && info.Finalizers.Count<=1 &&
            info.Postfixes.Count==0 && info.Transpilers.Count==0 && info.ILManipulators.Count==0;

        // The known RAFT prefix can decline an invalid reset. Never override
        // the decision. Observe only resets that actually completed.
        private static void VerifyReset(MethodInfo reset)
        {
            if(reset==null || reset.Module.ModuleVersionId!=new Guid(Game))
                throw new NotSupportedException("unrecognized view release");
            var info=Harmony.GetPatchInfo(reset);
            if(info==null || info.Owners.Count==0)return;
            if(SinglePrefix(info)){
                var pre=info.Prefixes[0].PatchMethod;
                if(pre!=null && pre.Module.ModuleVersionId==new Guid("a97e7d60-1119-4204-b2c4-4f74185d14a8") &&
                   pre.DeclaringType?.FullName=="ValheimVehicles.Patches.ZNetView_Patch" && pre.Name=="ZNetView_ResetZDO" &&
                   pre.ReturnType==typeof(bool) && pre.GetParameters().Length==1 && pre.GetParameters()[0].ParameterType==typeof(ZNetView))return;
            }
            throw new NotSupportedException("another view release patch is present");
        }

        private void InstallContacts()
        {
            const string physics="cac413da-cc88-40e8-a163-a80118b45fbf";
            var target=AccessTools.DeclaredMethod(typeof(Character),"OnCollisionStay",new[]{typeof(Collision)});
            if(target==null || target.Module.ModuleVersionId!=new Guid(Game))throw new NotSupportedException("grounding version");
            var hooks=Harmony.GetPatchInfo(target);
            if(hooks!=null && hooks.Owners.Count!=0){
                if(ContactRoute40.TryInstall(patches,target,hooks))return;
                if(!SinglePrefix(hooks))
                    throw new NotSupportedException("unrecognized grounding hooks ("+CompatibilityReport.Owners(hooks)+")");
                target=hooks.Prefixes[0].PatchMethod;
                if(target?.DeclaringType?.FullName!="ValheimVehicles.Patches.Character_Patch" ||
                    target.Name!="OnCollisionStay" || !target.IsStatic || target.ReturnType!=typeof(bool) ||
                    target.GetParameters().Length!=2 || target.GetParameters()[0].ParameterType!=typeof(Character) ||
                    target.GetParameters()[1].ParameterType!=typeof(Collision))
                    throw new NotSupportedException("unknown collision integration");
                Verify(target,"a97e7d60-1119-4204-b2c4-4f74185d14a8");
            }else Verify(target,Game);
            Verify(AccessTools.PropertyGetter(typeof(Collision),"contactCount"),physics);
            Verify(AccessTools.PropertyGetter(typeof(Collision),"contacts"),physics);
            Verify(AccessTools.DeclaredMethod(typeof(Collision),"GetContacts",new[]{typeof(ContactPoint[])}),physics);
            ContactBuffer.Main=System.Threading.Thread.CurrentThread.ManagedThreadId;
            Rewrite(target,typeof(ContactBuffer),nameof(ContactBuffer.Rewrite),()=>ContactBuffer.Installed);
            ContactBuffer.Enabled=true;
            Logger.LogInfo("Grounding loop "+target.DeclaringType.FullName);
        }

        private void InstallEquipmentLists()
        {
            const string engine="f3cbccc0-a7a6-4989-ab38-1135c726b330";
            const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly;
            var target=AccessTools.DeclaredMethod(typeof(VisEquipment),"UpdateLodgroup",Type.EmptyTypes);
            Verify(target,Game);
            var APIs=new System.Collections.Generic.List<MethodInfo> {
                typeof(LODGroup).GetMethod("GetLODs",flags),typeof(LODGroup).GetMethod("SetLODs",flags),
                typeof(GameObject).GetMethod("GetComponentsInternal",flags)
            };
            foreach(var m in typeof(GameObject).GetMethods(flags))
                if(m.Name=="GetComponentsInChildren" && m.IsGenericMethodDefinition){
                    APIs.Add(m);
                    APIs.Add(m.MakeGenericMethod(typeof(Renderer)));
                }
            if(APIs.Count!=11)throw new NotSupportedException("unknown component queries");
            foreach(var method in APIs)Verify(method,engine);
            EquipmentLists.Required=APIs.ToArray();
            EquipmentLists.Target=target;
            EquipmentLists.Main=System.Threading.Thread.CurrentThread.ManagedThreadId;
            try{
                Rewrite(target,typeof(EquipmentLists),nameof(EquipmentLists.Rewrite),()=>EquipmentLists.Installed);
                EquipmentLists.Enabled=true;
            }catch{EquipmentLists.Clear();throw;}
        }

        private void InstallSummonInput()
        {
            const string magic="54162f35-ce8b-4fc7-9051-df9e944991b0";
            const string bepin="fca32019-e8e4-4f4f-9f48-9fcb90a6b753";
            const string engine="aca03bea-0845-4082-bb80-2adf53969bfe";
            var info=Chainloader.PluginInfos["blacks7ar.MagicPlugin"];
            if(info.Metadata.Version.ToString()!="2.2.2" || !info.Instance)
                throw new NotSupportedException("unrecognized summons plugin");
            var type=info.Instance.GetType();
            var field=AccessTools.DeclaredField(type,"_unSummonKey");
            if(type.FullName!="MagicPlugin.Plugin" || field==null || !field.IsStatic ||
                field.FieldType!=typeof(ConfigEntry<KeyboardShortcut>) || field.GetValue(null)==null)
                throw new NotSupportedException("unknown command binding");
            var target=AccessTools.DeclaredMethod(type,"Update",Type.EmptyTypes);
            Verify(target,magic);
            var input=typeof(UnityInput);
            var backend=input.Assembly.GetType("BepInEx.LegacyInputSystem",true);
            var engineType=Type.GetType("UnityEngine.Input,UnityEngine.InputLegacyModule",true);
            var oneKey=new[]{typeof(KeyCode)};
            var required=new System.Collections.Generic.List<MethodInfo>();
            void Require(MethodInfo m,string id){
                try{Verify(m,id);}catch(NotSupportedException e){
                    throw new NotSupportedException((m?.DeclaringType?.Name??"unknown")+"."+(m?.Name??"unknown")+" "+e.Message);
                }
                required.Add(m);
            }
            Require(AccessTools.DeclaredMethod(typeof(Character),"GetAllCharacters",Type.EmptyTypes),Game);
            foreach(string name in new[]{"IsValid","IsOwner"}){
                if(name!="IsOwner")Require(AccessTools.DeclaredMethod(typeof(ZNetView),name,Type.EmptyTypes),Game);
                Require(AccessTools.DeclaredMethod(typeof(ZDO),name,Type.EmptyTypes),Game);
            }
            Require(AccessTools.DeclaredMethod(typeof(ZNetView),"GetZDO",Type.EmptyTypes),Game);
            SummonInput.Ownership=AccessTools.DeclaredMethod(typeof(ZNetView),"IsOwner",Type.EmptyTypes);
            if(SummonInput.Ownership==null || SummonInput.Ownership.Module.ModuleVersionId!=new Guid(Game) ||
               !SummonInput.OwnerHook())throw new NotSupportedException("other ownership patch");
            Require(AccessTools.PropertyGetter(field.FieldType,"Value"),bepin);
            Require(AccessTools.PropertyGetter(typeof(KeyboardShortcut),"MainKey"),bepin);
            Require(AccessTools.DeclaredMethod(typeof(KeyboardShortcut),"IsDown",Type.EmptyTypes),bepin);
            Require(AccessTools.PropertyGetter(input,"Current"),bepin);
            Require(AccessTools.DeclaredMethod(backend,"GetKeyDown",oneKey),bepin);
            Require(AccessTools.DeclaredMethod(engineType,"GetKeyDown",oneKey),engine);
            Require(AccessTools.DeclaredMethod(engineType,"GetKeyDownInt",oneKey),engine);
            if(UnityInput.Current.GetType()!=backend)
                throw new NotSupportedException("unrecognized input backend");
            SummonInput.Target=target;SummonInput.Binding=field;SummonInput.Backend=backend;
            SummonInput.Main=System.Threading.Thread.CurrentThread.ManagedThreadId;
            SummonInput.Required=required.ToArray();
            try{
                Rewrite(target,typeof(SummonInput),nameof(SummonInput.Rewrite),()=>SummonInput.Installed);
                SummonInput.Enabled=true;
            }catch{SummonInput.Clear();throw;}
        }

        private void InstallWaves()
        {
            Verify(AccessTools.DeclaredMethod(typeof(ZNetScene),"ZDOCompare"),Game);
            Verify(AccessTools.PropertyGetter(typeof(ZDO),"Type"),Game);
            Verify(AccessTools.DeclaredMethod(typeof(Utils),"CompareFloats",new[]{typeof(float),typeof(float)}),"a12c5259-df2c-44c7-a06f-8aba1b23683b");
            var target=AccessTools.DeclaredMethod(typeof(ZNetScene),"CreateDistantObjects",
                new[]{typeof(System.Collections.Generic.List<ZDO>),typeof(int),typeof(int).MakeByRefType()});
            Verify(target,Game);
            var timer=AccessTools.DeclaredField(typeof(ZNetScene),"m_createDestroyTimer");
            if(timer?.FieldType!=typeof(float))throw new NotSupportedException("scene clock changed");
            try{
                patches.Patch(target,prefix:new HarmonyMethod(typeof(Wave),nameof(Wave.Resume)),
                    transpiler:new HarmonyMethod(typeof(Wave),nameof(Wave.Distant)));
                if(!Wave.FarHook)throw new NotSupportedException("distant work limit");
                Wave.Enabled=Wave.Installed=true;
            }
            catch{
                patches.Unpatch(target,HarmonyPatchType.All,Id);throw;
            }
        }

        private void InstallViewScan()
        {
            var method=AccessTools.DeclaredMethod(typeof(ZNetScene),"RemoveObjects");
            if(method==null || method.Module.ModuleVersionId!=new Guid(Game))throw new NotSupportedException("scene version");
            var info=Harmony.GetPatchInfo(method);
            var vehicles=RaftReview.Live();
            if(vehicles!=null && vehicles.ManifestModule.ModuleVersionId==new Guid("ee6dc9d2-94f1-44de-aa25-158972b51f2f")){
                InstallRetainedVehicleScan(vehicles,info);
                return;
            }
            if(!SceneHooks(info))throw new NotSupportedException("scene hooks differ");
            // Leave the scene method and its recovery finalizer completely intact.
            if(info.Finalizers.Count==1){
                var guard=info.Finalizers[0].PatchMethod;
                if(guard?.DeclaringType?.FullName!="TherzieLibrary.ZNetSceneDeadViewGuard" ||
                   guard.Name!="Finalizer" || !guard.IsStatic || guard.ReturnType!=typeof(Exception) ||
                   guard.GetParameters().Length!=2 || guard.GetParameters()[0].ParameterType!=typeof(Exception) ||
                   guard.GetParameters()[1].ParameterType!=typeof(ZNetScene))
                    throw new NotSupportedException("unknown scene recovery");
                Verify(guard,"2e26dc12-7e3f-4821-b786-3841bab06706");
            }
            // In this pair, the second prefix first tests __runOriginal and
            // returns immediately when the vehicle prefix has handled the call.
            MethodInfo hook=null;
            foreach(var prefix in info.Prefixes){
                var fn=prefix.PatchMethod;
                if(fn?.DeclaringType?.FullName=="ZdoWatcher.ZdoWatcher.Config.InvalidZNetScenePatch" &&
                    fn.Name=="RemoveObjects" && fn.IsStatic && fn.ReturnType==typeof(bool) &&
                    prefix.priority<600 && fn.GetParameters().Length==4 &&
                    fn.GetParameters()[3].Name=="__runOriginal" && fn.GetParameters()[3].ParameterType==typeof(bool)){
                    Verify(fn,"b4ea38eb-51dd-4f37-b1c7-19566404f416");
                    continue;
                }
                if(hook!=null || prefix.priority!=600)throw new NotSupportedException("unrecognized priority");
                hook=fn;
            }
            if(hook?.DeclaringType?.FullName!="ValheimVehicles.Patches.ZNetScene_Patch" ||
               hook.Name!="RemoveObjects_Prefix" || !hook.IsStatic || hook.ReturnType!=typeof(bool))
                throw new NotSupportedException("unrecognized vehicle support");
            Verify(hook,"a97e7d60-1119-4204-b2c4-4f74185d14a8");
            Verify(AccessTools.DeclaredMethod(typeof(ZNetView),"GetZDO",Type.EmptyTypes),Game);
            Verify(AccessTools.PropertyGetter(typeof(ZDO),"TempRemoveEarmark"),Game);
            var type=Chainloader.PluginInfos["zolantris.ZdoWatcher"].Instance.GetType().Assembly.GetType("ZdoWatcher.ZdoWatcher.Config.InvalidZNetScenePatch");
            if(type==null)throw new NotSupportedException("watcher type");
            ViewScan.Purge=AccessTools.DeclaredMethod(type,"PurgeDestroyedInstances",new[]{typeof(ZNetScene),typeof(byte)});
            Verify(ViewScan.Purge,"b4ea38eb-51dd-4f37-b1c7-19566404f416");
            ViewScan.Pending=AccessTools.DeclaredField(type,"DestroyedInstanceZdos");
            if(ViewScan.Pending?.FieldType!=typeof(System.Collections.Generic.List<ZDO>) || !ViewScan.Pending.IsStatic)
                throw new NotSupportedException("recovery list");
            Rewrite(hook,typeof(ViewScan),nameof(ViewScan.Rewrite),()=>ViewScan.Installed);
            ViewScan.Enabled=true;

        }

        // Limit the rewrite to RAFT's own two adjacent scans. Other prefixes
        // on the game's RemoveObjects are outside the rewritten method. Every
        // invocation still enters RAFT and keeps the original retention code.
        private void InstallRetainedVehicleScan(Assembly vehicle,Patches scene)
        {
            const string raft="ee6dc9d2-94f1-44de-aa25-158972b51f2f";
            const string watcher="f3c43e77-958a-4627-983e-a7da35a650ed";
            if(scene==null || !Chainloader.PluginInfos.TryGetValue("zolantris.ZdoWatcher",out var entry) ||
               entry.Instance==null || entry.Metadata.Version.ToString()!="1.2.0")throw new NotSupportedException("watcher");
            var owner=entry.Instance.GetType().Assembly;
            if(owner.IsDynamic || owner.ManifestModule.ModuleVersionId!=new Guid(watcher) ||
               !string.Equals(System.IO.Path.GetDirectoryName(owner.Location),System.IO.Path.GetDirectoryName(vehicle.Location),
                   StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("watcher family");
            var type=owner.GetType("ZdoWatcher.ZdoWatcher.Config.InvalidZNetScenePatch",true);
            var purger=AccessTools.DeclaredField(type,"Purger");
            if(purger==null || !purger.IsStatic || !purger.IsInitOnly || !purger.FieldType.IsGenericType ||
               purger.FieldType.GetGenericTypeDefinition().FullName!="ZdoWatcher.ZdoWatcher.Services.DestroyedInstancePurger`1" ||
               purger.FieldType.GetGenericArguments()[0]!=typeof(ZDO))throw new NotSupportedException("purger");
            var pending=AccessTools.DeclaredField(purger.FieldType,"_destroyed");
            if(pending==null || pending.IsStatic || !pending.IsInitOnly || pending.FieldType!=typeof(System.Collections.Generic.List<ZDO>) ||
               !(pending.GetValue(purger.GetValue(null)) is System.Collections.Generic.List<ZDO> empty))
                throw new NotSupportedException("watcher list");
            var purge=AccessTools.DeclaredMethod(type,"PurgeDestroyedInstances",new[]{typeof(ZNetScene),typeof(byte)});
            var scan=AccessTools.DeclaredMethod(purger.FieldType,"Purge");
            var get=AccessTools.DeclaredMethod(typeof(ZNetView),"GetZDO",Type.EmptyTypes);
            var mark=AccessTools.PropertyGetter(typeof(ZDO),"TempRemoveEarmark");
            var live=AccessTools.DeclaredMethod(typeof(UnityEngine.Object),"op_Implicit",new[]{typeof(UnityEngine.Object)});
            var hook=AccessTools.DeclaredMethod(vehicle.GetType("ValheimVehicles.Patches.ZNetScene_Patch",true),
                "RemoveObjects_Prefix",new[]{typeof(ZNetScene),typeof(System.Collections.Generic.List<ZDO>),
                    typeof(System.Collections.Generic.List<ZDO>)});
            Verify(hook,raft);Verify(purge,watcher);Verify(scan,watcher);
            Verify(get,Game);Verify(mark,Game);
            if(live==null || Harmony.GetPatchInfo(live)?.Owners.Count>0 ||
               !hook.IsStatic || hook.ReturnType!=typeof(bool) || !purge.IsStatic || purge.ReturnType!=typeof(void) ||
               scan.IsStatic || scan.ReturnType!=typeof(int) || purge.GetMethodBody().GetILAsByteArray().Length!=174 ||
               scan.GetMethodBody().GetILAsByteArray().Length!=218 || hook.GetMethodBody().GetILAsByteArray().Length!=385)
                throw new NotSupportedException("vehicle signature");
            int seen=0;
            foreach(var prefix in scene.Prefixes)
                if(prefix.PatchMethod==hook && prefix.owner=="zolantris.ValheimRAFT")seen++;
            if(seen!=1)throw new NotSupportedException("vehicle registration");
            ViewScan.Dependencies=new[]{purge,scan,get,mark,live};
            ViewScan.WatcherEmpty=empty;
            ViewScan.VehicleHook=hook;
            ViewScan.Pending=AccessTools.DeclaredField(typeof(ViewScan),nameof(ViewScan.WatcherEmpty));
            ViewScan.Purge=purge;
            try{
                Rewrite(hook,typeof(ViewScan),nameof(ViewScan.Rewrite),()=>ViewScan.Installed);
                ViewScan.Enabled=true;
            }catch{ViewScan.Release();throw;}
        }

        private void InstallOrderedRemoval()
        {
            if(!Chainloader.PluginInfos.TryGetValue("RustyMods.Seasonality",out var info) ||
               info.Metadata.Version.ToString()!="3.8.7")throw new NotSupportedException("palette integration unavailable");
            var component=info.Instance.GetType().Assembly.GetType("Seasonality.RandomColors",true);
            var target=AccessTools.DeclaredMethod(component,"OnDestroy",Type.EmptyTypes);
            Verify(target,"d36925aa-6665-489d-8477-a7bf469ab3f5");
            // Absence is the expected case. A declared override must opt out.
            const BindingFlags ownMethods=BindingFlags.DeclaredOnly|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
            if(component.GetMethod("Equals",ownMethods,null,new[]{typeof(object)},null)!=null)
                throw new NotSupportedException("custom equality");
            Rewrite(target,typeof(OrderedRemoval),nameof(OrderedRemoval.Rewrite),()=>OrderedRemoval.Installed);
            OrderedRemoval.Enabled=true;
        }

        private void InstallReturn()
        {
            var scene=AccessTools.DeclaredMethod(typeof(ZNetScene),"Update",Type.EmptyTypes);
            var reset=AccessTools.DeclaredMethod(typeof(ZNetView),"ResetZDO",Type.EmptyTypes);
            VerifyReset(reset);
            Verify(scene,Game);
            foreach(var name in new[]{"Awake","OnEnable"})Verify(AccessTools.DeclaredMethod(typeof(Room),name),Game);
            var original=AccessTools.DeclaredMethod(typeof(SoftReferenceableAssets.SoftReferenceUtility),"Instantiate",
                new[]{typeof(SoftReferenceableAssets.SoftReference<GameObject>),typeof(Vector3),typeof(Quaternion),typeof(Transform)});
            Verify(original,"2fe88dd4-c34a-43fa-a630-97eafc55f5a9");
            try{
                patches.Patch(scene,prefix:new HarmonyMethod(typeof(RoomReturn),nameof(RoomReturn.Enter)),
                    finalizer:new HarmonyMethod(typeof(RoomReturn),nameof(RoomReturn.Leave)));
                patches.Patch(reset,postfix:new HarmonyMethod(typeof(RoomReturn),nameof(RoomReturn.OnReset)));
                RoomReturn.Installed=RoomReturn.Enabled=true;
            }catch{
                patches.Unpatch(reset,HarmonyPatchType.Postfix,Id);
                patches.Unpatch(scene,HarmonyPatchType.Finalizer,Id);
                patches.Unpatch(scene,HarmonyPatchType.Prefix,Id);
                throw;
            }
        }

        private void OnEnable(){ObjectReads.Resume();epic.Queue();slots.Queue();focus.Queue();horse.Queue();}
        private void CheckBoundary(EpicRecheck watch,string name)
        {
            var state=watch.Tick();
            if(state==EpicRecheck.Result.Idle || state==EpicRecheck.Result.Healthy)return;
            try{Logger.LogInfo(name+" boundary review "+state);}catch(Exception){}
        }
        private void LateUpdate()
        {
            ObjectReads.Boundary();
            RoomReturn.Tick();workers.Tick();frames.Tick();
            if(epic.Pending)CheckBoundary(epic,nameof(PackWork.Handlers));
            if(slots.Pending)CheckBoundary(slots,nameof(PackWork.SlotKeys));
            if(focus.Pending)CheckBoundary(focus,nameof(PackWork.Focus));
            if(horse.Pending)CheckBoundary(horse,nameof(PackWork.Horse));
        }
        private void OnDisable(){ObjectReads.Suspend();SeasonalRoute.Stop();ContactRoute40.Stop();workers.Release();frames.Release();}
        private void OnApplicationFocus(bool focused){if(!focused){workers.Release();frames.Release();}}

        private void Scene(Type type,string name,string edit,Func<bool> applied)
        {
            const string utils="a12c5259-df2c-44c7-a06f-8aba1b23683b";
            MethodInfo target;
            if(type==typeof(DungeonGenerator)){
                target=AccessTools.DeclaredMethod(type,name,new[]{typeof(DungeonDB.RoomData),typeof(Vector3),typeof(Quaternion),typeof(RoomConnection),typeof(ZoneSystem.SpawnMode)});
                Verify(AccessTools.DeclaredMethod(typeof(Utils),"IsEnabledInheirarcy"),utils);
                var query=AccessTools.DeclaredMethod(typeof(Utils),"GetEnabledComponentsInChildren");
                Verify(query,utils);
                foreach(var arg in new[]{typeof(ZNetView),typeof(RandomObject),typeof(RandomSpawn)})
                    Verify(query.MakeGenericMethod(arg),utils);
            }else{
                target=AccessTools.DeclaredMethod(type,name);
                Verify(AccessTools.PropertyGetter(typeof(ZDO),type==typeof(ZNetScene)?"Created":"Distant"),Game);
                if(type==typeof(ZNetScene)){
                    Verify(AccessTools.DeclaredMethod(typeof(ZDO),"GetPosition",Type.EmptyTypes),Game);
                    Verify(AccessTools.DeclaredMethod(typeof(Utils),"DistanceSqr",new[]{typeof(Vector3),typeof(Vector3)}),utils);
                }
            }
            Verify(target,Game);
            Rewrite(target,typeof(SceneWork),edit,applied);
        }

        private void Terrain(string name,string rewrite)
        {
            var target=AccessTools.DeclaredMethod(typeof(Heightmap),name,Type.EmptyTypes);
            Verify(target,Game);
            Streaming.Installed=false;
            Rewrite(target,typeof(Streaming),rewrite,()=>Streaming.Installed);
        }

        private void InstallPackHelpers()
        {
            Pack("htd.sam","2.4.3","f207c05b-d64e-4810-9620-892c91093f7a","ValheimSkapekeysAndMore.HelperMethods","GetVariantAndLevelValues",
                 nameof(PackWork.SlotKeys),"Reuse equipment key text only. Read every live variant and level.");
            Pack("Therzie.Warfare","2.0.0","b3e58d0e-1f6e-412c-b864-f5da61480617","Warfare.RuneForgeUIView","FocusedField",
                 nameof(PackWork.Focus),"Read the event system once per focus check.");
            Pack("Raelaziel.OdinHorse","1.9.5","5fa6b146-7efe-4e9e-afe4-e17a0901ec25","OdinHorse.OdinHorse+MonsterAI_UpdateAI_WaitPatch","Prefix",
                 nameof(PackWork.Horse),"Read the same live game object once per waiting check.");
            Pack("randyknapp.mods.epicloot","0.16.3","56d9b7ee-ff22-4e70-83e5-f84c96a431ba","EpicLoot.AnimationSpeedManager","wrapper",
                 nameof(PackWork.Handlers),"Call every animation handler in order without allocating a closure.");
        }
        // An exact plugin version selects a reviewed module. Verify checks its identity
        // and patch owners before the instruction checks in PackWork run.
        internal static string PackBuild(string id,string actual,string prior,string build,string helper)
        {
            if(actual==prior)return build;
            if(id=="randyknapp.mods.epicloot" && helper==nameof(PackWork.Handlers) && actual=="0.16.4")
                return "b26549c0-7263-4a94-8f6f-46f42be22440";
            throw new NotSupportedException("unsupported plugin version");
        }
        private void Pack(string id,string version,string build,string type,string name,string helper,string description)
        {
            if(!Chainloader.PluginInfos.TryGetValue(id,out var info) || !EnabledFor(helper,description))return;
            Try(helper,()=>{
                if(info.Instance==null)throw new NotSupportedException("plugin instance unavailable");
                var plugin=info.Instance.GetType();
                var actual=info.Metadata.Version;
                bool adaptive=id==EpicProof.Id && helper==nameof(PackWork.Handlers) &&
                              EpicProof.Candidate(id,actual,plugin.Module.ModuleVersionId);
                bool getter=PackGuard.Reread(id,actual,helper,plugin.Module.ModuleVersionId);
                bool expanded=adaptive || (getter && !AdaptiveRoute.KnownGetter(helper,actual,plugin.Module.ModuleVersionId));
                if(expanded && !Recovery.Enabled)throw new NotSupportedException("adaptive helper disabled");
                if(!adaptive && !getter)build=PackBuild(id,actual.ToString(),version,build,helper);
                var t=plugin.Assembly.GetType(type,true);
                var method=AccessTools.DeclaredMethod(t,name);
                if(adaptive){
                    if(!EpicProof.Adaptive(plugin,info.Metadata.GUID,actual,method))
                        throw new NotSupportedException("unrecognized Epic Loot handler implementation");
                }else if(getter){
                    if(info.Metadata.GUID!=id || !EpicProof.Clean(method))
                        throw new NotSupportedException("changed getter or dependencies");
                }else Verify(method,build);
                if(PackGuard.Candidate(helper,id,actual)){
                    bool evidence=PackGuard.Reviewed(plugin,id,actual,helper,method,null);
                    Logger.LogInfo("Getter proof "+helper+" matches="+evidence+" newModule="+getter);
                    if(!evidence)throw new NotSupportedException("getter changed during review in "+CompatibilityReport.Owner(id)+" "+actual+". Retained its original logic.");
                }
                if(!method.IsStatic)throw new NotSupportedException("changed helper");
                PackWork.Applied=null;
                EpicRecheck watch;
                switch(helper){
                    case nameof(PackWork.SlotKeys):watch=slots;break;
                    case nameof(PackWork.Focus):watch=focus;break;
                    case nameof(PackWork.Horse):watch=horse;break;
                    case nameof(PackWork.Handlers):watch=epic;break;
                    default:throw new NotSupportedException("unrecognized helper");
                }
                string key="helper."+helper;
                string title=helper==nameof(PackWork.Handlers)?"Epic Loot handlers":
                    helper==nameof(PackWork.Focus)?"Warfare focus":"OdinHorse checks";
                string fp=expanded?AdaptiveRoute.HelperFingerprint(id,actual,helper,method):null;
                if(expanded && !Recovery.Begin(key,title,fp))
                    throw new NotSupportedException("adaptive helper activation unavailable");
                bool ready=false;
                bool begun=false;
                try{
                    watch.Begin(method,plugin,actual,patches);
                    begun=true;
                    watch.Subscribe();
                    PackGuard.Handoff=null;
                    patches.Patch(method,transpiler:new HarmonyMethod(typeof(PackWork),helper));
                    if(PackGuard.Candidate(helper,id,actual))
                        Logger.LogInfo("Getter handoff "+helper+" proof="+(PackGuard.Handoff??"absent")+" applied="+(PackWork.Applied==helper));
                    if(PackWork.Applied!=helper || !watch.Bind())
                        throw new NotSupportedException("dependent method or owner changed");
                    ready=true;
                }finally{
                    try{if(begun)watch.Finish(ready);}
                    finally{if(expanded)Recovery.Finish(key,ready);}
                }
                if(expanded)helperReports.Add(()=>{
                    if(watch.Declined>0)Recovery.Decline(key,title,fp,"late dependency change");
                    else{
                        long uses=helper==nameof(PackWork.Handlers)?PackWork.HandlerRuns:
                            helper==nameof(PackWork.Focus)?PackWork.FocusReads:PackWork.HorseReads;
                        Recovery.Observed(key,uses);
                    }
                });
            });
        }
        internal static string ShortcutBuild(string id,string actual,string prior,string build)
        {
            if(actual==prior)return build;
            if(id==Boats && actual=="0.1.9")return "519694a4-1fb9-4e17-80d8-aef00e54f6e0";
            if(id==Carts && actual=="0.3.1")return "ff377c1d-be94-47a5-97c0-e210e8c3afe9";
            throw new NotSupportedException("unsupported plugin version");
        }
        private void InstallNames(string guid,string version,string build,string type)
        {
            if(!Chainloader.PluginInfos.TryGetValue(guid,out var info))return;
            Try(guid,()=>{
                build=ShortcutBuild(guid,info.Metadata.Version.ToString(),version,build);
                if(info.Instance==null)
                    throw new NotSupportedException("unsupported plugin version");
                var target=info.Instance.GetType().Assembly.GetType(type,true).GetMethod("TrySuppress",
                    BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
                Verify(target,build);
                if(target.ReturnType!=typeof(bool) || target.GetParameters().Length!=2 ||
                   target.GetParameters()[0].ParameterType!=typeof(string))
                    throw new NotSupportedException("different key check");
                InputNames.Replaced=0;
                Rewrite(target,typeof(InputNames),nameof(InputNames.Rewrite),()=>InputNames.Replaced==3);
            });
        }

        private void InstallLegacy(string id,string version,string build,string ns)
        {
            if(!Chainloader.PluginInfos.TryGetValue(id,out var info))return;
            Try(id+" legacy check",()=>{
                build=ShortcutBuild(id,info.Metadata.Version.ToString(),version,build);
                if(info.Instance==null)
                    throw new NotSupportedException("unsupported plugin version");
                var t=info.Instance.GetType();
                var shortcut=typeof(KeyboardShortcut);
                var target=AccessTools.DeclaredMethod(t,"NormalizeLegacyHotkey",new[]{shortcut});
                var compare=t.Assembly.GetType(ns+".LegacyShortcutOrder",true);
                Verify(target,build);
                Verify(AccessTools.DeclaredMethod(compare,"IsSwappedDefault"),build);
                Verify(AccessTools.PropertyGetter(shortcut,"MainKey"),"fca32019-e8e4-4f4f-9f48-9fcb90a6b753");
                Verify(AccessTools.PropertyGetter(shortcut,"Modifiers"),"fca32019-e8e4-4f4f-9f48-9fcb90a6b753");
                if(!target.IsStatic || target.ReturnType!=shortcut)
                    throw new NotSupportedException("changed shortcut signature");
                if(!LegacyGuard.Install(target,AccessTools.DeclaredMethod(compare,"IsSwappedDefault"),
                    AccessTools.PropertyGetter(shortcut,"MainKey"),AccessTools.PropertyGetter(shortcut,"Modifiers"),patches))
                    throw new NotSupportedException("binding hooks already modified");
            });
        }

        // Both pinned comparators require LeftShift as the primary key before
        // any modifier could match. Let the owner handle every such binding.
        internal static bool Legacy(KeyboardShortcut __0,ref KeyboardShortcut __result)
        {
            if(__0.MainKey==KeyCode.LeftShift)return true;
            ++unchanged;
            __result=__0;
            return false;
        }

        private void InstallTerrainWait()
        {
            var owner=typeof(HeightmapBuilder);
            var target=AccessTools.DeclaredMethod(owner,"RequestTerrainSync");
            foreach(var key in new[]{"RequestTerrain","RequestTerrainSync","IsTerrainReady","BuildThread","Build","Dispose"})
                Verify(AccessTools.DeclaredMethod(owner,key),Game);
            Verify(AccessTools.DeclaredMethod(typeof(HeightmapBuilder.HMBuildData),"IsEqual"),Game);
            Verify(AccessTools.PropertyGetter(typeof(WorldGenerator),"instance"),Game);
            var fields=new[]{typeof(Vector3),typeof(int),typeof(float),typeof(bool),typeof(WorldGenerator)};
            var parameters=target.GetParameters();
            if(target.IsStatic || parameters.Length!=5 || target.ReturnType!=typeof(HeightmapBuilder.HMBuildData))
                throw new NotSupportedException("terrain poll changed");
            for(int i=0;i<5;i++)if(parameters[i].ParameterType!=fields[i])throw new NotSupportedException("terrain arguments changed");
            TerrainWait.MainThread=System.Threading.Thread.CurrentThread.ManagedThreadId;
            Rewrite(target,typeof(TerrainWait),nameof(TerrainWait.Rewrite),()=>TerrainWait.Installed);
            TerrainWait.Enabled=true;
        }

        private void InstallEdgeOrder()
        {
            const string module="220e0743-03c3-41c4-8e8e-be5ac5fddf62";
            var path=typeof(Pathfinding);
            var edge=typeof(System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<Vector3,UnityEngine.AI.NavMeshLinkInstance>>);
            var target=AccessTools.DeclaredMethod(path,"ConnectAlongEdge");
            Verify(target,Game);
            if(target.IsStatic || target.ReturnType!=typeof(void) || target.GetParameters().Length!=5 ||
               target.GetParameters()[0].ParameterType!=edge)throw new NotSupportedException("edge signature");
            foreach(string name in new[]{"FindGround","CompareLinks","RebuildLinks","GetSettings","TimeoutTiles","DestroyQueuedNavmeshData"})
                Verify(AccessTools.DeclaredMethod(path,name),Game);
            Verify(AccessTools.DeclaredMethod(path,"ClearLinks",new[]{edge}),Game);
            var nav=typeof(UnityEngine.AI.NavMesh);
            Verify(AccessTools.DeclaredMethod(nav,"AddLink",new[]{typeof(UnityEngine.AI.NavMeshLinkData)}),module);
            foreach(string name in new[]{"IsLinkActive","IsLinkValid","IsLinkOccupied","GetLinkOwner","RemoveLink"})
                Verify(AccessTools.DeclaredMethod(nav,name,new[]{typeof(UnityEngine.AI.NavMeshLinkInstance)}),module);
            Verify(AccessTools.PropertyGetter(typeof(UnityEngine.AI.NavMeshBuildSettings),"agentTypeID"),module);
            Verify(AccessTools.PropertyGetter(typeof(UnityEngine.AI.NavMeshLinkInstance),"valid"),module);
            Rewrite(target,typeof(EdgeLinks),nameof(EdgeLinks.Rewrite),()=>EdgeLinks.Installed);
            EdgeLinks.Enabled=true;
        }

        private int communityReads;
        private void InstallObjectReads()
        {
            int observedCommunity=0;
            const string utilsModule="a12c5259-df2c-44c7-a06f-8aba1b23683b";
            if(typeof(Harmony).Module.ModuleVersionId!=new Guid("474744d6-5d8e-460f-a08c-d5fd82b5d65f"))
                throw new NotSupportedException("unverified ownership observer");
            var z=typeof(ZDOID);
            var shared=new[]{AccessTools.DeclaredMethod(z,"GetHashCode",Type.EmptyTypes),
                AccessTools.DeclaredMethod(z,"Equals",new[]{z}),
                AccessTools.DeclaredMethod(z,"GetUserID",new[]{typeof(ushort)}),
                AccessTools.PropertyGetter(z,"UserKey"),AccessTools.PropertyGetter(z,"ID")};
            foreach(var item in shared)Verify(item,Game);
            var helper=typeof(ZDOHelper);
            var methods=new System.Collections.Generic.List<MethodInfo>();
            var plan=new ObjectReads.Plan();
            foreach(var type in new[]{typeof(int),typeof(float),typeof(long),typeof(string),typeof(Vector3),typeof(Quaternion)}){
                string name=type==typeof(int)?"GetInt":type==typeof(float)?"GetFloat":type==typeof(long)?"GetLong":
                    type==typeof(string)?"GetString":type==typeof(Vector3)?"GetVec3":"GetQuaternion";
                var dict=typeof(BinarySearchDictionary<,>).MakeGenericType(typeof(int),type);
                foreach(bool output in new[]{false,true})try{
                    var last=output?type.MakeByRefType():type;
                    var method=AccessTools.DeclaredMethod(typeof(ZDOExtraData),name,new[]{z,typeof(int),last});
                    var hooks=method==null?null:Harmony.GetPatchInfo(method);
                    if(method!=null && ObjectReads.CommunityRead(hooks))
                    {
                        ++communityReads;
                        continue;
                    }
                    // A new VCP build may have a different MVID or metadata token.
                    // This only groups a refusal. It never enables a rewrite.
                    if(hooks?.Owners.Count>0 && CompatibilityReport.ObservedAccessor(hooks)){
                        ++observedCommunity;
                        continue;
                    }
                    Verify(method,Game);
                    if(!method.IsStatic || method.ReturnType!=(output?typeof(bool):type))
                        throw new NotSupportedException("object value signature");
                    var fn=AccessTools.DeclaredMethod(helper,output?"GetValue":"GetValueOrDefault");
                    Verify(fn,Game);
                    var closed=fn.MakeGenericMethod(type);
                    var lookup=AccessTools.DeclaredMethod(dict,output?"TryGetValue":"GetValueOrDefault",new[]{typeof(int),last});
                    Verify(closed,Game);
                    Verify(lookup,utilsModule);
                    plan.Add(method,closed,lookup,shared);
                    methods.Add(method);
                }catch(NotSupportedException){
                    Logger.LogInfo("Skipped object accessor "+name+(output?" out":" default")+" due to changed method or owner.");
                }
            }
            if(observedCommunity>0){
                string reason=observedCommunity+" object reads already patched by Valheim Community Patch. Oathforge left them unchanged.";
                if(methods.Count==0 && observedCommunity==12)throw new NotSupportedException(reason);
                Logger.LogInfo(reason);
            }
            if(communityReads>0)Logger.LogInfo("Leaving "+communityReads+" object accessors with existing ValheimCommunityPatch hooks.");
            if(methods.Count==0)throw new NotSupportedException(communityReads==12?
                "all accessors already have ValheimCommunityPatch hooks":"no clean object accessors");
            ObjectReads.Start(plan);
            int installed=0;
            try{
                foreach(var method in methods){
                    try{
                        Verify(method,Game);
                        ObjectReads.Applied=false;
                        ObjectReads.Pending=method;
                        Rewrite(method,typeof(ObjectReads),nameof(ObjectReads.Replace),()=>ObjectReads.Applied);
                        installed|=plan.Bit(method);
                        ++ObjectReads.Installed;
                    }catch(NotSupportedException){
                        Logger.LogInfo("Skipped object accessor "+method.Name+" during final review.");
                    }finally{ObjectReads.Pending=null;}
                }
                ObjectReads.Enable(installed);
                if(plan.Active==0)throw new NotSupportedException("all object accessors declined");
            }catch{
                ObjectReads.Stop();
                foreach(var method in methods)
                    if((installed&plan.Bit(method))!=0 && Harmony.GetPatchInfo(method)?.Owners.Contains(Id)==true)
                        patches.Unpatch(method,HarmonyPatchType.Transpiler,Id);
                ObjectReads.Installed=0;
                throw;
            }
        }

        private void InstallModifiers()
        {
            var t=typeof(KeyboardShortcut);
            var target=AccessTools.DeclaredMethod(t,"ModifierKeyTest",Type.EmptyTypes);
            Verify(target,"fca32019-e8e4-4f4f-9f48-9fcb90a6b753");
            var chord=AccessTools.DeclaredField(t,"_allKeys");
            var blocked=AccessTools.DeclaredField(t,"_modifierBlockKeyCodes");
            if(target.IsStatic || target.ReturnType!=typeof(bool) ||
               chord?.FieldType!=typeof(KeyCode[]) || chord.IsStatic ||
               blocked?.FieldType!=typeof(KeyCode[]) || !blocked.IsStatic ||
               Harmony.GetPatchInfo(AccessTools.PropertyGetter(t,"MainKey"))?.Owners.Count>0)
                throw new NotSupportedException("shortcut implementation changed");
            patches.Patch(target,prefix:new HarmonyMethod(typeof(Plugin),nameof(Modifiers)));
        }

        private static bool Modifiers(KeyCode[] ____allKeys,KeyCode[] ____modifierBlockKeyCodes,ref bool __result)
        {
            if(____modifierBlockKeyCodes==null || ____allKeys==null || ____allKeys.Length==0)return true;
            ++modifierCalls;
            __result=ShortcutChecks.Match(____allKeys,____modifierBlockKeyCodes,ReadKey);
            return false;
        }
        private void OnApplicationQuit()
        {
            FinishRecovery();
            LegacyGuard.Stop();epic.Stop();slots.Stop();focus.Stop();horse.Stop();
            Logger.LogInfo("Helper boundaries focus="+focus.Verified+"/"+focus.Declined+
                " horse="+horse.Verified+"/"+horse.Declined+" slots="+slots.Verified+"/"+slots.Declined);
            Logger.LogInfo("Handlers checks healthy="+epic.Verified+" changed="+epic.Declined);
            workers.Disarm();
            frames.Disarm();
            Logger.LogInfo(frames.State());
            Logger.LogInfo(ShipScratch.Report());
            Logger.LogInfo(RailHashes.Report());
            Logger.LogInfo(TraderScan.Report());
            Logger.LogInfo(ContactRoute40.Report());
            Logger.LogInfo("Solo thread raised="+workers.Raised+" returned="+workers.Returned+" declined="+workers.Declined);
            Logger.LogInfo("Solo workers original="+workers.Original+" chosen="+workers.Chosen+" applied="+workers.Applied+
                " restored="+workers.Restored+" conflicts="+workers.Conflicts+" failures="+workers.Failures);
            Logger.LogInfo("Pack checks keys="+PackWork.KeyHits+" focus="+PackWork.FocusReads+
                " horse="+PackWork.HorseReads+" handlers="+PackWork.HandlerRuns+" sceneChecks="+ViewScan.Checks+
                " deferredKeySites="+InputNames.Deferred);
            Logger.LogInfo("Vehicle scan late owner fallbacks="+ViewScan.OwnerChanges);
            Logger.LogInfo("Seasonal names checks="+SeasonalNames.Reads+" reused="+SeasonalNames.Hits+
                " learned="+SeasonalNames.Learned+" reviews="+SeasonalRoute.Reviews+
                " retired="+SeasonalRoute.Retired+" failures="+SeasonalNames.Faults);
            Logger.LogInfo("Vehicle comparison bulk="+ViewScan.CopyCalls+" direct="+ViewScan.DirectCalls+
                " normalized ticks="+ViewScan.CopyTicks+"/"+ViewScan.DirectTicks);
            Logger.LogInfo("Vehicle scans="+ViewScan.Sweeps+" visited="+ViewScan.Visits+" original recovery="+ViewScan.Recovery+" errors="+ViewScan.Failures+
                           " ordered arrays="+OrderedRemoval.ArrayScans+" array fallbacks="+OrderedRemoval.ArrayFailures+
                           " retired groups="+RoomReturn.DrainFrames+" templates="+RoomReturn.Drained);
            Logger.LogInfo("Seasonal removal calls="+OrderedRemoval.Calls+" exact="+OrderedRemoval.Fast+" normal="+OrderedRemoval.Original+
                  " visited="+OrderedRemoval.Entries+" peak="+OrderedRemoval.Maximum);
            Logger.LogInfo("Room returns parked="+RoomReturn.Parked+" reused="+RoomReturn.Reused+" missed="+RoomReturn.Mismatch+
                " expired="+RoomReturn.Expired+" waiting="+RoomReturn.Waiting+" rejected="+RoomReturn.Rejected+
                " errors="+RoomReturn.Errors+" reason="+RoomReturn.Reason);
            Logger.LogInfo("Terrain waits="+TerrainWait.Waits+" behind="+TerrainWait.Behind+" moved="+TerrainWait.Moved+
                " ahead="+TerrainWait.Ahead+" rejected="+TerrainWait.Rejected+" faults="+TerrainWait.Faults);
            Logger.LogInfo("Contacts buffered="+ContactBuffer.Hits+" checked="+ContactBuffer.Verified+
                " bypass="+ContactBuffer.Bypass+" failures="+ContactBuffer.Failed+
                " nested LOD reuse="+EquipmentLists.NestedReads+" online equipment="+EquipmentLists.ClientReads);
            Logger.LogInfo("Equipment lists="+EquipmentLists.Calls+" ends="+EquipmentLists.Finished+
                " reused="+EquipmentLists.Reused+" checks="+EquipmentLists.Verified+" same="+EquipmentLists.Same+
                " fresh="+EquipmentLists.Fresh+" other="+EquipmentLists.Bypass+" verified="+EquipmentLists.Checked+
                " renderers="+EquipmentLists.Seen+" failures="+EquipmentLists.Failures);
            Logger.LogInfo("Summon frames="+SummonInput.Calls+" skips="+SummonInput.Skipped+" checks="+SummonInput.Sampled+
                " keys="+SummonInput.Pressed+" bypass="+SummonInput.Bypass+" resumed="+SummonInput.Resumed+" conflicts="+SummonInput.Conflicts);
            Logger.LogInfo("Edge portions="+EdgeLinks.Groups+" requested="+EdgeLinks.Pending+" reused="+EdgeLinks.Saved+" verified="+EdgeLinks.Checked);
            Logger.LogInfo("Edge rebuilds="+EdgeLinks.Rebuilds+" tested="+EdgeLinks.Examined+" matching="+EdgeLinks.Matching+
                " complete="+EdgeLinks.Complete+" kept="+EdgeLinks.Kept+" reordered="+EdgeLinks.Reordered+
                " unrecognized="+EdgeLinks.Unknown+" rejected="+EdgeLinks.Rejected+" failures="+EdgeLinks.Failures);
            Logger.LogInfo("Object value methods="+ObjectReads.Installed+" active mask="+ObjectReads.Current.Active+
                " values="+ObjectReads.Values+" outputs="+ObjectReads.Outputs+" communityAtStart="+communityReads);
            Logger.LogInfo("Terrain readiness reads="+PendingTerrain.Checks+" empty="+PendingTerrain.Shortcuts+
                " busy="+PendingTerrain.Busy+" failures="+PendingTerrain.Faults);
            Logger.LogInfo("Scene totals near="+SceneWork.NearScans+" nearEntries="+SceneWork.NearRead+
                " distant="+SceneWork.DistantScans+" distantEntries="+SceneWork.DistantRead+
                " queries="+SceneWork.RoomScans+" kept="+SceneWork.RoomComponents);
            Logger.LogInfo("Far creations splits="+Wave.Splits+" rechecks="+Wave.Followups+" nearby="+Wave.Nearby+" busy="+Wave.Deferred+" errors="+Wave.Errors+" sorts="+Wave.Sorts);
            Logger.LogInfo("Surface basis hits="+SurfaceBasis.Hits+" learned="+SurfaceBasis.Learning+
                " skipped="+SurfaceBasis.Bypass+" errors="+SurfaceBasis.Faults);
            Logger.LogInfo("Collision unchanged="+CollisionUpload.Unchanged+" changed="+CollisionUpload.Changed+
                " errors="+CollisionUpload.Fallback+" seasonal="+ZonePaths.Seasonal);
            Logger.LogInfo("Zone counters axes="+ZonePaths.AxisHits+" colors="+ZonePaths.ColorHits+
                " referencePasses="+ZonePaths.Samples+" unsupported="+ZonePaths.Unsupported);
            Logger.LogInfo("Counters gridCalls="+Streaming.Grids+" reused="+Streaming.Reused+
                " indexBytesAvoided="+Streaming.AvoidedBytes+" heightCopies="+Streaming.Copies+
                " floats="+Streaming.Floats+" modifierChecks="+modifierCalls+
                " names="+InputNames.Calls+" nameHits="+InputNames.Reused+" unchangedBindings="+unchanged);
        }
        private void StopPatches()
        {
            FinishRecovery();
            try{UnityEngine.SceneManagement.SceneManager.sceneLoaded-=ReviewRoutes;}catch(Exception){}
            LegacyGuard.Stop();epic.Stop();slots.Stop();focus.Stop();horse.Stop();
            // Start can fail after either controller was armed. LateUpdate may
            // still run, including retries of a restore that has not completed.
            frames.Disarm();
            workers.Disarm();
            try{
                ViewScan.Release(); RailHashes.Clear(); ShipScratch.Clear(); TraderScan.Clear(); ContactBuffer.Clear(); EquipmentLists.Clear(); SummonInput.Clear();
                TerrainWait.Clear(); EdgeLinks.Clear(); ObjectReads.Stop(); SeasonalRoute.Stop(); ContactRoute40.Stop(); Wave.Clear();
                SurfaceBasis.Clear(); ZonePaths.Reset(); RoomReturn.Clear();
            }finally{
                if(patches!=null){patches.UnpatchSelf();patches=null;}
            }
        }
        private void OnDestroy(){ StopPatches(); }
    }
}
