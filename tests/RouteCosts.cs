using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Diagnostics;
using HarmonyLib;
using OathforgePerformance;
using UnityEngine;

// Pure buffer costs only. Do not call any game code, Raycast or mod entry point.
static class RouteCosts
{
    const int Rounds=9,Count=32768;
    static MethodInfo mask,cast;
    static Func<long> allocated;
    static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
            foreach(string d in args.Take(2)){
                var file=Path.Combine(d,new AssemblyName(e.Name).Name+".dll");
                if(File.Exists(file))return Assembly.LoadFrom(file);
            }
            return null;
        };
        Measure();
        return 0;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Use(RaycastHit[] hits,string[] label,int n)
    {
        if(hits.Length!=5 || hits[0].distance!=0 || hits[4].distance!=0 || label.Length!=1 || label[0]!="piece")
            throw new InvalidOperationException("dirty storage");
        hits[0].distance=n;
        hits[4].distance=3;
        return (int)hits[0].distance+label[0].Length;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Fresh(int n)=>Use(new RaycastHit[5],new[]{"piece"},n);
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Current(int n)
    {
        var hits=ShipScratch.Borrow(5);
        var labels=ShipScratch.Labels(1);
        labels[0]="piece";
        int answer=Use(hits,labels,n);
        ShipScratch.Return(hits);
        return answer;
    }
    static bool Clean()=>!(Harmony.GetPatchInfo(mask)?.Owners.Count>0) && !(Harmony.GetPatchInfo(cast)?.Owners.Count>0);
    // Model the prior steady state only, including its sparse owner polling.
    [ThreadStatic] static RaycastHit[] available;
    [ThreadStatic] static string[] label;
    [ThreadStatic] static long reused,returned,eligible,labelHits;
    [ThreadStatic] static int reviews;
    static int Prior(int n)
    {
        if((reviews++&4095)==0 && !Clean())throw new InvalidOperationException();
        if(returned>0)eligible++;
        var hits=available;
        if(hits==null)hits=new RaycastHit[5];
        else{available=null;reused++;}
        if(label==null)label=new string[1];else labelHits++;
        label[0]="piece";
        int answer=Use(hits,label,n);
        returned++;
        if(available==null){Array.Clear(hits,0,5);available=hits;}
        return answer;
    }
    static RaycastHit[] temp=new RaycastHit[5];
    static int ManualClear(int n)
    {
        temp[0]=default;
        temp[1]=default;
        temp[2]=default;
        temp[3]=default;
        temp[4]=default;
        temp[4].distance=n;
        return (int)temp[4].distance+5;
    }
    static int ArrayClear(int n)
    {
        Array.Clear(temp,0,5);
        temp[4].distance=n;
        return (int)temp[4].distance+5;
    }
    static void Measure()
    {
        mask=typeof(LayerMask).GetMethod("GetMask",new[]{typeof(string[])});
        cast=typeof(Physics).GetMethod("RaycastNonAlloc",new[]{typeof(Vector3),typeof(Vector3),typeof(RaycastHit[]),typeof(float),typeof(int)});
        if(mask==null || cast==null || !Clean())throw new InvalidOperationException("unexpected owner");
        var read=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
        if(read!=null)allocated=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),read);
        const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
        typeof(ShipScratch).GetField("getMask",flags).SetValue(null,mask);
        typeof(ShipScratch).GetField("raycast",flags).SetValue(null,cast);
        typeof(ShipScratch).GetField("enabled",flags).SetValue(null,true);
        var cases=new Func<int,int>[] {Fresh,Prior,Current,ManualClear,ArrayClear};
        var time=cases.Select(x=>new double[Rounds]).ToArray();
        var bytes=cases.Select(x=>new double[Rounds]).ToArray();
        for(int trial=-2;trial<Rounds;trial++)for(int step=0;step<cases.Length;step++){
            int k=(step+trial+cases.Length)%cases.Length;
            var item=cases[k];
            long sum=0;
            long startBytes=allocated?.Invoke()??0;
            long t=Stopwatch.GetTimestamp();
            for(int n=0;n<Count;n++)sum+=item(n);
            long elapsed=Stopwatch.GetTimestamp()-t;
            long memory=(allocated?.Invoke()??0)-startBytes;
            if(sum!=(long)Count*(Count-1)/2+5*Count)throw new Exception("incorrect output");
            if(trial<0)continue;
            time[k][trial]=(double)elapsed*1e9/Stopwatch.Frequency/Count;
            bytes[k][trial]=(double)memory/Count;
        }
        if(!ShipScratch.Active || ShipScratch.Hits!=(Rounds+2)*Count-1 || reused!=ShipScratch.Hits ||
            eligible!=reused || labelHits!=reused)throw new Exception("incomplete benchmark");
        ShipScratch.Clear();
        System.Console.WriteLine("Storage only, {0}, {1} rotated samples x {2} operations",
            Type.GetType("Mono.Runtime")!=null?"Mono":".NET",Rounds,Count);
        for(int i=0;i<cases.Length;i++){
            Array.Sort(time[i]);
            Array.Sort(bytes[i]);
            System.Console.WriteLine("{0} median {1:F1} ns/call {2} bytes/call",cases[i].Method.Name,
                time[i][Rounds/2],allocated!=null && bytes[0][Rounds/2]>0?bytes[i][Rounds/2].ToString("F1"):"n/a");
        }
    }
}
