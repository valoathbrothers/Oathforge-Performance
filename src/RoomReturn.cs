using System;
using System.Collections.Generic;
using SoftReferenceableAssets;
using UnityEngine;
using Object=UnityEngine.Object;

namespace OathforgePerformance
{
    // Experimental and solo-only. An eligible room has no active actor, renderer,
    // collider, network view or sound. The only gameplay leaves are destroyed
    // normally and instantiated fresh. No prefab is edited and no ZDO is retained
    // in a parked entry. A held room keeps its original asset reference.
    internal static class RoomReturn
    {
        internal static bool Installed,Enabled,Hook;
        internal static int SeenBeforePlayer,FirstParks,FirstReturns;
        internal static long Parked,Reused,Expired,Rejected,Errors,Mismatch,Variants;
        internal static int Waiting=>parked.Count;
        internal static string Reason="none";
        static readonly HashSet<string> reasons=new HashSet<string>();
        internal static string Detail=>string.Join(",",reasons);
        const int Cap=24,Limit=18000;
        const float Life=12f;
        static int total;
        [ThreadStatic] static ZNetScene updating;
        static readonly List<Entry> active=new List<Entry>();
        static readonly List<Entry> parked=new List<Entry>();
        static readonly List<Component> components=new List<Component>();
        static readonly List<MonoBehaviour> scripts=new List<MonoBehaviour>();
        static readonly List<RandomSpawn> rolls=new List<RandomSpawn>();
        static readonly List<TerrainModifier> edits=new List<TerrainModifier>();
        static readonly List<Transform> nodes=new List<Transform>();
        static readonly List<Component> leafComponents=new List<Component>();
        struct Leaf { public int Index; public Transform Original; public string Name; }
        sealed class Entry
        {
            internal GameObject Copy,Source;
            internal ZNetView Owner;
            internal ZDO Data;
            internal bool AtSpawn;
            internal bool WasEnabled,SourceEnabled;
            internal Vector3 Position,Local,Scale,ParentPosition;
            internal Quaternion Rotation,LocalRotation,ParentRotation;
            internal int Count,Children,Frame;
            internal float Until;
            internal List<ZNetView> Unloading;
            internal Leaf[] Leaves;
            internal byte[] Rolls;
            internal Transform Holder;
            internal int World;
        }

        internal static bool Fits(int count,int nodes,int added)=>
            count>=0 && count<Cap && nodes>=0 && added>0 && added<=Limit && nodes<=Limit-added;
        internal static bool Fresh(int first,int frame,float now,float until)=>
            frame>first && now<until && now>=until-Life;
        static bool LocalSession()=>ZNet.instance && !ZNet.IsOpenServer() && ZNet.instance.IsServer();
        static bool Solo()=>LocalSession() && Player.m_localPlayer;
        static bool Reject(string why){++Rejected; Reason=why;if(reasons.Count<24)reasons.Add(why); return false;}
        static bool SafeLeaf(Transform tr)
        {
            if(!tr || tr.childCount!=0 || !tr.gameObject.activeSelf)return false;
            tr.GetComponents<Component>(leafComponents);
            if(leafComponents.Count<2 || leafComponents.Count>3 || !(leafComponents[1] is TerrainModifier))return false;
            if(leafComponents.Count==2)return true;
            return leafComponents[2] is RandomSpawn roll && !roll.m_OffObject;
        }
        static byte State(RandomSpawn item)
        {
            if(!item)return 255;
            return (byte)((item.gameObject.activeSelf?1:0)+(item.m_OffObject?(item.m_OffObject.activeSelf?6:2):0));
        }

