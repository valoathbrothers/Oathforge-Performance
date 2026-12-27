using System;

namespace OathforgePerformance
{
    // Own one fixed transition from the game's two-frame default.
    // A mismatch, even after a focus switch, retires the choice for this process.
    internal sealed class FrameLease
    {
        const int Original=2;
        readonly Func<int> read;
        readonly Action<int> write;
        int retries=3;
        internal int Target { get; }
        internal bool Owns { get; private set; }
        internal bool Retired { get; private set; }
        internal int Applied { get; private set; }
        internal int Restored { get; private set; }
        internal int Conflicts { get; private set; }
        internal int Failures { get; private set; }

        internal FrameLease(Func<int> get,Action<int> set,int target=3)
        {
            if(target!=3)throw new ArgumentOutOfRangeException(nameof(target));
            Target=target;
            read=get ?? throw new ArgumentNullException(nameof(get));
            write=set ?? throw new ArgumentNullException(nameof(set));
        }

        private void Relinquish()
        {
            Owns=false;
            Retired=true;
            ++Conflicts;
        }

        internal void Tick(bool ready)
        {
            if(Retired)
            {
                // A temporary read/write failure can leave the queue held.
                // Limit automatic retries. Lifecycle events can still release it.
                if(Owns && retries>0){--retries;Release();}
                return;
            }
            if(!ready){Release();return;}
            try
            {
                if(read()!=(Owns ? Target : Original)){Relinquish();return;}
                if(Owns)return;
                Owns=true;
                write(Target);
                if(read()!=Target){Relinquish();return;}
                ++Applied;
            }
            catch
            {
                ++Failures;
                Retired=true;
                Release();
            }
        }

        internal void Retire()
        {
            Retired=true;
            Release();
        }

        internal void Release()
        {
            if(!Owns)return;
            try
            {
                if(read()!=Target){Relinquish();return;}
                write(Original);
                int current=read();
                if(current==Target)
                {
                    ++Failures;
                    Retired=true;
                    return;
                }
                if(current!=Original){Relinquish();return;}
                Owns=false;
                ++Restored;
            }
            catch
            {
                Retired=true;
                ++Failures;
            }
        }
    }

    // The same warm-up applies after focus loss, logout or an unsafe display.
    // Keep the native display query off the hot path between checks.
    internal struct FrameEligibility
    {
        int warm,screenCheck;
        internal void Reset(){warm=0;screenCheck=0;}

        internal bool Ready(bool eligible,Func<double> refresh)
        {
            if(!eligible){Reset();return false;}
            if(warm<90){++warm;return false;}
            if(screenCheck==0)
            {
                double hz=refresh();
                if(!(hz>=144d) || double.IsInfinity(hz)){Reset();return false;}
                screenCheck=120;
            }
            --screenCheck;
            return true;
        }
    }
}
