using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace OathforgePerformance
{
    // Compare live vertices, including the sign of zero. Never infer that a
    // position, tile ID, seed or old height list implies the same geometry.
    internal static class CollisionUpload
    {
        internal static bool Enabled=true;
        internal static long Unchanged,Changed,Fallback;
        [ThreadStatic] static List<Vector3> prior;
        [ThreadStatic] static bool busy;
        [StructLayout(LayoutKind.Explicit)]
        struct Bits
        {
            [FieldOffset(0)] internal float Value;
            [FieldOffset(0)] internal int Raw;
        }
        internal static int AsBits(float f)=>new Bits{Value=f}.Raw;
        internal static bool Equal(Vector3 a,Vector3 b)=>
            AsBits(a.x)==AsBits(b.x) && AsBits(a.y)==AsBits(b.y) && AsBits(a.z)==AsBits(b.z);
        internal static bool Matches(IList<Vector3> current,IList<Vector3> next)
        {
            if(current==null || next==null || current.Count!=TileData.Count || next.Count!=current.Count ||
               ReferenceEquals(current,next))return false;
            for(int i=0;i<current.Count;i++){
                var item=next[i];
                if(!Equal(item,current[i]) || float.IsNaN(item.y) || float.IsInfinity(item.y))return false;
            }
            return true;
        }
        internal static void Set(Mesh mesh,List<Vector3> vertices)
        {
            // The following call to set_sharedMesh, all triangle updates, bounds,
            // callbacks and rendering still run normally on this same game mesh.
            if(Enabled && !busy && mesh && mesh.isReadable && vertices!=null &&
               vertices.Count==TileData.Count && mesh.vertexCount==TileData.Count && mesh.vertexAttributeCount==1 &&
               mesh.subMeshCount==1 && mesh.GetIndexCount(0)==24576 && mesh.GetTopology(0)==MeshTopology.Triangles){
                busy=true;
                try{
                    if(prior==null)prior=new List<Vector3>(TileData.Count);
                    mesh.GetVertices(prior);
                    if(Matches(prior,vertices)){
                        mesh.RecalculateBounds();
                        ++Unchanged;
                        return;
                    }
                    ++Changed;
                }catch(Exception){++Fallback;Enabled=false;}
                finally{busy=false;}
            }
            mesh.SetVertices(vertices);
        }
    }
}