        static bool Inspect(Entry e)
        {
            var root=e.Copy.transform;
            var src=e.Source.transform;
            var room=e.Copy.GetComponent<Room>();
            var sourceRoom=e.Source.GetComponent<Room>();
            if(!room || !sourceRoom)return Reject("no-room");
            if(room.m_musicPrefab || sourceRoom.m_musicPrefab)return Reject("music");
            if(room.enabled!=e.WasEnabled || sourceRoom.enabled!=e.SourceEnabled || room.enabled!=sourceRoom.enabled)
                return Reject("state-"+e.WasEnabled+"-"+room.enabled+"-"+e.SourceEnabled+"-"+sourceRoom.enabled);
            if(!e.Copy.activeInHierarchy)return Reject("inactive-root");
            if(src.childCount!=root.childCount)return Reject("different-children");
            if(!e.Copy.GetComponent<ReferenceHolder>())return Reject("no-holder");
            root.GetComponentsInChildren<Component>(false,components);
            foreach(var c in components){
                if(!c)return Reject("missing");
                if(c is Transform || c is RandomSpawn || c is TerrainModifier)continue;
                if((c==room || c is ReferenceHolder) && c.transform==root)continue;
                return Reject(c.GetType().Name);
            }
            root.GetComponentsInChildren<Transform>(true,nodes);
            if(!Fits(parked.Count,total,nodes.Count))return Reject("limit");
            root.GetComponentsInChildren<MonoBehaviour>(true,scripts);
            foreach(var m in scripts){
                if(!m)return Reject("missing-script");
                if(m is ReferenceHolder && m.transform==root)continue;
                var type=m.GetType();
                if(type.Assembly!=typeof(Room).Assembly && type.FullName!="SimpleMeshCombine")return Reject(type.FullName);
                if(m is ZNetView view && (view.didAwake || view.GetZDO()!=null))return Reject("view");
                if(m.didAwake && !m.gameObject.activeInHierarchy)return Reject("prior-"+type.Name);
            }
            root.GetComponentsInChildren<TerrainModifier>(false,edits);
            var leaves=new Leaf[edits.Count];
            int k=0;
            foreach(var edit in edits){
                var tr=edit.transform;
                if(tr.parent!=root || !SafeLeaf(tr))return Reject("nested-terrain");
                int id=tr.GetSiblingIndex();
                var original=src.GetChild(id);
                if(!SafeLeaf(original) || !tr.localPosition.Equals(original.localPosition) ||
                   !tr.localRotation.Equals(original.localRotation) || !tr.localScale.Equals(original.localScale))
                    return Reject("changed-leaf");
                foreach(var m in scripts)
                    if(m is RandomSpawn r && r.m_OffObject==tr.gameObject)return Reject("linked-terrain");
                leaves[k++]=new Leaf{Index=id,Original=original,Name=tr.gameObject.name};
            }
            if(e.Copy.GetComponentInChildren<RandomObject>(true))return Reject("random-object");
            root.GetComponentsInChildren<RandomSpawn>(true,rolls);
            e.Rolls=new byte[rolls.Count];
            for(int i=0;i<rolls.Count;i++)e.Rolls[i]=State(rolls[i]);
            e.Children=root.childCount;
            e.Leaves=leaves;
            e.Count=nodes.Count;
            e.Local=root.localPosition;
            e.LocalRotation=root.localRotation;
            e.Scale=root.localScale;
            return true;
        }

        static bool SameVariant(Entry e)
        {
            if(!e.Source || !e.Copy || !e.Holder || e.Copy.activeSelf ||
               e.Copy.transform.parent!=e.Holder || e.Source.transform.childCount!=e.Children ||
               e.Copy.transform.childCount!=e.Children-e.Leaves.Length || !e.Copy.GetComponent<ReferenceHolder>())return false;
            foreach(var leaf in e.Leaves){
                if(!leaf.Original || e.Source.transform.GetChild(leaf.Index)!=leaf.Original ||
                   !SafeLeaf(leaf.Original))return false;
            }
            // Stock PlaceRoom has already rolled the source variant and disabled
            // network templates. Reject discrepancies, including inactive choices.
            e.Source.GetComponentsInChildren<RandomSpawn>(true,rolls);
            if(rolls.Count!=e.Rolls.Length)return false;
            for(int i=0;i<rolls.Count;i++)if(!rolls[i] || State(rolls[i])!=e.Rolls[i])return false;
            ++Variants;
            return true;
        }

        static void Forget(int i)
        {
            var e=parked[i];
            parked.RemoveAt(i);
            total-=e.Count;
            if(e.Holder)Object.Destroy(e.Holder.gameObject);
            ++Expired;
        }

