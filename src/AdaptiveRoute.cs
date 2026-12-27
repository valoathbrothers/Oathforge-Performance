using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using OathforgeAdaptive;
using UnityEngine;

namespace OathforgePerformance
{
    // The two operations have independent lifetimes. A compatible ship query
    // cannot authorize a prefab migration, a rail scan or another plugin.
    internal sealed class AdaptiveRoute
    {
        const string Raft="zolantris.ValheimRAFT";
        readonly bool trader;
        readonly string key,label;
        string fingerprint;
        MethodInfo approved;
        bool installed;
        long ticks;
        internal AdaptiveRoute(bool trader)
        {
            this.trader=trader;
            key=trader?"trader.daily":"ship.query";
            label=trader?"Traders Extended daily checks":"ValheimRAFT ship queries";
        }
        internal static bool KnownGetter(string helper,System.Version version,Guid module)
            =>helper==nameof(PackWork.Focus) && version==new System.Version(2,0,1) &&
              module==new Guid("e7da2730-8720-47e5-af4e-cf036bb50840");
        internal static string HelperFingerprint(string id,System.Version version,string helper,MethodInfo target)
        {
            var parts=new List<string>{id,version.ToString(),helper,"helper-1"};
            Add(parts,target);
            foreach(var name in target.Module.Assembly.GetReferencedAssemblies())parts.Add(name.FullName);
            return Recovery.Fingerprint(parts.ToArray());
        }
        static void Add(List<string> parts,MethodInfo method)
        {
            if(method==null)throw new NotSupportedException("missing dependency");
            parts.Add(method.Module.ModuleVersionId.ToString("N"));
            parts.Add(method.MetadataToken.ToString("x8"));
            var owners=Harmony.GetPatchInfo(method);
            if(owners==null)return;
            void Include(string kind,IEnumerable<Patch> hooks){
                foreach(var hook in hooks){
                    parts.Add(kind);
                    parts.Add(hook.owner??"");
                    parts.Add(hook.PatchMethod.Module.ModuleVersionId.ToString("N"));
                    parts.Add(hook.PatchMethod.MetadataToken.ToString("x8"));
                    parts.Add(hook.priority.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            Include("pre",owners.Prefixes);
            Include("post",owners.Postfixes);
            Include("edit",owners.Transpilers);
            Include("final",owners.Finalizers);
            Include("il",owners.ILManipulators);
        }
        // Never trust a previous approval. Check actual owners and instructions
        // here and again on the stream presented during the installation.
        bool Inspect()
        {
            var parts=new List<string>{key,"proof-1"};
            Assembly vehicles=null;
            bool adaptive=false;
            if(Chainloader.PluginInfos.TryGetValue(Raft,out var info)){
                var version=info.Metadata.Version;
                parts.Add(version.ToString());
                parts.Add(info.Instance.GetType().Module.ModuleVersionId.ToString("N"));
                vehicles=RaftReview.Live();
                if(vehicles==null)throw new NotSupportedException("incomplete or unreviewed RAFT pair");
                parts.Add(vehicles.ManifestModule.ModuleVersionId.ToString("N"));
                adaptive=version.Major==6 && version.Minor==0 && version.Build>4;
                if(adaptive && !Recovery.Enabled)throw new NotSupportedException("adaptation disabled");
            }
            if(trader){
                var target=TraderScan.Prepare(vehicles,adaptive);
                Add(parts,target);
                Add(parts,AccessTools.DeclaredMethod(typeof(ZDO),"GetPrefab",Type.EmptyTypes));
                Add(parts,AccessTools.DeclaredMethod(typeof(ZDO),"SetPrefab",new[]{typeof(int)}));
                if(vehicles!=null)Add(parts,RaftReview.Resolver(vehicles));
                if(!TraderScan.Supported() || !TraderScan.Match(PatchProcessor.GetOriginalInstructions(target)))
                    throw new NotSupportedException("trader, alias or observer changed");
            }else{
                var target=ShipScratch.Target(vehicles);
                approved=target;
                Add(parts,target);
                var code=PatchProcessor.GetOriginalInstructions(target);
                if(!RaftReview.Query(target,code))throw new NotSupportedException("unverified ship query");
                Add(parts,(MethodInfo)code[16].operand);
                Add(parts,(MethodInfo)code[17].operand);
            }
            if(Recovery.Enabled)fingerprint=Recovery.Fingerprint(parts.ToArray());
            return adaptive;
        }
        internal void Install(Harmony harmony)
        {
            long start=Stopwatch.GetTimestamp();
            try{
                bool adaptive;
                try{adaptive=Inspect();}
                catch{
                    if(Recovery.Enabled)Recovery.Decline(key,label,Recovery.Fingerprint(key,"unsupported"),
                        "incompatible dependency or owner");
                    throw;
                }
                bool tracking=Recovery.Enabled;
                if(tracking && !Recovery.Begin(key,label,fingerprint))
                    throw new NotSupportedException("previous attempt interrupted, declined or storage unavailable");
                if(!tracking && adaptive)throw new NotSupportedException("adaptation unavailable");
                try{
                    if(trader)TraderScan.Install(harmony);
                    else ShipScratch.Install(harmony,approved);
                    installed=true;
                }finally{if(tracking)Recovery.Finish(key,installed);}
            }finally{ticks=Stopwatch.GetTimestamp()-start;}
        }
        internal long ReviewTicks=>ticks;
        internal void Summary()
        {
            if(!installed || !Recovery.Enabled)return;
            Recovery.Record(key,trader?TraderScan.Eligible:ShipScratch.Eligible,trader?TraderScan.Hits:ShipScratch.Hits);
            if(!(trader?TraderScan.Active:ShipScratch.Active))
                Recovery.Decline(key,label,fingerprint,"late change, using original operation");
        }
    }
}
