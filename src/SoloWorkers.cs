using System;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;
using Thread=System.Threading.Thread;
using ThreadPriority=System.Threading.ThreadPriority;
using System.Runtime.InteropServices;

namespace OathforgePerformance
{
    // Only adjust the worker pool after the reviewed closed session begins.
    // No process priority, render settings or persistent Unity options.
    internal sealed class SoloWorkers
    {
        internal bool Enabled;
        internal int Original,Chosen,Applied,Restored,Conflicts,Failures;
        private int owned,ready;
        private bool raised,resetPending,priorityPending,stopped;
        private int retries=3;
        internal bool Foreground,Reserve,Scenery;
        internal int Raised,Returned,Declined;
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] private static extern int GetThreadPriority(IntPtr thread);

        internal interface ISettings
        {
            int Count {get;set;}
            void ResetCount();
            int NativePriority {get;}
            ThreadPriority Priority {get;set;}
        }
        sealed class Settings:ISettings
        {
            public int Count {get=>JobsUtility.JobWorkerCount;set=>JobsUtility.JobWorkerCount=value;}
            public void ResetCount()=>JobsUtility.ResetJobWorkerCount();
            public int NativePriority=>GetThreadPriority(GetCurrentThread());
            public ThreadPriority Priority {get=>Thread.CurrentThread.Priority;set=>Thread.CurrentThread.Priority=value;}
        }
        readonly ISettings settings;
        internal SoloWorkers():this(new Settings()){}
        internal SoloWorkers(ISettings settings){this.settings=settings??throw new ArgumentNullException(nameof(settings));}
        internal bool Owns=>raised || owned!=0;
        internal static bool Supported(Guid game,Guid jobs) =>
            game==new Guid("b3cf4adf-0876-4019-8324-77f50fd4f5af") &&
            jobs==new Guid("f3cbccc0-a7a6-4989-ab38-1135c726b330");

        internal static bool CanRaise(int native,ThreadPriority managed,bool focused) =>
            focused && native==0 && managed==ThreadPriority.Normal;

        // Main thread only, never touch another thread or a process-wide setting.
        // Respect pre-existing native overrides even if Mono reports Normal.
        private void EnterForeground(bool focused)
        {
            if(!Foreground || raised)return;
            if(!CanRaise(settings.NativePriority,settings.Priority,focused)){
                ++Declined;Foreground=false;return;
            }
            // A setter can fail after changing the underlying value.
            raised=true;
            settings.Priority=ThreadPriority.AboveNormal;
            ++Raised;
        }
        private void LeaveForeground()
        {
            if(!raised)return;
            var p=settings.Priority;
            int native=settings.NativePriority;
            if(native==int.MaxValue)throw new InvalidOperationException("Unavailable thread priority");
            if(p==ThreadPriority.AboveNormal && native==1){
                priorityPending=true;
                settings.Priority=ThreadPriority.Normal;
                p=settings.Priority;
                native=settings.NativePriority;
                if(native==int.MaxValue || (p==ThreadPriority.AboveNormal && native==1))
                    throw new InvalidOperationException("Priority restore pending");
            }
            if(priorityPending && p==ThreadPriority.Normal && native==0)++Returned;
            else{Foreground=false;++Conflicts;}
            priorityPending=false;
            raised=false;
        }

        internal static int Plan(int cores,int current,int maximum,bool overridden,bool reserve=false)
        {
            if(overridden || current!=maximum || cores!=8 || maximum<5 || maximum>8)return 0;
            return reserve && maximum==7 ? 3 : 4;
        }

        internal void Arm()
        {
            if(stopped || !Supported(typeof(ZNet).Module.ModuleVersionId,typeof(JobsUtility).Module.ModuleVersionId) ||
                Application.platform!=RuntimePlatform.WindowsPlayer || Application.isBatchMode ||
                !Application.unityVersion.StartsWith("6000.0.",StringComparison.Ordinal) ||
                Environment.ProcessorCount!=8)throw new NotSupportedException("unsupported worker runtime");
            foreach(string arg in Environment.GetCommandLineArgs())
                if(arg.StartsWith("-job-worker-count",StringComparison.OrdinalIgnoreCase))
                    throw new NotSupportedException("explicit worker count");
            Enabled=true;
        }

        internal void Acquire(int processors,int maximum,bool focused)
        {
            if(!Enabled || stopped || Owns || !focused)return;
            try{
                Original=settings.Count;
                Chosen=Scenery40.Plan(processors,Original,maximum,false,Reserve,Scenery);
                if(Chosen==0){Enabled=false;return;}
                owned=Chosen;
                settings.Count=Chosen;
                if(settings.Count!=owned){owned=0;Enabled=false;++Conflicts;return;}
                ++Applied;
                EnterForeground(focused);
            }
            catch(Exception){Enabled=false;++Failures;Release();}
        }
        internal void Retry()
        {
            if(!Enabled && Owns && retries>0){--retries;Release();}
        }
        internal void Tick()
        {
            if(!Enabled){Retry();return;}
            try{
                if(!Game.instance || !Player.m_localPlayer || !ZNet.instance || !ZNet.instance.IsServer() || ZNet.IsOpenServer() ||
                   !Application.isFocused){
                    Release();
                    return;
                }
                if(owned!=0){
                    if(settings.Count!=owned){owned=0;Enabled=false;++Conflicts;Release();}
                    return;
                }
                if(++ready<120)return;
                Acquire(Environment.ProcessorCount,JobsUtility.JobWorkerMaximumCount,Application.isFocused);
            }
            catch(Exception){Enabled=false;++Failures;Release();}
        }

        internal void Disarm(){stopped=true;Enabled=false;Release();}
        internal void Release()
        {
            ready=0;
            try{LeaveForeground();}
            catch(Exception){Enabled=false;++Failures;}
            if(owned==0)return;
            try{
                int current=settings.Count;
                if(current==owned){
                    resetPending=true;
                    settings.ResetCount();
                    current=settings.Count;
                    if(current==owned)throw new InvalidOperationException("Worker restore pending");
                }
                if(resetPending && current==Original)++Restored;
                else{Enabled=false;++Conflicts;}
                resetPending=false;
                owned=0;
            }
            catch(Exception){Enabled=false;++Failures;}
        }
    }
}
