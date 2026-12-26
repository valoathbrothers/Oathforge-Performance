using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    // Only replace the temporary array read inside the verified grounding loop.
    // Never retain Collision or expose a pooled array to another callback.
    internal static class ContactBuffer
    {
        internal static bool Installed,Enabled;
        internal static int Main,Hits,Verified,Failed,Bypass;
        [ThreadStatic] static ContactPoint[][] pool;
        [ThreadStatic] static int depth;
        internal static bool Eligible(int count,int nesting,bool main) =>
            main && nesting==1 && count>0 && count<=16;

        static ContactPoint[] Read(Collision hit)
        {
            ++depth;
            if(Enabled && Installed && System.Threading.Thread.CurrentThread.ManagedThreadId==Main){
                try{
                    int n=hit.contactCount;
                    if(Eligible(n,depth,true)){
                        if(pool==null)pool=new ContactPoint[17][];
                        bool first=pool[n]==null;
                        var copy=pool[n] ?? (pool[n]=new ContactPoint[n]);
                        if(hit.GetContacts(copy)!=n)throw new InvalidOperationException("Incomplete contacts");
                        if(first || Verified<16 || (Hits&2047)==0){
                            var direct=hit.contacts;
                            if(direct.Length!=n)throw new InvalidOperationException("Contact count");
                            for(int i=0;i<n;i++)
                                if(!direct[i].Equals(copy[i]))throw new InvalidOperationException("Contact order");
                            ++Verified;
                        }
                        ++Hits;
                        return copy;
                    }
                }catch(Exception){Enabled=false;++Failed;}
            }
            ++Bypass;
            return hit.contacts;
        }
        static void End(){--depth;}
        internal static void Clear(){Enabled=Installed=false;pool=null;depth=0;}
        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> code)
        {
            Installed=false;
            var b=new List<CodeInstruction>(code);
            bool vehicles=b.Count==126;
            int read=vehicles?18:30, finish=vehicles?124:149;
            if((!vehicles && b.Count!=150) || b[read-1].opcode!=OpCodes.Ldarg_1 ||
               !b[read].Calls(typeof(Collision).GetProperty("contacts").GetGetMethod()) ||
               b[read+1].opcode!=OpCodes.Stloc_0 || b[read+5].opcode!=OpCodes.Ldloc_0 ||
               b[read+7].opcode!=OpCodes.Ldelem || !Equals(b[read+7].operand,typeof(ContactPoint)) ||
               b[finish-4].opcode!=OpCodes.Ldloc_0 || b[finish-3].opcode!=OpCodes.Ldlen ||
               b[b.Count-1].opcode!=OpCodes.Ret || b[finish].labels.Count!=0 ||
               (vehicles && (b[124].opcode!=OpCodes.Ldc_I4_0 || b[16].opcode!=OpCodes.Ret ||
                 !(b[2].operand is MethodInfo ignore) || ignore.Name!="IgnoreColliderIfAttachedAndOnVehicle")))return b;
            for(int i=read;i<finish;i++)
                if(b[i].blocks.Count!=0 || b[i].opcode==OpCodes.Ret ||
                   (i!=read+5 && i!=finish-4 && b[i].opcode==OpCodes.Ldloc_0))return b;
            b[read].opcode=OpCodes.Call;
            b[read].operand=typeof(ContactBuffer).GetMethod(nameof(Read),BindingFlags.Static|BindingFlags.NonPublic);
            b.Insert(finish,new CodeInstruction(OpCodes.Call,typeof(ContactBuffer).GetMethod(nameof(End),BindingFlags.Static|BindingFlags.NonPublic)));
            Installed=true;
            return b;
        }
    }
}