        static void Park(Entry e)
        {
            var root=e.Copy.transform;
            var owner=root.parent;
            if(!owner || !owner.lossyScale.Equals(Vector3.one) || !Inspect(e))return;
            var hold=new GameObject("Oathforge inert room");
            hold.SetActive(false);
            e.Holder=hold.transform;
            e.ParentPosition=owner.position;
            e.ParentRotation=owner.rotation;
            e.Holder.SetPositionAndRotation(e.ParentPosition,e.ParentRotation);
            if(hold.scene!=e.Copy.scene){Object.Destroy(hold);Reject("scene");return;}
            e.Frame=Time.frameCount;
            e.Until=Time.realtimeSinceStartup+Life;
            e.Owner=null;e.Data=null;
            parked.Add(e);
            total+=e.Count;
            root.SetParent(e.Holder,false);
            if(root.parent!=e.Holder){Forget(parked.Count-1);return;}
            e.Copy.SetActive(false);
            foreach(var leaf in e.Leaves)Object.Destroy(root.GetChild(leaf.Index).gameObject);
            if(e.AtSpawn)++FirstParks;
            ++Parked;
        }

        static GameObject Take(GameObject asset,Vector3 pos,Quaternion rot,Transform parent,ZNetView owner)
        {
            for(int i=parked.Count-1;i>=0;i--){
                var e=parked[i];
                if(e.Unloading!=null || e.Source!=asset || !e.Position.Equals(pos) || !e.Rotation.Equals(rot))continue;
                if(!Fresh(e.Frame,Time.frameCount,Time.realtimeSinceStartup,e.Until) ||
                   !parent.position.Equals(e.ParentPosition) || !parent.rotation.Equals(e.ParentRotation) ||
                   !parent.lossyScale.Equals(Vector3.one) || e.World!=parent.gameObject.scene.handle ||
                   !SameVariant(e)){++Mismatch;Forget(i);return null;}
                var root=e.Copy.transform;
                foreach(var leaf in e.Leaves){
                    var child=Object.Instantiate(leaf.Original,root,false);
                    child.gameObject.name=leaf.Name;
                    child.SetSiblingIndex(leaf.Index);
                }
                root.SetParent(parent,false);
                root.localPosition=e.Local; root.localRotation=e.LocalRotation; root.localScale=e.Scale;
                if(root.parent!=parent || root.childCount!=e.Children){
                    ++Mismatch;Object.Destroy(e.Copy);Forget(i);return null;
                }
                total-=e.Count;
                parked.RemoveAt(i);
                Object.Destroy(e.Holder.gameObject);
                e.Holder=null;e.Leaves=null;e.Rolls=null;
                e.Owner=owner;e.Data=owner.GetZDO();
                active.Add(e);
                e.Copy.SetActive(true);
                if(e.AtSpawn){++FirstReturns;e.AtSpawn=false;}
                ++Reused;
                return e.Copy;
            }
            return null;
        }

        internal static GameObject Place(SoftReference<GameObject> prefab,Vector3 pos,Quaternion rot,Transform parent,
                                         RoomConnection connection,ZoneSystem.SpawnMode mode)
        {
            ZNetView view=null;
            GameObject asset=null;
            // Record the original client placements in a closed world even
            // before the player is present. No reuse or cleanup is permitted
            // until the fully loaded player leaves the zone in solo mode.
            bool first=false;
            if(Installed && Enabled && mode==ZoneSystem.SpawnMode.Client && !connection && parent && LocalSession()){
                first=!Player.m_localPlayer;
                try{
                    view=parent.GetComponent<ZNetView>();
                    asset=prefab.Asset;
                    if(!first && view && view.GetZDO()!=null && asset){
                        var copy=Take(asset,pos,rot,parent,view);
                        if(copy)return copy;
                    }
                }catch(Exception ex){Fail(ex);}
                finally{rolls.Clear();leafComponents.Clear();}
            }
            var original=SoftReferenceUtility.Instantiate(prefab,pos,rot,parent);
            if(Enabled && asset && view && original && view.GetZDO()!=null && active.Count<128){
                try{
                    var copyRoom=original.GetComponent<Room>();
                    var sourceRoom=asset.GetComponent<Room>();
                    if(copyRoom && sourceRoom){
                        if(first)++SeenBeforePlayer;
                        active.Add(new Entry{AtSpawn=first,Copy=original,Source=asset,Owner=view,Data=view.GetZDO(),
                        WasEnabled=copyRoom.enabled,SourceEnabled=sourceRoom.enabled,
                        Position=pos,Rotation=rot,World=parent.gameObject.scene.handle});
                    }
                }catch(Exception ex){Fail(ex);}
            }
            return original;
        }

