using System;
using System.Threading;
using OathforgePerformance;
internal static class SceneryTests
{
    static int checks;
    static void Check(bool value) {if(!value)throw new Exception("Unexpected worker plan at "+checks); ++checks;}
    sealed class Local:SoloWorkers.ISettings
    {
        public int Count {get;set;}=7;
        public ThreadPriority Priority {get;set;}=ThreadPriority.Normal;
        public int NativePriority=>0;
        public int Resets;
        public void ResetCount(){Count=7;++Resets;}
    }
    static int Main()
    {
        foreach(string far in new[]{null,"","1.8.3","1.8.4","1.8.3.0"})
        foreach(string sky in new[]{null,"1.5.4","1.5.5","1.5.3"})
        for(int mask=0;mask<32;mask++){
            bool On(int n)=>(mask&(1<<n))!=0;
            Check(Scenery40.Eligible(On(0),On(1),On(2),far,sky,On(3),On(4))==
                (mask==29 && far=="1.8.3" && sky=="1.5.4"));
        }
        for(int cores=1;cores<=16;cores++)
        for(int now=0;now<=16;now++)
        for(int max=0;max<=16;max++)
        for(int i=0;i<8;i++){
            bool manual=(i&1)!=0, reserve=(i&2)!=0, active=(i&4)!=0;
            int expected=cores==8 && now==7 && max==7 && i==4 ? 6 : SoloWorkers.Plan(cores,now,max,manual,reserve);
            Check(Scenery40.Plan(cores,now,max,manual,reserve,active)==expected);
        }
        var f=new Local();
        var s=new SoloWorkers(f){Enabled=true,Scenery=true};
        s.Acquire(8,7,false);Check(f.Count==7 && !s.Owns);
        s.Acquire(8,7,true);Check(f.Count==6 && s.Owns && s.Applied==1);
        s.Release();Check(f.Count==7 && !s.Owns && s.Restored==1 && f.Resets==1);
        s.Reserve=true;s.Acquire(8,7,true);Check(f.Count==3);
        s.Release();Check(f.Count==7 && s.Restored==2 && f.Resets==2);
        s.Reserve=false;s.Acquire(8,7,true);f.Count=5;
        s.Release();Check(f.Count==5 && s.Conflicts==1 && !s.Owns && f.Resets==2 && !s.Enabled);
        System.Console.WriteLine("Scenery fallback, eligibility, ownership and restore checks "+checks);
        return 0;
    }
}
