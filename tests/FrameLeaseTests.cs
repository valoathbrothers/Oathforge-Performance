using System;
using OathforgePerformance;

class FrameLeaseTests
{
    static int checks;
    static void Check(bool cond)
    {
        if(!cond)throw new Exception("Frame lease check "+checks);
        ++checks;
    }

    static void Main()
    {
        var standard=new FrameLease(()=>2,_=>{});
        Check(standard.Target==3);
        foreach(int invalid in new[]{int.MinValue,-1,0,1,2,4,5,8,int.MaxValue})
        {
            bool rejected=false;
            try{new FrameLease(()=>2,_=>{},invalid);}
            catch(ArgumentOutOfRangeException){rejected=true;}
            Check(rejected);
        }
        const int target=3;
        {
            Lifecycle(target);
            Stop(target);
            Faults(target);
            Eligibility(target);
            RandomTransitions(target);
        }
        System.Console.WriteLine("Frame lease state checks passed: "+checks);
    }

    static void Stop(int target)
    {
        int v=2,writes=0;
        var a=new FrameLease(()=>v,x=>{++writes;v=x;},target);
        a.Retire(); // Initialization failed after arming and before the first eligible tick.
        for(int i=0;i<240;i++)a.Tick(true);
        Check(a.Retired && !a.Owns && writes==0 && v==2);
        a=new FrameLease(()=>v,x=>{++writes;v=x;},target);
        a.Tick(true);a.Retire();a.Retire();
        for(int i=0;i<240;i++)a.Tick(true);
        Check(a.Retired && !a.Owns && writes==2 && v==2 && a.Restored==1);

        foreach(bool takeover in new[]{false,true}){
            v=2;writes=0;bool stuck=true;
            a=new FrameLease(()=>v,x=>{++writes;if(x!=2 || !stuck)v=x;},target);
            a.Tick(true);a.Retire();
            Check(a.Retired && a.Owns && v==target && a.Failures==1);
            if(takeover)v=4;
            stuck=false;
            for(int i=0;i<240;i++)a.Tick(true);
            Check(!a.Owns && a.Retired && v==(takeover?4:2) && writes==(takeover?2:3));
            Check(a.Conflicts==(takeover?1:0) && a.Restored==(takeover?0:1));
        }
    }

    static void Lifecycle(int target)
    {
        int v=2,writes=0;
        Func<int> read=()=>v;
        Action<int> write=x=>{++writes;v=x;};
        var a=new FrameLease(read,write,target);
        Check(a.Target==target);
        for(int i=0;i<100;i++)
        {
            a.Tick(true);
            a.Tick(true);
            Check(v==target && a.Owns && a.Applied==i+1);
            a.Tick(false);
            a.Release();
            Check(v==2 && !a.Owns && a.Restored==i+1 && writes==(i+1)*2 && !a.Retired);
        }
        foreach(int other in new[]{0,1,3,4,8,-1})
        {
            v=other;writes=0;
            a=new FrameLease(read,write,target);
            a.Tick(true);
            Check(a.Retired && !a.Owns && a.Conflicts==1 && writes==0 && v==other);
            v=2;a.Tick(true);
            Check(v==2 && writes==0);
        }
        foreach(int other in new[]{0,1,2,3,4,8,-1})
        {
            if(other==target)continue;
            foreach(bool ready in new[]{false,true})
            {
                v=2;writes=0;
                a=new FrameLease(read,write,target);
                a.Tick(true);
                v=other;a.Tick(ready);a.Release();a.Tick(true);
                Check(v==other && a.Retired && !a.Owns && writes==1 && a.Conflicts==1);
            }
        }
    }

