using System;

namespace OathforgePerformance
{
    // Own exactly one transition (2 -> 3). Never overwrite a later choice.
    // A mismatch, even after a focus switch, retires the choice for this process.
    internal sealed class FrameLease
    {
        readonly Func<int> read;
        readonly Action<int> write;
        internal bool Owns { get; private set; }
        internal bool Retired { get; private set; }
        internal int Applied { get; private set; }
        internal int Restored { get; private set; }
        internal int Conflicts { get; private set; }
        internal int Failures { get; private set; }

        internal FrameLease(Func<int> get,Action<int> set)
        {
            read=get;
            write=set;
        }

        private void Relinquish()
        {
            Owns=false;
            Retired=true;
            ++Conflicts;
        }

        internal void Tick(bool ready)
        {
            if(!ready || Retired){Release();return;}
            try
            {
                if(read()!=(Owns ? 3 : 2)){Relinquish();return;}
                if(Owns)return;
                Owns=true;
                write(3);
                if(read()!=3){Relinquish();return;}
                ++Applied;
            }
            catch
            {
                ++Failures;
                Retired=true;
                Release();
            }
        }

        internal void Release()
        {
            if(!Owns)return;
            try
            {
                if(read()!=3){Relinquish();return;}
                write(2);
                int current=read();
                if(current==3)
                {
                    ++Failures;
                    Retired=true;
                    return;
                }
                if(current!=2){Relinquish();return;}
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
}
