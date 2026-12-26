using System;
using System.Collections.Generic;
using UnityEngine;

namespace OathforgePerformance
{
    // Bounded per-thread buffers. No world identities, GameObjects, materials, or heights.
    internal sealed class TileData
    {
        internal const int Side=65, Count=Side*Side;
        private readonly float[] x=new float[Side], z=new float[Side];
        private bool ready;
        private float scale;
        internal bool CaptureAxes(List<Vector3> vertices,float step)
        {
            ready=false;
            if(vertices==null || vertices.Count!=Count || !(step>0f) || float.IsInfinity(step))return false;
            for(int i=0;i<Side;i++){ x[i]=vertices[i].x; z[i]=vertices[i*Side].z; }
            for(int i=0;i<Count;i++)
            {
                var v=vertices[i];
                if(!v.x.Equals(x[i%Side]) || !v.z.Equals(z[i/Side]))return false;
            }
            scale=step;
            ready=true;
            return true;
        }
        internal bool FillVertices(List<Vector3> output,List<float> heights,float step,ref float high,ref float low)
        {
            if(!ready || scale!=step || output==null || output.Count!=0 ||
               heights==null || heights.Count!=Count)return false;
            int k=0;
            for(int row=0;row<Side;row++)
            {
                float depth=z[row];
                for(int col=0;col<Side;col++)
                {
                    // Match CalcVertex's zero-height offset, including signed zero.
                    float h=0f+heights[k++];
                    output.Add(new Vector3(x[col],h,depth));
                    if(h>high)high=h;
                    if(h<low)low=h;
                }
            }
            return true;
        }

        internal struct Key
        {
            internal uint A,B,C,D;
            internal bool Uniform;
            internal bool Same(Key other)=>A==other.A && B==other.B && C==other.C && D==other.D && Uniform==other.Uniform;
            internal static uint Pack(Color32 v)=>(uint)(v.r|(v.g<<8)|(v.b<<16)|(v.a<<24));
        }
        private sealed class Slot
        {
            internal Key Key;
            internal Color32[] Colors;
            internal bool Verified;
        }
        private readonly Slot[] entries=new Slot[8];
        private int next;
        private Vector2[] uvs;
        private bool rejected;
        private Slot Find(Key k)
        {
            foreach(var slot in entries)if(slot!=null && slot.Key.Same(k))return slot;
            return null;
        }
        internal bool Fill(Key key,List<Vector2> uv,List<Color32> colors)
        {
            if(rejected || uv.Count!=0 || colors.Count!=0)return false;
            var entry=Find(key);
            if(entry==null || !entry.Verified)return false;
            uv.AddRange(uvs);
            colors.AddRange(entry.Colors);
            return true;
        }
        // Require two independently computed identical results for a key.
        // Unexpected geometry disables reuse on this thread for the session.
        internal void Learn(Key key,List<Vector2> uv,List<Color32> colors)
        {
            if(rejected)return;
            if(uv.Count!=Count || colors.Count!=Count){rejected=true;return;}
            var item=Find(key);
            if(uvs==null)uvs=uv.ToArray();
            for(int i=0;i<Count;i++)
            {
                var v=uv[i];
                if(v.x!=uvs[i].x || v.y!=uvs[i].y ||
                    (item!=null && Key.Pack(item.Colors[i])!=Key.Pack(colors[i])))
                {rejected=true;return;}
            }
            if(item!=null){item.Verified=true;return;}
            var slot=entries[next];
            if(slot==null)entries[next]=slot=new Slot{Colors=new Color32[Count]};
            slot.Key=key;
            slot.Verified=false;
            colors.CopyTo(slot.Colors);
            next=(next+1)%entries.Length;
        }
    }
}
