// Compiled exclusively by the offline test runner. Minimal contract probes
// with no game callbacks, initialization logic, assets or references to RAFT.
using System.Reflection;
#if WRONG_VERSION
[assembly:AssemblyVersion("6.0.6.0")]
#else
[assembly:AssemblyVersion("6.0.5.0")]
#endif

#if HOST
namespace ValheimRAFT
{
    [BepInEx.BepInPlugin("zolantris.ValheimRAFT","ValheimRAFT","6.0.5")]
    public class ValheimRaftPlugin : BepInEx.BaseUnityPlugin
    {
        public static System.Type Companion()=>typeof(ValheimVehicles.Helpers.WaterZoneUtils);
    }
}
#else
namespace ValheimVehicles.Controllers
{
    public class VehiclePiecesController : UnityEngine.MonoBehaviour {}
}
namespace ValheimVehicles.Helpers
{
    using UnityEngine;
    using Controllers;
    public static class WaterZoneUtils
    {
        public static bool HasShipInDirection(Vector3 start,Vector3 direction,out VehiclePiecesController ship)
        {
            ship=null;
            var buffer=new RaycastHit[5];
            int count=Physics.RaycastNonAlloc(start,direction,buffer,5f,LayerMask.GetMask("piece"));
            bool found=false;
            if(count>0){
                for(int n=0;n<count;n++){
                    var hit=buffer[n];
                    ship=hit.transform.root.GetComponent<VehiclePiecesController>();
                    if(ship){found=true;break;}
                }
            }
            return found;
        }
    }
}
namespace ValheimVehicles.Prefabs
{
    using System.Collections.Concurrent;
    public static class PrefabRegistryController
    {
        static readonly ConcurrentDictionary<int,int> _prefabAliasMap=new ConcurrentDictionary<int,int>();
        public static int ResolveAliasedHash(int id)
        {
            int value;
            if(!_prefabAliasMap.TryGetValue(id,out value))return id;
            return value;
        }
    }
}
namespace ValheimVehicles.ValheimVehicles.Patches
{
    public static class ZDO_Patch
    {
        // The probe emitter resolves this to a nonpublic field reference in
        // the synthetic method only. No fixture method is ever invoked.
        static int ReadPrefab(ZDO unused)=>throw new System.NotSupportedException();
        private static void ZDO_GetPrefab_AliasMigrationPatch(ZDO __instance,ref int __result)
        {
            int value=global::ValheimVehicles.Prefabs.PrefabRegistryController.ResolveAliasedHash(ReadPrefab(__instance));
#if ALIAS_CHANGED
            if(value==ReadPrefab(__instance)){
#else
            if(value!=ReadPrefab(__instance)){
#endif
                __instance.SetPrefab(value);
                __result=value;
            }
        }
    }
}
#endif
