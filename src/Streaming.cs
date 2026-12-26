using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace OathforgePerformance
{
    // Only the currently loaded game build's regular collision grid has this layout.
    // Cache one grid per thread, never a world, a height, a mesh or a Unity object.
    internal static class Streaming
    {
        [ThreadStatic] private static int[] indices;
        [ThreadStatic] private static int expected;
        [ThreadStatic] private static bool hit;
        internal static long Grids, Reused, AvoidedBytes, Copies, Floats;
        internal static bool Installed;

        internal static bool TryGrid(List<int> temp, int side)
        {
            expected=0;
            hit=false;
            if (side<2 || side>129 || temp==null || temp.Count!=0) return false;
            expected=(side-1)*(side-1)*6;
            if (indices==null || indices.Length!=expected) return false;
            temp.AddRange(indices);
            hit=true;
            return true;
        }

        // The game passes this immediately to Mesh.SetIndices, which reads the array.
        // The first grid is always produced by the game. Other sizes use the original loop.
        internal static int[] Upload(List<int> temp)
        {
            ++Grids;
            int size=expected;
            expected=0;
            if (hit && size>0 && size==temp.Count && indices!=null && indices.Length==size)
            {
                hit=false; ++Reused;
                AvoidedBytes+=size*4L;
                return indices;
            }
            hit=false;
            var array=temp.ToArray();
            if (size>0 && array.Length==size) indices=array;
            return array;
        }

        // Retain the list object and its storage. Never alias game-owned height buffers.
        internal static bool CopyHeights(List<float> target, List<float> source, int count)
        {
            if(count<=0 || source==null || target==null || target.Count!=count ||
                source.Count!=count || ReferenceEquals(source,target) ||
                source.GetType()!=typeof(List<float>) || target.GetType()!=typeof(List<float>))return false;
            target.Clear();
            target.AddRange(source);
            ++Copies; Floats+=count;
            return true;
        }

        internal static IEnumerable<CodeInstruction> Grid(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            Installed=false;
            var body=new List<CodeInstruction>(instructions);
            var field=AccessTools.Field(typeof(Heightmap),"s_tempIndices");
            int clear=body.FindIndex(x=>x.Calls(typeof(List<int>).GetMethod("Clear")));
            int array=body.FindIndex(x=>x.Calls(typeof(List<int>).GetMethod("ToArray")));
            if(body.Count!=226 || field==null || field.FieldType!=typeof(List<int>) ||
                clear<1 || array-clear!=78 || array+3>=body.Count ||
                !Equals(body[clear-1].operand,field) || !Equals(body[array-1].operand,field) ||
                body[array-3].opcode!=OpCodes.Ldarg_0 || body[array+1].opcode!=OpCodes.Ldc_I4_0 ||
                body[array+2].opcode!=OpCodes.Ldc_I4_0 ||
                !body[array+3].Calls(typeof(UnityEngine.Mesh).GetMethod("SetIndices",
                    new[]{typeof(int[]),typeof(UnityEngine.MeshTopology),typeof(int)})))return body;
            if(body[68].Calls(typeof(UnityEngine.Mesh).GetMethod("SetVertices",new[]{typeof(List<UnityEngine.Vector3>)})) &&
               body[67].operand is FieldInfo input && input.Name=="s_tempVertices" && input.FieldType==typeof(List<UnityEngine.Vector3>)){
                body[68].opcode=OpCodes.Call;
                body[68].operand=AccessTools.DeclaredMethod(typeof(CollisionUpload),nameof(CollisionUpload.Set));
            }
            var end=generator.DefineLabel();
            body[array-3].labels.Add(end);
            body[array].opcode=OpCodes.Call;
            body[array].operand=AccessTools.Method(typeof(Streaming),nameof(Upload));
            body.InsertRange(clear+1,new[]{
                new CodeInstruction(OpCodes.Ldsfld,field),
                new CodeInstruction(OpCodes.Ldloc_0),
                new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Streaming),nameof(TryGrid))),
                new CodeInstruction(OpCodes.Brtrue,end)
            });
            if(ZonePaths.Enabled)ZonePaths.InsertAxes(body,generator);
            Installed=true;
            return body;
        }

        internal static IEnumerable<CodeInstruction> Heights(IEnumerable<CodeInstruction> instructions,ILGenerator generator)
        {
            Installed=false;
            var body=new List<CodeInstruction>(instructions);
            int k=body.FindIndex(x=>x.Calls(typeof(List<float>).GetProperty("Item").GetSetMethod()));
            if(body.Count!=149 || k<11 || k+8>=body.Count ||
                !(body[k-7].operand is FieldInfo dst) || dst.Name!="m_heights" || dst.FieldType!=typeof(List<float>) ||
                !(body[k-4].operand is FieldInfo build) || build.Name!="m_buildData" ||
                !(body[k-3].operand is FieldInfo src) || src.Name!="m_baseHeights" || src.FieldType!=typeof(List<float>) ||
                (body[k-9].opcode!=OpCodes.Br_S && body[k-9].opcode!=OpCodes.Br) || body[k+6].opcode!=OpCodes.Ldloc_0 ||
                (body[k+7].opcode!=OpCodes.Blt_S && body[k+7].opcode!=OpCodes.Blt) || body[k+8].opcode!=OpCodes.Ldarg_0)return body;
            var end=generator.DefineLabel();
            body[k+8].labels.Add(end);
            body.InsertRange(k-9,new[]{
                new CodeInstruction(OpCodes.Ldarg_0),new CodeInstruction(OpCodes.Ldfld,dst),
                new CodeInstruction(OpCodes.Ldarg_0),new CodeInstruction(OpCodes.Ldfld,build),
                new CodeInstruction(OpCodes.Ldfld,src),new CodeInstruction(OpCodes.Ldloc_0),
                new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Streaming),nameof(CopyHeights))),
                new CodeInstruction(OpCodes.Brtrue,end)
            });
            Installed=true;
            return body;
        }
    }
}
