using System;
using System.Collections.Generic;
using System.Threading;

namespace OathforgePerformance
{
    // Only the exact single-use names read in RandomColors.Awake. The value
    // getter, name normalization, Contains and every visual operation still run.
    // Never retain or hand out a mod's list. The private array holds strings only.
    internal static class SeasonalNames
    {
        const int MaxText=4096, MaxParts=128;
        static volatile int owner;
        static string key;
        static string[] parts;
        internal static long Hits,Reads,Learned,Faults;

        internal static void Enable()
        {
            Clear();
            owner=Thread.CurrentThread.ManagedThreadId;
        }
        internal static void Clear()
        {
            owner=0;
            key=null;
            parts=null;
        }
        internal static List<string> Reuse(string text)
        {
            if(owner==0 || owner!=Thread.CurrentThread.ManagedThreadId)return null;
            ++Reads;
            if(ReferenceEquals(text,null) || !ReferenceEquals(text,key))return null;
            var snapshot=parts;
            if(snapshot==null)return null;
            try{
                var fresh=new List<string>(snapshot);
                ++Hits;
                return fresh;
            }catch(Exception){++Faults;Clear();return null;}
        }
        internal static void Learn(string text,List<string> original)
        {
            if(owner==0 || owner!=Thread.CurrentThread.ManagedThreadId)return;
            key=null;
            parts=null;
            if(text==null || text.Length>MaxText || original==null || original.Count<1 || original.Count>MaxParts)return;
            try{
                // Check the actual results of the original call, including
                // leading, trailing and repeated separators and all whitespace.
                int offset=0;
                var copy=new string[original.Count];
                for(int i=0;i<copy.Length;i++){
                    if(i!=0 && (offset>=text.Length || text[offset++]!=','))return;
                    var word=original[i];
                    if(word==null || word.Length>text.Length-offset)return;
                    for(int j=0;j<word.Length;j++)
                        if(word[j]==',' || word[j]!=text[offset++])return;
                    copy[i]=word;
                }
                if(offset!=text.Length || owner==0)return;
                parts=copy;
                key=text;
                ++Learned;
            }catch(Exception){++Faults;Clear();}
        }
    }
}
