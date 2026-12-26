using System;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;
using Thread=System.Threading.Thread;
using ThreadPriority=System.Threading.ThreadPriority;
using System.Runtime.InteropServices;

namespace OathforgePerformance
{
    // Private experiment. Change the job pool only after a local player exists.
    // No process priority, render settings or persistent Unity options.
    internal sealed class SoloWorkers
    {
        internal bool Enabled;
        internal int Original,Chosen,Applied,Restored,Conflicts,Failures;
        private int owned,ready;
        private bool raised;
        internal bool Foreground,Reserve;
        internal int Raised,Returned,Declined;
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] private static extern int GetThreadPriority(IntPtr thread);

        internal static bool CanRaise(int native,ThreadPriority managed,bool focused) =>
            focused && native==0 && managed==ThreadPriority.Normal;

        // Main thread only, never touch another thread or a process-wide setting.
        // Respect pre-existing native overrides even if Mono reports Normal.
        private void EnterForeground()
        {
            if(!Foreground || raised)return;
            var thread=Thread.CurrentThread;
            if(!CanRaise(GetThreadPriority(GetCurrentThread()),thread.Priority,Application.isFocused)){
                ++Declined;Foreground=false;return;
            }
            thread.Priority=ThreadPriority.AboveNormal;
            raised=true;
            ++Raised;
        }
        private void LeaveForeground()
        {
            if(!raised)return;
            var thread=Thread.CurrentThread;
            if(thread.Priority==ThreadPriority.AboveNormal && GetThreadPriority(GetCurrentThread())==1){
                thread.Priority=ThreadPriority.Normal;
                ++Returned;
            }else{Foreground=false;++Conflicts;}
            raised=false;
        }

        internal static int Plan(int cores,int current,int maximum,bool overridden,bool reserve=false)
        {
            if(overridden || current!=maximum || cores!=8 || maximum<5 || maximum>8)return 0;
            return reserve && maximum==7 ? 3 : 4;
        }

        internal void Arm()
        {
            if(Application.platform!=RuntimePlatform.WindowsPlayer ||
                !Application.unityVersion.StartsWith("6000.0.",StringComparison.Ordinal) ||
                Environment.ProcessorCount!=8)return;
            foreach(string arg in Environment.GetCommandLineArgs())
                if(arg.StartsWith("-job-worker-count",StringComparison.OrdinalIgnoreCase))return;
            Enabled=true;
        }

        internal void Tick()
        {
            if(!Enabled)return;
            try{
                if(!Player.m_localPlayer || !ZNet.instance || !ZNet.instance.IsServer() || ZNet.IsOpenServer() ||
                   !Application.isFocused){
                    Release();
                    return;
                }
                if(owned!=0){
                    if(JobsUtility.JobWorkerCount!=owned){owned=0;Enabled=false;++Conflicts;LeaveForeground();}
                    return;
                }
                if(++ready<120)return;
                Original=JobsUtility.JobWorkerCount;
                Chosen=Plan(Environment.ProcessorCount,Original,JobsUtility.JobWorkerMaximumCount,false,Reserve);
                if(Chosen==0){Enabled=false;return;}
                JobsUtility.JobWorkerCount=Chosen;
                owned=Chosen;
                ++Applied;
                EnterForeground();
            }
            catch(Exception){Enabled=false;++Failures;Release();}
        }

        internal void Release()
        {
            ready=0;
            try{LeaveForeground();}
            catch(Exception){Enabled=false;++Failures;}
            if(owned==0)return;
            try{
                if(JobsUtility.JobWorkerCount!=owned){Enabled=false;++Conflicts;}
                else{JobsUtility.ResetJobWorkerCount();++Restored;}
                owned=0;
            }
            catch(Exception){Enabled=false;++Failures;}
        }
    }
}
