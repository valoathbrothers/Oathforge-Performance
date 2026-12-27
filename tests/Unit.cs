using System;
using System.Threading;
using ThreadPriority=System.Threading.ThreadPriority;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using OathforgePerformance;

static class Unit
{
    static int checks;
    static void Require(bool condition,string label)
    {
        if(!condition)throw new Exception(label);
        ++checks;
    }
    static void HookLayoutTests()
    {
        var method=typeof(EquipmentLists).GetMethod("Rewrite",BindingFlags.Static|BindingFlags.NonPublic);
        var other=typeof(Unit).GetMethod(nameof(HookLayoutTests),BindingFlags.Static|BindingFlags.NonPublic);
        Patch Entry(MethodInfo m,string owner)=>new Patch(m,0,owner,Priority.Normal,null,null,false,false,null);
        var own=Entry(method,Plugin.Id);
        var scan=typeof(ViewScan).GetMethod("Rewrite",BindingFlags.Static|BindingFlags.NonPublic);
        var scanPatch=Entry(scan,Plugin.Id);
        Require(!ViewScan.SoloTranspiler(null) && !ViewScan.SoloTranspiler(new PatchInfo()),"missing scan");
        foreach(var changed in new[]{own,Entry(scan,"external")})
            Require(!ViewScan.SoloTranspiler(new PatchInfo{transpilers=new[]{changed}}),"scan method and owner");
        var extra=Entry(other,"external");
        Patch[] List(int count)=>Enumerable.Repeat(extra,count).ToArray();
        Require(!Plugin.SinglePrefix(null) && !Plugin.SceneHooks(null) && !ZonePaths.SinglePostfix(null) &&
            !EquipmentLists.OwnTarget(null),"missing hook list");
        for(int pre=0;pre<=3;pre++)
        for(int post=0;post<=2;post++)
        for(int tr=0;tr<=2;tr++)
        for(int fin=0;fin<=2;fin++)
        for(int il=0;il<=1;il++){
            var hooks=new Patches(List(pre),List(post),Enumerable.Repeat(own,tr).ToArray(),List(fin),List(il));
            bool noEdit=tr==0 && il==0;
            Require(Plugin.SinglePrefix(hooks)==(pre==1 && post==0 && fin==0 && noEdit),"grounding and reset");
            Require(Plugin.SceneHooks(hooks)==(pre>=1 && pre<=2 && post==0 && fin<=1 && noEdit),"scene recovery");
            Require(ZonePaths.SinglePostfix(hooks)==(pre==0 && post==1 && fin==0 && noEdit),"palette");
            Require(EquipmentLists.OwnTarget(hooks)==(tr==1 && pre+post+fin+il==0),"equipment");
            var info=new PatchInfo{prefixes=List(pre),postfixes=List(post),
                transpilers=Enumerable.Repeat(scanPatch,tr).ToArray(),finalizers=List(fin),ilmanipulators=List(il)};
            Require(ViewScan.SoloTranspiler(info)==(tr==1 && pre+post+fin+il==0),"complete scan ownership");
        }
        foreach(var foreign in new[]{Entry(other,Plugin.Id),Entry(method,"external")})
            Require(!EquipmentLists.OwnTarget(new Patches(List(0),List(0),new[]{foreign},List(0),List(0))),"foreign equipment callback");
    }
    sealed class WorkerSettings:SoloWorkers.ISettings
    {
        internal int Current=7,Sets,Resets,ThreadWrites;
        internal bool KeepCount,KeepPriority,ReadError,SetBeforeError,SetAfterError,ResetAfterError,PriorityAfterError;
        internal int? Native;
        internal ThreadPriority Level=ThreadPriority.Normal;
        public int Count
        {
            get{if(ReadError)throw new Exception();return Current;}
            set{
                ++Sets;
                if(SetBeforeError)throw new Exception();
                Current=value;
                if(SetAfterError)throw new Exception();
            }
        }
        public void ResetCount(){
            ++Resets;
            if(!KeepCount)Current=7;
            if(ResetAfterError)throw new Exception();
        }
        public int NativePriority=>Native??((int)Level-(int)ThreadPriority.Normal);
        public ThreadPriority Priority
        {
            get=>Level;
            set{
                ++ThreadWrites;
                if(!KeepPriority || value!=ThreadPriority.Normal)Level=value;
                if(PriorityAfterError)throw new Exception();
            }
        }
    }
    static void WorkerSettingsTests()
    {
        var game=typeof(ZNet).Module.ModuleVersionId;
        var engine=typeof(Unity.Jobs.LowLevel.Unsafe.JobsUtility).Module.ModuleVersionId;
        Require(SoloWorkers.Supported(game,engine) && !SoloWorkers.Supported(Guid.Empty,engine) &&
            !SoloWorkers.Supported(game,Guid.Empty) && !SoloWorkers.Supported(engine,game),"game and jobs versions");
        SoloWorkers Create(WorkerSettings f)=>new SoloWorkers(f){Enabled=true,Foreground=true};
        var fake=new WorkerSettings();
        var s=Create(fake);
        s.Acquire(8,7,false);
        s.Disarm();s.Acquire(8,7,true);
        Require(!s.Owns && !s.Enabled && fake.Sets==0 && fake.ThreadWrites==0,"stopped before startup");
        fake=new WorkerSettings();s=Create(fake);
        for(int i=0;i<10;i++){
            s.Acquire(8,7,true);
            Require(s.Owns && fake.Current==4 && fake.Level==ThreadPriority.AboveNormal,"acquired");
            s.Release();
            Require(!s.Owns && s.Enabled && fake.Current==7 && fake.Level==ThreadPriority.Normal,"focus or session restored");
        }
        s.Disarm();s.Acquire(8,7,true);
        Require(!s.Enabled && !s.Owns && s.Applied==10 && s.Restored==10 && s.Raised==10 && s.Returned==10,"permanent shutdown");
        foreach(bool takeover in new[]{false,true})
        foreach(bool readError in new[]{false,true}){
            fake=new WorkerSettings{KeepCount=true,KeepPriority=true};s=Create(fake);
            s.Acquire(8,7,true);
            fake.ReadError=readError;
            s.Disarm();
            Require(!s.Enabled && s.Owns && s.Failures==2 && fake.Current==4 && fake.Level==ThreadPriority.AboveNormal,"retained failed restores");
            int resets=fake.Resets,writes=fake.ThreadWrites;
            if(takeover){fake.Current=6;fake.Level=ThreadPriority.BelowNormal;}
            fake.ReadError=fake.KeepCount=fake.KeepPriority=false;
            for(int i=0;i<180;i++)s.Retry();
            s.Acquire(8,7,true);
            Require(!s.Owns && fake.Current==(takeover?6:7) && fake.Level==(takeover?ThreadPriority.BelowNormal:ThreadPriority.Normal),"retry after failure");
            Require(fake.Resets==resets+(takeover?0:1) && fake.ThreadWrites==writes+(takeover?0:1) &&
                fake.Sets==1 && s.Conflicts==(takeover?2:0),"no foreign writes");
        }
        fake=new WorkerSettings{KeepCount=true,KeepPriority=true};s=Create(fake);
        s.Acquire(8,7,true);s.Disarm();
        for(int i=0;i<180;i++)s.Retry();
        Require(s.Owns && fake.Resets==4 && fake.ThreadWrites==5 && s.Failures==8,"three automatic retries");
        fake.KeepCount=fake.KeepPriority=false;
        s.Disarm();
        Require(!s.Owns && s.Returned==1 && s.Restored==1,"later shutdown can still restore");
        foreach(bool after in new[]{false,true}){
            fake=new WorkerSettings{SetBeforeError=!after,SetAfterError=after};s=Create(fake);
            s.Acquire(8,7,true);s.Retry();
            Require(!s.Enabled && !s.Owns && fake.Current==7 && fake.Resets==(after?1:0) && fake.ThreadWrites==0,
                "partial application preserves the original count");
        }
        fake=new WorkerSettings{ResetAfterError=true};s=Create(fake);
        s.Acquire(8,7,true);fake.PriorityAfterError=true;s.Release();
        Require(s.Owns && !s.Enabled && s.Failures==2 && fake.Current==7 && fake.Level==ThreadPriority.Normal,"restore failed after write");
        s.Retry();
        Require(!s.Owns && s.Returned==1 && s.Restored==1 && fake.Resets==1 && fake.ThreadWrites==2,"readback confirms completed restores");
        fake=new WorkerSettings();s=Create(fake);s.Acquire(8,7,true);
        fake.Native=int.MaxValue;s.Release();
        Require(s.Owns && s.Failures==1 && fake.Current==7 && fake.ThreadWrites==1,"unknown native priority");
        fake.Native=-1;s.Retry();
        Require(!s.Owns && s.Conflicts==1 && fake.ThreadWrites==1,"new native owner retained");
        fake=new WorkerSettings{Current=6};s=Create(fake);s.Acquire(8,7,true);
        Require(!s.Enabled && !s.Owns && fake.Sets==0 && fake.ThreadWrites==0,"other worker override");
    }
    static void NavigationChecks()
    {
        var rng=new System.Random(197);
        var previous=new List<KeyValuePair<Vector3,UnityEngine.AI.NavMeshLinkInstance>>();
        var next=new List<Vector3>();
        var map=new Dictionary<Vector3,int>();
        var order=new int[1024];
        var used=new int[1024];
        int Plan()=>EdgeLinks.Plan(previous,next,order,used,map);
        Require(Plan()==-1,"empty path");
        for(int round=0;round<320;round++){
            previous.Clear();next.Clear();
            int count=2+rng.Next(300);
            for(int i=0;i<count;i++){
                var p=new Vector3(i*0.0625f,rng.Next(-500,499),51f);
                previous.Add(new KeyValuePair<Vector3,UnityEngine.AI.NavMeshLinkInstance>(p,default));
                next.Insert(rng.Next(next.Count+1),p);
            }
            Require(Plan()==count,"reordered links");
            for(int i=0;i<count;i++)Require(next[i].Equals(previous[order[i]].Key),"same position");
            var first=next[0];
            next[0]=new Vector3(first.x+.000002f,first.y,first.z);
            Require(Plan()==count-1,"small offset must not be approximated away");
            next[0]=next[1];
            Require(Plan()==count-1,"extra copy in target");
            next[0]=new Vector3(first.x,float.NaN,0);
            Require(Plan()==-1,"invalid coordinate");
            next.RemoveAt(0);
            Require(Plan()==count-1,"missing point");
            previous[0]=previous[1];
            Require(Plan()<count,"missing copy in target");
        }
        for(int round=0;round<256;round++){
            previous.Clear();next.Clear();
            int count=8+rng.Next(300);
            for(int i=0;i<count;i++){
                var p=new Vector3(11f,rng.Next(12),0);
                previous.Add(new KeyValuePair<Vector3,UnityEngine.AI.NavMeshLinkInstance>(p,default));
                next.Insert(rng.Next(next.Count+1),p);
            }
            Require(Plan()==count,"matching multiple occurrences");
            var latest=new Dictionary<Vector3,int>();
            for(int i=0;i<count;i++){
                Require(next[i].Equals(previous[order[i]].Key) &&
                    (!latest.TryGetValue(next[i],out int last) || order[i]>last),"stable duplicate assignment");
                latest[next[i]]=order[i];
            }
            var other=next.FindIndex(p=>!p.Equals(next[0]));
            if(other>0){
                next[other]=next[0];
                Require(Plan()==count-1,"different multiplicity");
            }
            next[0]=new Vector3(float.PositiveInfinity,1f,1f);
            Require(Plan()==-1,"infinite input");
        }
        var unused=new List<KeyValuePair<Vector3,UnityEngine.AI.NavMeshLinkInstance>>();
        for(int round=0;round<520;round++){
            previous.Clear();next.Clear();
            int size=3+rng.Next(198);
            for(int i=0;i<size;i++){
                var point=new Vector3(i/5,27,rng.Next(4));
                previous.Add(new KeyValuePair<Vector3,UnityEngine.AI.NavMeshLinkInstance>(point,default));
                if(rng.Next(10)>=2)next.Insert(rng.Next(next.Count+1),point);
            }
            next.Insert(rng.Next(next.Count+1),new Vector3(0f,-25f,0f));
            var taken=new bool[size];
            int total=Plan();
            int rest=EdgeLinks.Remainder(previous,order,next.Count,used,unused);
            Require(rest>=0 && total+rest==size && previous.Count==size,"conserve old handles");
            for(int i=0;i<next.Count;i++){
                int slot=order[i];
                Require(slot<0 || (!taken[slot] && previous[slot].Key.Equals(next[i])),"one use per point");
                if(slot>=0)taken[slot]=true;
            }
            Require(previous.Where((a,k)=>!taken[k]).SequenceEqual(unused),"unchanged removal queue");
            foreach(int n in new[]{0,-2,previous.Count}){
                order[0]=n;order[1]=n;
                Require(EdgeLinks.Remainder(previous,order,2,used,unused)==-1,"invalid or duplicated source slot");
            }
            Require(EdgeLinks.Remainder(previous,order,3,used,previous)==-1,"no aliased output");
        }
        var inputs=new List<object>();
        for(int n=0;n<=513;n++){
            if(n>0)inputs.Add(new object());
            var priors=inputs.ToArray();
            foreach(int target in new[]{-1,0,1,2,n/2,n-1,n}){
                var trial=new List<object>(inputs);
                bool active=target>=2 && target<n && n<=512;
                Require(TerrainWait.Move(trial,target)==active,"mandatory build order");
                if(active){
                    Require(ReferenceEquals(trial[1],priors[target]) && ReferenceEquals(trial[0],priors[0]),"worker slot unchanged");
                    trial.RemoveAt(1);trial.Insert(target,priors[target]);
                }
                Require(trial.SequenceEqual(inputs),"same jobs and relative order");
            }
        }
        Require(!TerrainWait.Move<object>(null,3) && !TerrainWait.Move(new List<object>{new object(),new object(),null},2),"absent terrain task");
        var shape=new EdgeLinks.Shape{from=Vector3.one,to=Vector3.zero,perpendicular=Vector3.forward,
            agent=2,width=.25f,cost=1};
        var different=shape;
        Require(shape.Same(different),"matching edge parameters");
        different.agent++;
        Require(!shape.Same(different),"different agent");
        different=shape;different.cost+=.1f;
        Require(!shape.Same(different),"different cost");
        different=shape;different.width+=.0000005f;
        Require(!shape.Same(different),"different width");
        different=shape;different.perpendicular=Vector3.down;
        Require(!shape.Same(different),"different edge direction");
        different=shape;different.to=Vector3.right;
        Require(!shape.Same(different),"different destination");
    }
    static void Exercise()
    {
        foreach(KeyCode k in Enum.GetValues(typeof(KeyCode)))
        {
            var key=k;
            Require(InputNames.Get(ref key)==k.ToString() && k==key,"enum");
            Require(InputNames.Get(ref key)==k.ToString(),"repeat");
        }
        var rng=new System.Random(123);
        for(int i=0;i<8192;i++)
        {
            var key=(KeyCode)(rng.Next(-10,700));
            Require(InputNames.Get(ref key)==key.ToString(),"rebinding");
        }
    }
    static void VerifySites(int n)
    {
        var code=new List<CodeInstruction>();
        for(int i=0;i<n;i++){
            code.Add(new CodeInstruction(OpCodes.Constrained,typeof(KeyCode)));
            code.Add(new CodeInstruction(OpCodes.Callvirt,typeof(object).GetMethod("ToString",Type.EmptyTypes)));
        }
        Require(ReferenceEquals(code,InputNames.Rewrite(code,null)),"unknown shortcut owner");
        Require(ReferenceEquals(code,InputNames.Rewrite(code,typeof(object).GetMethod("ToString",Type.EmptyTypes))),"unrelated shortcut method");
        var result=new List<CodeInstruction>(InputNames.RewriteBody(code));
        Require(result.Count==code.Count,"length");
        for(int i=0;i<n;i++){
            Require(result[2*i].opcode==(n==3?OpCodes.Nop:OpCodes.Constrained),"prefix");
            Require(result[2*i+1].opcode==(n==3?OpCodes.Call:OpCodes.Callvirt),"call");
        }
    }

