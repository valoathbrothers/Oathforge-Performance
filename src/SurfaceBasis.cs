using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    // A normal or tangent can only be reused on the same mesh inputs. The
    // original render buffers, palette, triangles, UVs and bounds stay live.
    internal sealed class SurfaceBasis
    {
        const int Count=TileData.Count, Capacity=24;
        internal static bool Enabled,Installed;
        internal static long Hits,Learning,Bypass,Faults;
        [ThreadStatic] static SurfaceBasis cache;
        [ThreadStatic] static bool busy;

        sealed class Slot
        {
            internal readonly Vector3[] Positions=new Vector3[Count];
            internal readonly Vector3[] Normals=new Vector3[Count];
            internal readonly Vector4[] Tangents=new Vector4[Count];
            internal int Key;
            internal long Used;
            internal bool Verified;
        }
        readonly Slot[] slots=new Slot[Capacity];
        readonly List<Vector3> normalList=new List<Vector3>(Count);
        readonly List<Vector4> tangentList=new List<Vector4>(Count);
        int[] triangles;
        Vector2[] coordinates;
        long stamp;
        bool reject;

        static int Bits(float x)=>CollisionUpload.AsBits(x);
        internal static bool Valid(List<Vector3> v,List<int> t,List<Vector2> uv)=>
            v!=null && v.Count==Count && t!=null && t.Count==24576 && uv!=null && uv.Count==Count;

        internal bool Layout(List<int> t,List<Vector2> uv)
        {
            if(triangles==null){triangles=t.ToArray();coordinates=uv.ToArray();return true;}
            if(t.Count!=triangles.Length || uv.Count!=coordinates.Length)return false;
            for(int i=0;i<t.Count;i++)if(t[i]!=triangles[i])return false;
            for(int i=0;i<uv.Count;i++){
                var a=uv[i];var b=coordinates[i];
                if(Bits(a.x)!=Bits(b.x) || Bits(a.y)!=Bits(b.y))return false;
            }
            return true;
        }

        static int Key(List<Vector3> v)
        {
            int h=17;
            for(int i=0;i<Count;i+=264)h=unchecked(h*31+Bits(v[i].y));
            return h;
        }
        internal static bool Same(Vector3[] old,List<Vector3> v)
        {
            if(v.Count!=Count || old.Length!=Count)return false;
            for(int i=0;i<Count;i++)if(!CollisionUpload.Equal(old[i],v[i]))return false;
            return true;
        }
        internal static bool Same(Vector4[] old,List<Vector4> v)
        {
            if(v.Count!=Count || old.Length!=Count)return false;
            for(int i=0;i<Count;i++){
                var a=v[i];var b=old[i];
                if(Bits(a.x)!=Bits(b.x) || Bits(a.y)!=Bits(b.y) || Bits(a.z)!=Bits(b.z) || Bits(a.w)!=Bits(b.w))return false;
            }
            return true;
        }

        Slot Find(List<Vector3> v,out int where)
        {
            where=0;
            int key=Key(v);
            long oldest=long.MaxValue;
            for(int i=0;i<Capacity;i++){
                var slot=slots[i];
                if(slot==null){where=i;break;}
                if(slot.Key==key && Same(slot.Positions,v)){
                    slot.Used=++stamp;where=i;return slot;
                }
                if(slot.Used<oldest){where=i;oldest=slot.Used;}
            }
            return null;
        }

        internal void Learn(List<Vector3> v,List<Vector3> normals,List<Vector4> tangents)
        {
            if(reject || v.Count!=Count || normals.Count!=Count || tangents.Count!=Count)return;
            int index;
            var slot=Find(v,out index);
            if(slot==null){
                slot=slots[index]??(slots[index]=new Slot());
                slot.Used=++stamp;slot.Key=Key(v);slot.Verified=false;
                v.CopyTo(slot.Positions);normals.CopyTo(slot.Normals);tangents.CopyTo(slot.Tangents);
                return;
            }
            if(!Same(slot.Normals,normals) || !Same(slot.Tangents,tangents)){reject=true;++Faults;return;}
            slot.Verified=true;
        }
        internal bool Has(List<Vector3> v)
        {
            int idx;
            return !reject && Find(v,out idx)?.Verified==true;
        }
        static void Original(Mesh mesh){mesh.RecalculateNormals();mesh.RecalculateTangents();}

        internal static void Calculate(Mesh mesh,List<Vector3> v,List<int> t,List<Vector2> uv)
        {
            if(!Enabled || busy || !Valid(v,t,uv) || !mesh || !mesh.isReadable ||
               mesh.vertexCount!=Count || mesh.subMeshCount!=1 || mesh.GetTopology(0)!=MeshTopology.Triangles){
                ++Bypass;Original(mesh);return;
            }
            busy=true;
            try{
                var c=cache??(cache=new SurfaceBasis());
                if(c.reject || !c.Layout(t,uv)){++Bypass;Original(mesh);return;}
                int idx;
                var slot=c.Find(v,out idx);
                if(slot!=null && slot.Verified){
                    mesh.SetNormals(slot.Normals);
                    mesh.SetTangents(slot.Tangents);
                    ++Hits;return;
                }
                Original(mesh);
                mesh.GetNormals(c.normalList);mesh.GetTangents(c.tangentList);
                c.Learn(v,c.normalList,c.tangentList);++Learning;
            }
            catch(Exception){++Faults;Enabled=false;Original(mesh);}
            finally{busy=false;}
        }

        internal static void Rewrite(List<CodeInstruction> b)
        {
            Installed=false;
            if(b.Count!=206 || typeof(Mesh).Module.ModuleVersionId!=new Guid("f3cbccc0-a7a6-4989-ab38-1135c726b330"))return;
            MethodInfo normals=AccessTools.DeclaredMethod(typeof(Mesh),"RecalculateNormals",Type.EmptyTypes);
            MethodInfo tangents=AccessTools.DeclaredMethod(typeof(Mesh),"RecalculateTangents",Type.EmptyTypes);
            if(normals==null || tangents==null || Harmony.GetPatchInfo(normals)?.Owners.Count>0 ||
               Harmony.GetPatchInfo(tangents)?.Owners.Count>0 ||
               !b[193].Calls(normals) || !b[196].Calls(tangents) || b[194].opcode!=OpCodes.Ldarg_0 ||
               !Equals(b[195].operand,b[192].operand))return;
            for(int i=193;i<=196;i++)if(b[i].labels.Count!=0 || b[i].blocks.Count!=0)return;
            var map=typeof(Heightmap);
            var v=AccessTools.Field(map,"s_tempVertices");
            var t=AccessTools.Field(map,"s_tempIndices");
            var uv=AccessTools.Field(map,"s_tempUVs");
            if(v?.FieldType!=typeof(List<Vector3>) || t?.FieldType!=typeof(List<int>) || uv?.FieldType!=typeof(List<Vector2>) ||
               !Equals(b[172].operand,v) || !Equals(b[185].operand,t) || !Equals(b[181].operand,uv))return;
            b[193]=new CodeInstruction(OpCodes.Ldsfld,v);
            b[194]=new CodeInstruction(OpCodes.Ldsfld,t);
            b[195]=new CodeInstruction(OpCodes.Ldsfld,uv);
            b[196]=new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(SurfaceBasis),nameof(Calculate)));
            Installed=true;
        }
        internal static void Clear(){cache=null;Enabled=false;busy=false;}
    }
}
