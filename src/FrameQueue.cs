using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace OathforgePerformance
{
    // More pending work can delay control response. Never change VSync,
    // the frame cap, image quality or the queue set by another component.
    internal sealed class FrameQueue
    {
        static readonly Func<double> Refresh=()=>Screen.currentResolution.refreshRateRatio.value;
        readonly FrameLease lease;
        FrameEligibility eligibility;
        bool enabled;

        internal FrameQueue()
        {
            lease=new FrameLease(()=>QualitySettings.maxQueuedFrames,
                                 n=>QualitySettings.maxQueuedFrames=n);
        }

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
            if(lease.Retired){if(lease.Owns)lease.Tick(false);return;}
            if(!enabled)return;
            try
            {
                bool eligible=Player.m_localPlayer && ZNet.instance && Game.instance && Application.isFocused &&
                              ZNet.instance.IsServer() && !ZNet.IsOpenServer() && QualitySettings.vSyncCount==1 &&
                              Application.targetFrameRate==-1;
                lease.Tick(eligibility.Ready(eligible,Refresh));
            }
            catch
            {
                enabled=false;
                Release();
            }
        }
        internal void Release(){eligibility.Reset();lease.Release();}
        internal void Disarm(){enabled=false;eligibility.Reset();lease.Retire();}
        internal string State()=>"Frame queue applied="+lease.Applied+" restored="+lease.Restored+
                     " conflicts="+lease.Conflicts+" failures="+lease.Failures+" held="+lease.Owns+
                     " requestedDepth="+lease.Target;
    }
}