        // Restrict the reset callback to the scene update. Resets during logout,
        // destruction outside streaming, or a mod retaining its vehicle do not qualify.
        internal static void Enter(ZNetScene __instance){updating=Enabled ? __instance : null;}
        internal static void Leave()
        {
            updating=null;
            for(int i=active.Count-1;i>=0;i--){
                var e=active[i];
                if(!Enabled || !e.Owner || !ReferenceEquals(e.Owner.GetZDO(),e.Data))active.RemoveAt(i);
            }
        }
        internal static void OnReset(ZNetView __instance,bool __runOriginal)
        {
            if(!__runOriginal || !Installed || !Enabled || ReferenceEquals(updating,null) || active.Count==0)return;
            try{
                for(int i=active.Count-1;i>=0;i--){
                    var e=active[i];
                    if(!ReferenceEquals(e.Owner,__instance))continue;
                    active.RemoveAt(i);
                    if(!e.Copy || !e.Source || __instance.GetZDO()!=null || !Solo() ||
                       !ReferenceEquals(updating.FindInstance(e.Data),__instance) ||
                       !__instance.gameObject.activeInHierarchy || e.Copy.transform.parent!=__instance.transform)continue;
                    Park(e);
                }
            }catch(Exception ex){Fail(ex);}
            finally{rolls.Clear();components.Clear();scripts.Clear();nodes.Clear();edits.Clear();leafComponents.Clear();}
        }

        static void Fail(Exception ex){++Errors;Enabled=false;Reason=ex.GetType().Name;Debug.LogWarning("Oathforge room fallback "+ex);}
        // At timeout the room has already been outside the active world for
        // twelve seconds. Keep all its never-awake network templates under the
        // inactive holder. Release a few at a time without reparenting them.
        internal static bool Gradual=true;
        internal static int DrainFrames,Drained;
        internal static int DrainEnd(int count)=>count>4 ? count-4 : 0;
        static bool Draining(Entry e)
        {
            if(!Gradual || e.Count<180 || !e.Copy || e.Copy.activeSelf || e.Holder.gameObject.activeInHierarchy)return false;
            var root=e.Copy.transform;
            if(root.parent!=e.Holder)return false;
            if(e.Unloading==null){
                e.Unloading=new List<ZNetView>();
                root.GetComponentsInChildren<ZNetView>(true,e.Unloading);
            }
            int n=e.Unloading.Count;
            if(n==0)return false;
            int end=DrainEnd(n);
            for(int i=n-1;i>=end;--i){
                var view=e.Unloading[i];
                if(!view || view.didAwake || view.GetZDO()!=null)continue;
                var child=view.transform;
                if(child==root || !child.IsChildOf(root) || child.gameObject.activeSelf)continue;
                Object.Destroy(child.gameObject);
                ++Drained;
            }
            e.Unloading.RemoveRange(end,n-end);
            ++DrainFrames;
            return true;
        }
        internal static void Tick()
        {
            if(parked.Count==0)return;
            bool flush=!Enabled || !Solo();
            for(int i=parked.Count-1;i>=0;i--){
                var e=parked[i];
                if(flush || !e.Holder || Time.realtimeSinceStartup>=e.Until){
                    if(!flush && e.Holder){
                        try{if(Draining(e))break;}
                        catch(Exception ex){Fail(ex);flush=true;}
                    }
                    Forget(i); if(!flush)break;
                }
            }
        }
        internal static void Clear(){Enabled=false;active.Clear();Tick();}
    }
}
