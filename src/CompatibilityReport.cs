using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace OathforgePerformance
{
    // Never grant permission to patch from a name, method signature or version.
    // This reader describes a conflict only after the normal checks refused it.
    internal static class CompatibilityReport
    {
        const string Community="MidnightsFX.ValheimCommunityPatch";
        const string Accessor="ValheimCommunityPatch.Patches.Performance.ZdoReadLookupPatch";
        internal static string Summary(int installed,int skipped)
        {
            string result="Performance setup | active="+installed+" skipped="+skipped+
                ". These counts cover attempted optimizations. In-game use depends on the session.";
            if(skipped!=0)result+=" A skip affects just that optimization. Check the Skipped lines for the reason.";
            return result;
        }
        internal static bool ObservedAccessor(Patches p)
        {
            try{
                if(p==null || p.Transpilers.Count!=1 || p.Prefixes.Count!=0 ||
                   p.Postfixes.Count!=0 || p.Finalizers.Count!=0 || p.ILManipulators.Count!=0)return false;
                var edit=p.Transpilers[0];
                var method=edit?.PatchMethod;
                if(edit?.owner!=Community || method==null || method.DeclaringType?.FullName!=Accessor ||
                   method.Name!="AccessorTranspiler" || !method.IsStatic || method.ContainsGenericParameters ||
                   method.Module.Assembly.GetName().Name!="ValheimCommunityPatch" ||
                   method.ReturnType!=typeof(IEnumerable<CodeInstruction>))return false;
                var args=method.GetParameters();
                return args.Length==2 && args[0].ParameterType==method.ReturnType && args[1].ParameterType==typeof(MethodBase);
            }catch(Exception){return false;}
        }
        // Avoid echoing paths or arbitrary owner strings into support logs.
        internal static string Owner(string guid)
        {
            switch(guid){
                case Community:return "Valheim Community Patch";
                case "zolantris.ValheimRAFT":return "ValheimRAFT";
                case "zolantris.DynamicLocations":return "Dynamic Locations";
                case "RustyMods.Seasonality":return "Seasonality";
                case "com.jotunn.jotunn":return "Jotunn";
                case "Therzie.Warfare":return "Warfare";
                case "Therzie.Monstrum":return "Monstrum";
                case "Raelaziel.OdinHorse":return "OdinHorse";
                case "oathforge.dungeons":return "Oathforge Dungeons";
                case "oathforge.dungeons.local.forest":return "Oathforge Dungeons";
                case "expand_world_data":return "Expand World Data";
                case "ru.ivest.farlands":return "FarLands";
                case "ru.ivest.weatheroverhaul":return "WeatherOverhaul";
                default:return "another plugin";
            }
        }
        internal static string Owners(Patches hooks)
        {
            try{
                if(hooks==null)return "another plugin";
                var names=new SortedSet<string>(StringComparer.Ordinal);
                foreach(var id in hooks.Owners)names.Add(Owner(id));
                return names.Count==0?"another plugin":String.Join(", ",names);
            }catch(Exception){return "another plugin";}
        }
        internal static string Blocked(MethodBase target,Patches hooks)
        {
            return "other patch present on "+target.DeclaringType.Name+"."+target.Name+" ("+Owners(hooks)+")";
        }
    }
}