    static void Faults(int target)
    {
        int v=2,writes=0;
        int other=4;
        Func<int> read=()=>v;
        Action<int> write=x=>{++writes;v=x;};
        var a=new FrameLease(read,x=>{v=x;if(x==target)throw new Exception();},target);
        a.Tick(true);
        Check(a.Retired && !a.Owns && v==2 && a.Failures==1);
        a=new FrameLease(read,x=>{if(x==2 && v==target)return;v=x;},target);
        a.Tick(true);a.Release();
        Check(a.Owns && a.Retired && a.Failures==1);
        v=other;a.Tick(true);Check(!a.Owns && v==other && a.Conflicts==1);
        bool fail=false;
        a=new FrameLease(()=>fail?throw new Exception():v,write,target);
        v=2;a.Tick(true);fail=true;a.Release();
        Check(a.Retired && a.Owns && v==target);
        fail=false;a.Tick(false);a.Tick(true);
        Check(!a.Owns && v==2 && a.Restored==1 && a.Applied==1);

        // No retry may overwrite a foreign choice, including another supported depth.
        foreach(int observed in new[]{2,other})
        {
            v=2;writes=0;
            a=new FrameLease(read,x=>{++writes;v=observed;},target);
            a.Tick(true);a.Tick(true);a.Release();
            Check(a.Retired && !a.Owns && writes==1 && v==observed && a.Applied==0);
        }
        v=2;writes=0;
        a=new FrameLease(read,x=>{++writes;v=x==2?other:x;},target);
        a.Tick(true);a.Release();a.Tick(true);
        Check(!a.Owns && a.Retired && writes==2 && v==other && a.Conflicts==1);

        // A rejected write before mutation must leave the default alone.
        v=2;writes=0;
        a=new FrameLease(read,x=>{++writes;throw new Exception();},target);
        a.Tick(true);a.Tick(true);
        Check(!a.Owns && a.Retired && writes==1 && v==2 && a.Failures==1);

        // Disallow any write after a failed initial read.
        writes=0;
        a=new FrameLease(()=>throw new Exception(),write,target);
        a.Tick(true);a.Tick(true);
        Check(!a.Owns && a.Retired && writes==0 && a.Failures==1);

        // Losing the read after a write still permits a checked rollback.
        int reads=0;
        a=new FrameLease(()=>++reads==2?throw new Exception():v,write,target);
        a.Tick(true);a.Tick(true);
        Check(!a.Owns && a.Retired && writes==2 && v==2 && a.Failures==1);

        // Stop polling a broken device. A later shutdown can still safely restore.
        fail=true;writes=0;
        a=new FrameLease(read,x=>{++writes;if(x==2 && fail)throw new Exception();v=x;},target);
        a.Tick(true);a.Release();
        for(int i=0;i<100;i++)a.Tick(i%2==0);
        Check(a.Retired && a.Owns && v==target && writes==5 && a.Failures==4);
        fail=false;a.Release();a.Tick(true);
        Check(!a.Owns && v==2 && a.Restored==1 && writes==6);
    }

    static void Eligibility(int target)
    {
        foreach(double bad in new[]{0d,60d,143.99d,double.NaN,double.NegativeInfinity,double.PositiveInfinity})
        {
            int v=2,queries=0;
            double hz=bad;
            Func<double> refresh=()=>{++queries;return hz;};
            var window=new FrameEligibility();
            var a=new FrameLease(()=>v,x=>v=x,target);
            for(int i=0;i<91;i++)a.Tick(window.Ready(true,refresh));
            Check(v==2 && queries==1 && a.Applied==0);
            hz=144;
            for(int i=0;i<90;i++)a.Tick(window.Ready(true,refresh));
            Check(v==2 && queries==1);
            a.Tick(window.Ready(true,refresh));
            Check(v==target && queries==2 && a.Applied==1);
            hz=bad;
            for(int i=0;i<119;i++)a.Tick(window.Ready(true,refresh));
            Check(v==target && queries==2);
            a.Tick(window.Ready(true,refresh));
            Check(v==2 && queries==3 && a.Restored==1);
            hz=240;
            for(int i=0;i<91;i++)a.Tick(window.Ready(true,refresh));
            Check(v==target && queries==4);
            a.Tick(window.Ready(false,refresh));
            Check(v==2 && !a.Owns && a.Restored==2);
            for(int i=0;i<90;i++)a.Tick(window.Ready(true,refresh));
            window.Reset();a.Release();
            for(int i=0;i<90;i++)a.Tick(window.Ready(true,refresh));
            Check(v==2 && queries==4);
            a.Tick(window.Ready(true,refresh));
            Check(v==target && queries==5 && a.Applied==3);
        }
    }

    static void RandomTransitions(int target)
    {
        var rng=new Random(45215);
        for(int test=0;test<10000;test++)
        {
            int actual=2,model=2;bool active=false,blocked=false;
            var a=new FrameLease(()=>actual,x=>actual=x,target);
            for(int i=0;i<60;i++)
            {
                int action=rng.Next(20);
                if(action==0)
                {
                    actual=model=rng.Next(1,5);
                    continue;
                }
                bool permitted=action>4;
                if(!blocked)
                {
                    if(active && model!=target || (!active && permitted && model!=2))
                    {
                        active=false;
                        blocked=true;
                    }
                    else if(active && !permitted){active=false;model=2;}
                    else if(permitted){active=true;model=target;}
                }
                a.Tick(permitted);
                Check(actual==model && active==a.Owns && blocked==a.Retired && a.Failures==0);
            }
        }
    }
}
