using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace OathforgePerformance
{
    // The longer queue is independent of graphics quality. It can nevertheless
    // delay control response. It must be a deliberate, reversible client choice.
    internal sealed class FrameQueue
    {
        readonly FrameLease lease=new FrameLease(()=>QualitySettings.maxQueuedFrames,
                                                  n=>QualitySettings.maxQueuedFrames=n);
        bool enabled;
        int warm,screenCheck;
        internal void Arm()
        {
            if(Application.platform!=RuntimePlatform.WindowsPlayer ||
               SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11 || Application.isBatchMode ||
               typeof(QualitySettings).Module.ModuleVersionId!=new Guid("f3cbccc0-a7a6-4989-ab38-1135c726b330") ||
               typeof(ZNet).Module.ModuleVersionId!=new Guid("b3cf4adf-0876-4019-8324-77f50fd4f5af"))
                throw new NotSupportedException("unverified display or game");
            enabled=true;
        }

        internal void Tick()
        {
            if(!enabled || lease.Retired)return;
            try
            {
                if(!Player.m_localPlayer || !ZNet.instance || !Game.instance || !Application.isFocused ||
                   !ZNet.instance.IsServer() || ZNet.IsOpenServer() || QualitySettings.vSyncCount!=1 ||
                   Application.targetFrameRate!=-1)
                {
                    Release();
                    return;
                }
                if(warm<90){++warm;return;}
                if(screenCheck==0)
                {
                    if(Screen.currentResolution.refreshRateRatio.value<144d)
                    {
                        Release();
                        return;
                    }
                    screenCheck=120;
                }
                --screenCheck;
                lease.Tick(true);
            }
            catch
            {
                enabled=false;
                Release();
            }
        }
        internal void Release(){warm=0;screenCheck=0;lease.Release();}
        internal string State()=>"Frame queue applied="+lease.Applied+" restored="+lease.Restored+
                     " conflicts="+lease.Conflicts+" failures="+lease.Failures+" held="+lease.Owns;
    }
}
