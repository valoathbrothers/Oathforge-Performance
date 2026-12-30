using System;
using BepInEx.Bootstrap;
using UnityEngine;
using UnityEngine.Rendering;
namespace OathforgePerformance
{
    // The main-thread rules in SoloWorkers still own acquiring and restoring the pool.
    internal static class Scenery40
    {
        internal static bool Eligible(bool configured,bool reserve,bool direct3d,
            string farlands,string weather,bool farActive,bool weatherActive)
        {
            return configured && !reserve && direct3d && farActive && weatherActive &&
                   farlands=="1.8.3" && weather=="1.5.4";
        }

        internal static bool Present(bool configured,bool reserve)
        {
            if(!configured || reserve)return false;
            try{
                if(!Chainloader.PluginInfos.TryGetValue("ru.ivest.farlands",out var far) ||
                   !Chainloader.PluginInfos.TryGetValue("ru.ivest.weatheroverhaul",out var sky) ||
                   far?.Metadata==null || sky?.Metadata==null || !far.Instance || !sky.Instance)
                    return false;
                return Eligible(configured,reserve,SystemInfo.graphicsDeviceType==GraphicsDeviceType.Direct3D11,
                    far.Metadata.Version.ToString(),sky.Metadata.Version.ToString(),
                    far.Instance.isActiveAndEnabled,sky.Instance.isActiveAndEnabled);
            }catch(Exception){return false;}
        }

        internal static int Plan(int processors,int current,int maximum,bool overridden,bool reserve,bool active)
        {
            int fallback=SoloWorkers.Plan(processors,current,maximum,overridden,reserve);
            if(!active || reserve || fallback!=4 || maximum!=7)return fallback;
            return 6;
        }
    }
}
