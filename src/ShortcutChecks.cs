using System;
using UnityEngine;

namespace OathforgePerformance
{
    // Same sequence of live reads as this loader's modifier test. No key state survives a call.
    internal static class ShortcutChecks
    {
        internal static bool Match(KeyCode[] chord,KeyCode[] blocked,Func<KeyCode,bool> pressed)
        {
            var main=chord[0];
            for(int i=1;i<chord.Length;i++)
                if(chord[i]!=main && !pressed(chord[i]))return false;
            for(int i=0;i<blocked.Length;i++)
            {
                var key=blocked[i];
                if(!pressed(key))continue;
                int k=0;
                while(k<chord.Length && chord[k]!=key)k++;
                if(k==chord.Length)return false;
            }
            return true;
        }
    }
}
