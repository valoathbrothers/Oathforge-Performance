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
        int v=2,writes=0;
        Func<int> read=()=>v;
        Action<int> write=x=>{++writes;v=x;};
        var a=new FrameLease(read,write);
        for(int i=0;i<100;i++)
        {
            a.Tick(true);
            a.Tick(true);
            Check(v==3 && a.Owns && a.Applied==i+1);
            a.Tick(false);
            a.Release();
            Check(v==2 && !a.Owns && a.Restored==i+1 && writes==(i+1)*2);
        }
        foreach(int other in new[]{0,1,3,4,8,-1})
        {
            v=other;writes=0;
            a=new FrameLease(read,write);
            a.Tick(true);
            Check(a.Retired && !a.Owns && a.Conflicts==1 && writes==0 && v==other);
            v=2;a.Tick(true);
            Check(v==2 && writes==0);
        }
        foreach(int other in new[]{0,1,2,4,8,-1})
        {
            v=2;writes=0;
            a=new FrameLease(read,write);
            a.Tick(true);
            v=other;a.Release();a.Tick(true);
            Check(v==other && a.Retired && !a.Owns && writes==1 && a.Conflicts==1);
        }
        v=2;
        a=new FrameLease(read,x=>{v=x;if(x==3)throw new Exception();});
        a.Tick(true);
        Check(a.Retired && !a.Owns && v==2 && a.Failures==1);
        a=new FrameLease(read,x=>{if(x==2 && v==3)return;v=x;});
        a.Tick(true);a.Release();
        Check(a.Owns && a.Retired && a.Failures==1);
        v=4;a.Release();Check(!a.Owns && v==4);
        bool fail=false;
        a=new FrameLease(()=>fail?throw new Exception():v,write);
        v=2;a.Tick(true);fail=true;a.Release();
        Check(a.Retired && a.Owns && v==3);
        fail=false;a.Release();Check(!a.Owns && v==2);

        var rng=new Random(45215);
        for(int test=0;test<10000;test++)
        {
            int actual=2,model=2;bool active=false,blocked=false;
            a=new FrameLease(()=>actual,x=>actual=x);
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
                    if(active && model!=3 || (!active && permitted && model!=2))
                    {
                        active=false;
                        blocked=true;
                    }
                    else if(active && !permitted){active=false;model=2;}
                    else if(permitted){active=true;model=3;}
                }
                a.Tick(permitted);
                Check(actual==model && active==a.Owns && blocked==a.Retired && a.Failures==0);
            }
        }
        System.Console.WriteLine("Frame lease state checks passed: "+checks);
    }
}
