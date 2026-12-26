using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    // The original static area query clears a private scratch list, then
    // tests every loaded map against the camera. No overlap can require a
    // rebuild if no map anywhere has a rebuild queued. When a single tile
    // has work, run the entire original area test, in its normal order.
    internal static class PendingTerrain
    {
        internal static bool Enabled,Installed;
        internal static long Checks,Shortcuts,Busy,Faults;
        internal static bool Empty(List<Heightmap> maps)
        {
            if(!Enabled || !Installed || maps==null)return false;
            ++Checks;
            try{
                int n=maps.Count;
                for(int i=0;i<n;i++){
                    var map=maps[i];
                    if(!map || map.HaveQueuedRebuild()){++Busy;return false;}
                }
                ++Shortcuts;
                return true;
            }catch(Exception){++Faults;Enabled=false;return false;}
        }
        internal static IEnumerable<CodeInstruction> CheckArea(IEnumerable<CodeInstruction> instructions,ILGenerator generator)
        {
            Installed=false;
            var b=new List<CodeInstruction>(instructions);
            var type=typeof(Heightmap);
            var live=AccessTools.DeclaredField(type,"s_heightmaps");
            var scratch=AccessTools.DeclaredField(type,"s_tempHmaps");
            if(live==null || !live.IsStatic || live.FieldType!=typeof(List<Heightmap>) || scratch==null ||
               scratch.FieldType!=live.FieldType || b.Count!=29 || !b[0].LoadsField(scratch) ||
               !b[1].Calls(typeof(List<Heightmap>).GetMethod("Clear")) || b[2].opcode!=OpCodes.Ldarg_0 ||
               b[2].blocks.Count!=0 || b[2].labels.Count!=0 || b[3].opcode!=OpCodes.Ldarg_1 ||
               !b[4].LoadsField(scratch) || !b[5].Calls(AccessTools.DeclaredMethod(type,"FindHeightmap",new[]{typeof(Vector3),typeof(float),typeof(List<Heightmap>)})) ||
               !b[12].Calls(AccessTools.DeclaredMethod(type,"HaveQueuedRebuild",Type.EmptyTypes)) ||
               b[25].opcode!=OpCodes.Ldc_I4_0 || b[26].opcode!=OpCodes.Ret)return b;
            var normal=generator.DefineLabel();
            b[2].labels.Add(normal);
            b.InsertRange(2,new[]{
                new CodeInstruction(OpCodes.Ldsfld,live),
                new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(PendingTerrain),nameof(Empty))),
                new CodeInstruction(OpCodes.Brfalse,normal),
                new CodeInstruction(OpCodes.Ldc_I4_0),
                new CodeInstruction(OpCodes.Ret)
            });
            Installed=true;
            return b;
        }
    }
}