    static void SharedShortcutTests()
    {
        var keys=new[]{KeyCode.LeftControl,KeyCode.B,KeyCode.RightShift,KeyCode.F,KeyCode.X};
        var calls=new List<KeyCode>();
        for(int state=0; state<32; state++)
        {
            Func<KeyCode,bool> read=k=>{calls.Add(k);return (state&(1<<Array.IndexOf(keys,k)))!=0;};
            foreach(var main in keys)
            for(int mask=0;mask<32;mask++){
                var chord=new[]{main}.Concat(keys.Where((x,i)=>(mask&(1<<i))!=0)).ToArray();
                calls.Clear();
                bool expected=chord.All(k=>k==main || read(k)) && keys.All(k=>!read(k)||chord.Contains(k));
                var expectedCalls=calls.ToArray();
                calls.Clear();
                Require(ShortcutChecks.Match(chord,keys,read)==expected,"shortcut match");
                Require(expectedCalls.SequenceEqual(calls),"live input order");
            }
        }
        var shortcut=new[]{keys[1],keys[0]};
        Func<KeyCode,bool> held=k=>k==keys[0] || k==keys[1];
        shortcut[0]=keys[2];
        Require(!ShortcutChecks.Match(shortcut,keys,held),"unrelated key held");
        shortcut[0]=keys[1];
        for(int i=0;i<50;i++) ShortcutChecks.Match(shortcut,keys,held);
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++)ShortcutChecks.Match(shortcut,keys,held);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Require(bytes==0,"shortcut steady state allocations");
    }


    static int[] Grid(int side)
    {
        var indices=new List<int>();
        for (int y=0;y<side-1;y++)
            for(int x=0;x<side-1;x++)
            {
                int i=x+y*side;
                indices.Add(i);indices.Add(i+side);indices.Add(i+1);
                indices.Add(i+1);indices.Add(i+side);indices.Add(i+side+1);
            }
        return indices.ToArray();
    }
    static void Geometry()
    {
        foreach(int size in new[]{2,9,33,65,129,130,65})
        {
            var input=Grid(size);
            for(int pass=0;pass<3;pass++)
            {
                var scratch=new List<int>();
                bool used=Streaming.TryGrid(scratch,size);
                if(pass>0)Require(used==(size<=129),"cache eligibility");
                if(!used)scratch.AddRange(input);
                var actual=Streaming.Upload(scratch);
                Require(input.SequenceEqual(scratch) && input.SequenceEqual(actual),"identical triangles");
                scratch.Clear();
                Require(actual.SequenceEqual(input),"scratch independent");
            }
        }
        Require(!Streaming.TryGrid(new List<int>{7},65),"unexpected prior contents");
        var a=new List<float>{1,2,3,4,5};
        var b=new List<float>{-0f,float.NaN,float.NegativeInfinity,float.Epsilon,7.25f};
        var cap=a.Capacity;
        Require(!Streaming.CopyHeights(a,b,4) && a[0]==1,"size mismatch");
        Require(!Streaming.CopyHeights(a,a,5) && a[0]==1,"alias");
        Require(!Streaming.CopyHeights(a,null,5) && a[0]==1,"missing data");
        Require(Streaming.CopyHeights(a,b,5) && a.Capacity==cap,"preserve storage");
        for(int i=0;i<5;i++)
            Require(BitConverter.GetBytes(a[i]).SequenceEqual(BitConverter.GetBytes(b[i])),"bitwise heights");
        b[0]=25;
        Require(a[0]==0,"independent lists");
        Require(Streaming.CopyHeights(a,b,5) && a[0]==25,"changed terrain");
    }
    static void ZoneChecks()
    {
        var tile=new TileData();
        var list=new List<Vector3>();
        var output=new List<Vector3>();
        var heights=new List<float>();
        var uvs=new List<Vector2>();
        var colors=new List<Color32>();
        var copy=new List<Color32>();
        var coordinates=new List<Vector2>();
        var key=new TileData.Key{ A=7,B=3,C=5,D=9,Uniform=false };
        for(int i=0;i<TileData.Count;i++)
        {
            int x=i%65,z=i/65;
            list.Add(new Vector3(x-32,0,z-32));
            heights.Add(i/13f-50);
            uvs.Add(new Vector2(x/64f,z/64f));
            colors.Add(new Color32((byte)x,(byte)z,(byte)i,255));
        }
        float high=-999999f,low=999999f;
        Require(!tile.FillVertices(output,heights,1,ref high,ref low),"cold vertices");
        Require(tile.CaptureAxes(list,1),"axes accepted");
        Require(!tile.FillVertices(output,heights,2,ref high,ref low),"different scale");
        Require(tile.FillVertices(output,heights,1,ref high,ref low),"new heights");
        Require(low==heights.Min() && high==heights.Max(),"bounds");
        for(int i=0;i<output.Count;i++)Require(output[i].x==list[i].x && output[i].z==list[i].z &&
            output[i].y==heights[i],"exact fresh position");
        list[73]=new Vector3(99,0,0);
        Require(!tile.CaptureAxes(list,1),"non-grid rejected");
        tile.Learn(key,uvs,colors);
        Require(!tile.Fill(key,coordinates,copy),"unverified key");
        tile.Learn(key,uvs,colors);
        var mismatch=key;mismatch.Uniform=true;
        Require(!tile.Fill(mismatch,coordinates,copy),"different uniform branch");
        mismatch=key;mismatch.D++;
        Require(!tile.Fill(mismatch,coordinates,copy),"different color");
        Require(tile.Fill(key,coordinates,copy),"verified buffers");
        for(int i=0;i<copy.Count;i++)Require(TileData.Key.Pack(copy[i])==TileData.Key.Pack(colors[i]) &&
            coordinates[i].x==uvs[i].x && coordinates[i].y==uvs[i].y,"byte and coordinate match");
        colors[11]=new Color32(1,2,3,4);
        tile.Learn(key,uvs,colors);
        coordinates.Clear();copy.Clear();
        Require(!tile.Fill(key,coordinates,copy),"contradiction disables cache");
    }
    static void CollisionChecks()
    {
        var original=Enumerable.Range(0,4225).Select(i=>new Vector3(i%65,i/128f,i/65)).ToArray();
        var copy=original.ToList();
        Require(CollisionUpload.Matches(original,copy),"identical collision vertices");
        Require(!CollisionUpload.Matches(original,original) && !CollisionUpload.Matches(null,copy),"distinct storage");
        foreach(int index in new[]{0,1,64,65,2112,4223,4224}){
            var v=copy[index];
            copy[index]=new Vector3(v.x,v.y+.00001f,v.z);
            Require(!CollisionUpload.Matches(original,copy),"small height change");
            copy[index]=v;
        }
        copy[0]=new Vector3(BitConverter.ToSingle(BitConverter.GetBytes(int.MinValue),0),0,0);
        Require(!CollisionUpload.Matches(original,copy),"different signed zero");
        copy.RemoveAt(0);
        Require(!CollisionUpload.Matches(original,copy),"different vertex count");
    }
    static void BasisChecks()
    {
        var cache=new SurfaceBasis();
        var p=Enumerable.Range(0,4225).Select(i=>new Vector3(i%65,i/128f,i/65)).ToList();
        var n=p.ToList();
        var t=p.Select(v=>new Vector4(v.x,v.y,v.z,1)).ToList();
        var uv=p.Select(v=>new Vector2(v.x,v.z)).ToList();
        var ids=Enumerable.Range(0,24576).Select(i=>i%4225).ToList();
        Require(SurfaceBasis.Valid(p,ids,uv) && cache.Layout(ids,uv),"basis shape");
        cache.Learn(p,n,t);
        Require(!cache.Has(p),"require two matching bases");
        cache.Learn(p,n,t);
        Require(cache.Has(p),"basis learned");
        var first=p[3];p[3]=new Vector3(first.x,1,first.z);
        Require(!cache.Has(p),"signature collision cannot bypass vertex comparison");
        p[3]=first;
        Require(cache.Has(p),"old positions still available");
        ids[31]++;
        Require(!cache.Layout(ids,uv),"different index winding");
        ids[31]--;
        uv[232]=new Vector2(.1f,0);
        Require(!cache.Layout(ids,uv),"different UV");
        t[33]=new Vector4(0,0,0,-1);
        cache.Learn(p,n,t);
        Require(!cache.Has(p),"divergent output disables basis");
        var evict=new SurfaceBasis();
        for(int i=0;i<25;i++){
            p[0]=new Vector3(0,i,0);
            evict.Learn(p,n,t);evict.Learn(p,n,t);
            Require(evict.Has(p),"newly learned normals");
        }
        p[0]=new Vector3(0,0,0);
        Require(!evict.Has(p),"bounded slots");
    }
    static void EquipmentChecks()
    {
        foreach(bool clients in new[]{false,true}){
            Require(EquipmentLists.AllowScene(clients,true,false),"closed world equipment");
            Require(EquipmentLists.AllowScene(clients,false,false)==clients,"guest equipment opt-out");
            Require(EquipmentLists.AllowScene(clients,false,true)==clients,"guest open server");
            Require(EquipmentLists.AllowScene(clients,true,true)==clients,"host equipment opt-out");
        }
        foreach(int opened in new[]{int.MinValue,-1,0,1,23,int.MaxValue})
        foreach(int closed in new[]{int.MinValue,-1,0,1,23,int.MaxValue})
        for(int state=0;state<8;state++){
            bool enabled=(state&1)!=0,hooked=(state&2)!=0,review=(state&4)!=0;
            Require(EquipmentLists.CanReuse(enabled,hooked,review,opened,closed)==(state==3 && opened==closed),
                    "only re-use while still installed with no pending owner check");
        }
        EquipmentLists.NeedsReview=false;
        SummonInput.NeedsReview=false;
        EquipmentLists.Clear();
        SummonInput.Clear();
        Require(EquipmentLists.NeedsReview && SummonInput.NeedsReview &&
                !EquipmentLists.Enabled && !SummonInput.Enabled,"restart reviews");
        var random=new System.Random(9402);
        var known=new object[32];
        for(int i=1;i<known.Length;++i)known[i]=new string('e',3);
        for(int n=0;n<=520;n++){
            var members=new List<object>(n);
            for(int i=0;i<n;i++)members.Add(known[random.Next(32)]);
            var refs=members.ToArray();
            Require(EquipmentLists.Equal(members,refs),"same references");
            Require(!EquipmentLists.Equal(members,null),"missing output");
            Require(!EquipmentLists.Equal(members,new object[n+1]),"new member");
            if(n==0)continue;
            for(int i=0;i<8;++i){
                int position=random.Next(n);
                refs[position]=new string('e',3);
                Require(!EquipmentLists.Equal(members,refs),"equal name is not same object");
                refs[position]=members[position];
                int other=random.Next(n);
                refs[position]=members[other];refs[other]=members[position];
                Require(EquipmentLists.Equal(members,refs)==ReferenceEquals(members[other],members[position]),"ordered match");
                refs[position]=members[position];refs[other]=members[other];
            }
        }
    }
    delegate double Handler(object character,double speed);
    static void PackChecks()
    {
        var log="";
        Handler a=(c,x)=>{log+="a";return x*1.217;};
        Handler b=(c,x)=>{log+="b";return x-.03;};
        foreach(var array in new[]{new Handler[0],new[]{a},new[]{a,b,a},new[]{a+b,b}})
        foreach(double seed in new[]{0.0,-1.0,1.037,1234.5,double.NaN}){
            log="";
            var expect=array.Aggregate(seed,(v,h)=>h(null,v));
            string trace=log;log="";
            var actual=PackWork.Fold(array,seed,(object)null);
            Require(log==trace && actual.Equals(expect),"handler order and value");
        }
        foreach(var name in new string[]{null,"","Chest","Shoulder","left","Left",new string('x',100)}.Concat(Enumerable.Range(1,60).Select(i=>i.ToString())))
        foreach(var suffix in new string[]{null,"","HTD","MaxLevelHTD","LevelHTD","Variant","MaxVariantHTD","VariantHTD","unrecognized"}){
            for(int i=0;i<2;i++){
                Require(PackWork.Join(name,suffix)==string.Concat(name,suffix).GetStableHashCode(),"slot key exact");
                Require(PackWork.Variant(name,"Variant",suffix)==string.Concat(name,"Variant",suffix).GetStableHashCode(),"variant exact");
            }
        }
        Require(PackWork.KeyHits>0,"slot reuse");
        for(int kind=0;kind<3;++kind)for(int state=0;state<32;++state){
            bool press=(state&1)!=0,held=(state&2)!=0,up=(state&4)!=0,consuming=(state&8)!=0,release=(state&16)!=0;
            bool inspect=(kind==0 && press) || consuming || release;
            int Original(bool h,bool u)=>inspect?1+(h?2:0)+(u?4:0):0;
            Require(Original(held,up)==Original(inspect && held,inspect && up),"idle shortcut gate");
        }
        Require(!InputNames.DeferIdleReads(new List<CodeInstruction>()),"foreign key gate");
        const string epic="randyknapp.mods.epicloot";
        Require(Plugin.PackBuild(epic,"0.16.3","0.16.3","old","Handlers")=="old","prior animation module");
        Require(Plugin.PackBuild(epic,"0.16.4","0.16.3","old","Handlers")=="b26549c0-7263-4a94-8f6f-46f42be22440","reviewed animation module");
        foreach(string id in new[]{epic,"other"})
        foreach(string version in new[]{"0.16.4","0.16.5","0.16.4.1"})
        foreach(string helper in new[]{"Handlers","Horse"}){
            if(id==epic && version=="0.16.4" && helper=="Handlers")continue;
            bool blocked=false;
            try{Plugin.PackBuild(id,version,"0.16.3","old",helper);}
            catch(NotSupportedException){blocked=true;}
            Require(blocked,"changed plugin must fall back");
        }
        Require(Plugin.ShortcutBuild("odinplus.TeleportBoats","0.1.8","0.1.8","old")=="old","prior shortcut");
        Require(Plugin.ShortcutBuild("odinplus.TeleportBoats","0.1.9","0.1.8","old").StartsWith("519694"),"boat");
        Require(Plugin.ShortcutBuild("odinplus.TeleportCarts","0.3.1","0.3.0","old").StartsWith("ff377c"),"cart");
        try{Plugin.ShortcutBuild("odinplus.TeleportBoats","0.3.1","0.1.8","old");throw new Exception("accepted unknown build");}
        catch(NotSupportedException){}
        System.Console.WriteLine("Pack checks passed");
    }
    // Resolve the user's local references in place, before the JIT needs game types.
    static void Main(string[] locations)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, args) => {
            var name = new AssemblyName(args.Name).Name + ".dll";
            foreach (var dir in locations) {
                var file = System.IO.Path.Combine(dir, name);
                if (System.IO.File.Exists(file)) return Assembly.LoadFrom(file);
            }
            return null;
        };
        Run();
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Run()
    {
        PackGuardTests.Run();
        HookLayoutTests();
        WorkerSettingsTests();
        for(int cores=1;cores<=32;cores++)
        for(int current=0;current<=16;current++)
        for(int maximum=0;maximum<=16;maximum++){
            int n=SoloWorkers.Plan(cores,current,maximum,false);
            Require(n==0 || (cores==8 && n>=1 && n<current && current==maximum && maximum<=cores),"safe worker count");
            Require(SoloWorkers.Plan(cores,current,maximum,true)==0,"explicit workers retained");
        }
        Require(SoloWorkers.Plan(8,7,7,false)==4,"eight logical processors");
        Require(SoloWorkers.Plan(8,7,7,false,true)==3,"reserved worker");
        Require(SoloWorkers.Plan(8,7,7,true,true)==0 && SoloWorkers.Plan(8,5,7,false,true)==0 &&
                SoloWorkers.Plan(12,7,7,false,true)==0,"respect native overrides and unknown hardware");
        for(int count=-1;count<40;count++)
            for(int nesting=0;nesting<4;nesting++)
                foreach(bool main in new[]{true,false})
                    Require(ContactBuffer.Eligible(count,nesting,main)==
                        (count>=1 && count<=16 && nesting==1 && main),"exact contact buffer bounds");
        foreach(System.Threading.ThreadPriority value in Enum.GetValues(typeof(System.Threading.ThreadPriority)))
        for(int priority=-2;priority<=2;priority++){
            Require(!SoloWorkers.CanRaise(priority,value,false),"no priority change when unfocused");
            Require(SoloWorkers.CanRaise(priority,value,true)==(priority==0 &&
                value==System.Threading.ThreadPriority.Normal),"existing thread setting");
        }
        try{PackChecks();}catch(Exception e){
            for(;e!=null;e=e.InnerException)System.Console.WriteLine(e.GetType().Name+" "+e.Message);
            throw;
        }
        EquipmentChecks();
        ZoneChecks();CollisionChecks();BasisChecks();
        Exercise();Geometry();
        var th=new Thread(()=>{Exercise();Geometry();});th.Start();th.Join();
        for(int n=0;n<=5;n++)VerifySites(n);
        Require(RoomReturn.Fits(23,16000,2000),"last room fits");
        Require(!RoomReturn.Fits(24,0,1) && !RoomReturn.Fits(0,1,18000) && !RoomReturn.Fits(-1,0,1) &&
            !RoomReturn.Fits(0,0,0) && !RoomReturn.Fits(0,0,int.MaxValue),"room limits");
        Require(RoomReturn.Fresh(1,2,15,26) && !RoomReturn.Fresh(1,1,15,26) &&
            !RoomReturn.Fresh(1,2,26,26) && !RoomReturn.Fresh(1,2,13,26) &&
            !RoomReturn.Fresh(1,2,float.NaN,26),"stale, clock and same-frame guard");
        Require(Wave.Limit(100,100,64,true,true)==56,"remote burst");
        float[] edges={float.NaN,float.NegativeInfinity,-float.MaxValue,-1,-0f,0f,1,float.MaxValue,float.PositiveInfinity};
        for(int i=0;i<4;i++)for(int j=0;j<4;j++)foreach(float l in edges)foreach(float r in edges){
            int expected=i!=j ? Math.Sign(j.CompareTo(i)) : l>r ? 1 : l<r ? -1 : 0;
            Require(Wave.Priority(i,j,l,r)==expected,"scene object comparison");
        }
        Require(Wave.Limit(100,100,63,true,true)==100 && Wave.Limit(100,100,5001,true,true)==100 &&
           Wave.Limit(101,100,99,true,true)==101 && Wave.Limit(10,10,98,true,true)==10 &&
           Wave.Limit(100,100,64,false,true)==100 && Wave.Limit(100,100,64,true,false)==100,"guarded rate");
        Require(Wave.Far(9216f) && !Wave.Far(9215.9f) && !Wave.Far(float.NaN) && !Wave.Far(float.PositiveInfinity),"distance guard");
        var itemA=new object();var itemB=new object();var itemC=new object();
        var entries=new List<object>{null,itemA,itemB,itemC,itemA,null};
        Require(OrderedRemoval.First(entries,itemA)==1 && OrderedRemoval.First(entries,itemC)==3 &&
             OrderedRemoval.First(entries,new object())==-1 && OrderedRemoval.First(entries,null)==0,"first identical object");
        var orderRng=new System.Random(144);
        for(int n=0;n<400;n++){
            var model=Enumerable.Range(0,n).Select(j=>new object()).ToList();
            var actual=new List<object>(model);
            var target=n>0?model[orderRng.Next(n)]:new object();
            int hit=OrderedRemoval.First(actual,target);
            if(hit>=0)actual.RemoveAt(hit);
            Require((hit>=0)==model.Remove(target) && actual.SequenceEqual(model),"stable ordered removal");
        }
        for(int i=0;i<=18000;i++){
            int end=RoomReturn.DrainEnd(i);
            Require(end>=0 && end<=i && (i==0 || i-end>0) && i-end<=4,"expiry batch");
        }
        foreach(int slice in new[]{3,5,13})foreach(int max in new[]{64,72,96})
        for(int k=0;k<=100;k++){
            Require(Wave.Due(k,max,slice*10000,10000000,slice)==(k>=3&&k<max),"work cap at budget");
            Require(!Wave.Due(k,max,slice*10000-1,10000000,slice),"full time before budget");
            Require(!Wave.Due(k,max,0,0,slice) && !Wave.Due(k,max,-1,10000000,slice),"clock fallback");
        }
        Require(Wave.Allowance(true,true,false)==1 && Wave.Allowance(true,false,true)==2 &&
            Wave.Allowance(false,true,false)==3 && Wave.Allowance(false,false,true)==5,"boundary budgets");
        Require(Wave.Allowance(false,false,false)==13 && Wave.Allowance(true,false,false)==13 &&
            Wave.Allowance(true,true,true)==1,"normal budget and priority");
        NavigationChecks();
        for(int key=-32;key<612;key++){
            foreach(bool pressed in new[]{false,true}){
                var value=(KeyCode)key;
                int reads=0;
                bool idle=SummonInput.Idle(value,k=>{
                    Require(k==value,"read the current binding");reads++;return pressed;
                });
                bool canRead=key>0 && key<330;
                Require(reads==(canRead?1:0),"idle input reads");
                Require(idle==(key==0 || (canRead && !pressed)),"unsupported keys or press stay original");
                // On any real key edge the original logic must still decide
                // modifiers and whether player control or ownership permits it.
                for(int flags=0;flags<16;flags++){
                    bool original=key!=0 && pressed && (flags&15)==15;
                    bool after=!idle && original;
                    Require(original==after,"same unsummon condition");
                }
            }
        }
        int changedKey=0;
        foreach(var key in new[]{KeyCode.F,KeyCode.J,KeyCode.F,KeyCode.Mouse0,KeyCode.None}){
            bool idle=SummonInput.Idle(key,k=>{++changedKey;return k==KeyCode.F;});
            Require(idle==(key!=KeyCode.F),"live binding change");
        }
        Require(changedKey==4,"no input call on empty binding");
        SharedShortcutTests();
        foreach(KeyCode key in Enum.GetValues(typeof(KeyCode)))
        {
            var shortcut=key==KeyCode.None ? default(BepInEx.Configuration.KeyboardShortcut) :
                new BepInEx.Configuration.KeyboardShortcut(key,key==KeyCode.B?KeyCode.C:KeyCode.B);
            var result=default(BepInEx.Configuration.KeyboardShortcut);
            bool original=OathforgePerformance.Plugin.Legacy(shortcut,ref result);
            Require(original==(shortcut.MainKey==KeyCode.LeftShift),"legacy fallback");
            if(!original)Require(result.MainKey==shortcut.MainKey &&
                result.Modifiers.SequenceEqual(shortcut.Modifiers),"binding preserved");
        }
        System.Console.WriteLine(checks+" checks passed. Inputs, terrain, navigation and fallback.");
    }
}
