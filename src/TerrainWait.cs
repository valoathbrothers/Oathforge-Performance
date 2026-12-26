using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Threading;
using HarmonyLib;
using UnityEngine;
using Tile=HeightmapBuilder.HMBuildData;

namespace OathforgePerformance
{
    // Trigger only after the game's first unsuccessful synchronous request. The
    // caller will otherwise repeatedly poll for this exact result while the
    // sole builder drains unrelated jobs. Do not change build or ready lists
    // outside the game's lock. Never touch the first, possibly in-flight job.
    internal static class TerrainWait
    {
        internal static int MainThread;
        internal static bool Enabled,Installed;
        internal static int Waits,Behind,Moved,Ahead,Rejected,Faults;
        internal static void Clear(){Installed=Enabled=false;}
        internal static bool Move<T>(List<T> pending,int index) where T:class
        {
            if(pending==null || index<2 || index>=pending.Count || pending.Count>512)return false;
            var requested=pending[index];
            if(requested==null)return false;
            // Nothing is removed or added. Keep all other tiles in their
            // original relative order, including the one the worker is using.
            for(int i=index;i>1;i--)pending[i]=pending[i-1];
            pending[1]=requested;
            return true;
        }

        static void Waiting(object gate,List<Tile> pending,Vector3 point,int width,float scale,
            bool distant,WorldGenerator world)
        {
            if(!Installed || Faults!=0 || Thread.CurrentThread.ManagedThreadId!=MainThread ||
               gate==null || pending==null || world==null || distant || width!=64 || scale!=1f)return;
            try{
                if(!Player.m_localPlayer || !ZNet.instance || !ZNet.instance.IsServer() || ZNet.IsOpenServer() ||
                   !ReferenceEquals(world,WorldGenerator.instance))return;
                ++Waits;
                lock(gate){
                    if(pending.Count<3 || pending.Count>512)return;
                    int at=-1;
                    for(int i=0;i<pending.Count;i++){
                        var tile=pending[i];
                        if(tile==null || tile.GetType()!=typeof(Tile) || !ReferenceEquals(tile.m_worldGen,world) || tile.m_menu){++Rejected;return;}
                        if(!tile.IsEqual(point,width,scale,distant,world))continue;
                        if(at!=-1 || !tile.m_center.Equals(point)){++Rejected;return;}
                        at=i;
                    }
                    if(at<2)return;
                    ++Behind;
                    Ahead+=at-1;
                    if(Enabled && Move(pending,at))++Moved;
                }
            }
            catch(Exception){++Faults;Enabled=false;}
        }

        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> code,ILGenerator generator)
        {
            Installed=false;
            var b=new List<CodeInstruction>(code);
            var owner=typeof(HeightmapBuilder);
            var gate=AccessTools.DeclaredField(owner,"m_lock");
            var pending=AccessTools.DeclaredField(owner,"m_toBuild");
            if(b.Count!=12 || gate?.FieldType!=typeof(object) || pending?.FieldType!=typeof(List<Tile>) ||
                b[0].opcode!=OpCodes.Ldarg_0 || b[1].opcode!=OpCodes.Ldarg_1 ||
                b[2].opcode!=OpCodes.Ldarg_2 || b[3].opcode!=OpCodes.Ldarg_3 ||
                b[4].opcode!=OpCodes.Ldarg_S || b[5].opcode!=OpCodes.Ldarg_S ||
                !b[6].Calls(AccessTools.DeclaredMethod(owner,"RequestTerrain")) ||
                b[7].opcode!=OpCodes.Stloc_0 || b[8].opcode!=OpCodes.Ldloc_0 ||
                (b[9].opcode!=OpCodes.Brfalse_S && b[9].opcode!=OpCodes.Brfalse) ||
                b[0].labels.Count!=1 || !Equals(b[9].operand,b[0].labels[0]) ||
                b[10].opcode!=OpCodes.Ldloc_0 || b[11].opcode!=OpCodes.Ret)return b;
            foreach(var i in b)if(i.blocks.Count!=0)return b;
            // Run an exact copy of the first poll and return its result if ready.
            // Original loop preserved intact. One chance to help a blocked request.
            var prologue=new List<CodeInstruction>();
            for(int i=0;i<8;i++)prologue.Add(new CodeInstruction(b[i].opcode,b[i].operand));
            var done=generator.DefineLabel();
            b[10].labels.Add(done);
            prologue.Add(new CodeInstruction(OpCodes.Ldloc_0));
            prologue.Add(new CodeInstruction(OpCodes.Brtrue,done));
            foreach(var field in new[]{gate,pending}){
                prologue.Add(new CodeInstruction(OpCodes.Ldarg_0));
                prologue.Add(new CodeInstruction(OpCodes.Ldfld,field));
            }
            for(int i=1;i<=5;i++)prologue.Add(new CodeInstruction(b[i].opcode,b[i].operand));
            prologue.Add(new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(TerrainWait),nameof(Waiting))));
            b.InsertRange(0,prologue);Installed=true;
            return b;
        }
    }
}
