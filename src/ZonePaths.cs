using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace OathforgePerformance
{
    internal static class ZonePaths
    {
        internal static bool Enabled, Installed, AxesInstalled;
        internal static long AxisHits, ColorHits, Samples, Unsupported;
        [ThreadStatic] private static TileData data;
        [ThreadStatic] private static bool collectAxis, collectColor;
        [ThreadStatic] private static TileData.Key pending;
        private static Func<BiomeSector,Color32> resolve;
        private static MethodInfo[] paintDependencies;
        private static MethodInfo vertex;
        private static readonly Type Map=typeof(Heightmap);
        private static TileData Data=>data??(data=new TileData());

        // Only this one installed postfix is known to read the current season
        // and a static palette. Always invoke the live sector resolution for
        // all four corners. Fall through for any other callback or build.
        const string SeasonModule="d36925aa-6665-489d-8477-a7bf469ab3f5";
        static readonly Guid seasonBuild=new Guid(SeasonModule);
        internal static bool Seasonal,ColorsEnabled=true;
        internal static bool SinglePostfix(Patches info) =>
            info!=null && info.Postfixes.Count==1 && info.Prefixes.Count==0 && info.Transpilers.Count==0 &&
            info.Finalizers.Count==0 && info.ILManipulators.Count==0;
        static bool KnownPalette(MethodInfo biome)
        {
            var patches=Harmony.GetPatchInfo(biome);
            if(patches==null || patches.Owners.Count==0)return true;
            if(!SinglePostfix(patches))return false;
            var post=patches.Postfixes[0].PatchMethod;
            if(post==null || post.Name!="Postfix" || post.Module.ModuleVersionId!=seasonBuild ||
               post.DeclaringType?.FullName!="Seasonality.TerrainController+Heightmap_GetBiomeColor_Patch" ||
               Patched(post))return false;
            var time=post.Module.GetType("Seasonality.SeasonTime");
            var read=time==null?null:AccessTools.DeclaredMethod(time,"GetCurrentSeason",Type.EmptyTypes);
            if(read==null || read.Module.ModuleVersionId!=seasonBuild || Patched(read))return false;
            Seasonal=true;
            return true;
        }
        static bool CompatibleColors()
        {
            for(int i=0;i<paintDependencies.Length;i++){
                var dep=paintDependencies[i];
                if(dep==null || (i==2 ? !KnownPalette(dep) : Patched(dep)))return false;
            }
            return true;
        }

        internal static void PreparePaint()
        {
            var sector=AccessTools.DeclaredMethod(Map,"GetBiomeColor",new[]{typeof(BiomeSector)});
            paintDependencies=new[]{
                sector,
                AccessTools.DeclaredMethod(Map,"GetBiomeColor",new[]{typeof(float),typeof(float)}),
                AccessTools.DeclaredMethod(Map,"GetBiomeColor",new[]{typeof(Heightmap.Biome)}),
                AccessTools.DeclaredMethod(typeof(DUtils),"SmoothStep",new[]{typeof(float),typeof(float),typeof(float)}),
                AccessTools.DeclaredMethod(typeof(Color32),"Lerp",new[]{typeof(Color32),typeof(Color32),typeof(float)}),
                AccessTools.DeclaredMethod(typeof(Color32),"op_Implicit",new[]{typeof(Color)}),
                AccessTools.DeclaredMethod(typeof(Color32),"op_Implicit",new[]{typeof(Color32)})
            };
            if(!CompatibleColors())
                throw new NotSupportedException("terrain inputs have changed");
            resolve=(Func<BiomeSector,Color32>)Delegate.CreateDelegate(typeof(Func<BiomeSector,Color32>),sector);
        }
        private static bool Patched(MethodInfo method)=>Harmony.GetPatchInfo(method)?.Owners.Count>0;

        private static bool BeginAxes(List<Vector3> output,List<float> heights,float step,int side,
                                        ref float high,ref float low)
        {
            collectAxis=false;
            if(!Enabled || side!=TileData.Side || Patched(vertex))return false;
            if(Data.FillVertices(output,heights,step,ref high,ref low)){++AxisHits;return true;}
            collectAxis=true;
            return false;
        }
        private static void EndAxes(List<Vector3> output,float step)
        {
            if(!collectAxis)return;
            collectAxis=false;
            Data.CaptureAxes(output,step);
        }
        private static bool BeginColors(int side,bool distant,BiomeSector[] corners,List<Vector2> uv,List<Color32> colors)
        {
            collectColor=false;
            if(!Enabled || !ColorsEnabled || distant || side!=TileData.Side || corners==null || corners.Length!=4 || resolve==null)return false;
            try
            {
                if(!CompatibleColors()){++Unsupported;return false;}
                for(int i=0;i<4;i++)if(ReferenceEquals(corners[i],null))return false;
                // The uniform branch in the game uses reference identity. Preserve it even
                // if four distinct sectors happen to resolve to identical palette entries.
                pending=new TileData.Key{
                    A=TileData.Key.Pack(resolve(corners[0])), B=TileData.Key.Pack(resolve(corners[1])),
                    C=TileData.Key.Pack(resolve(corners[2])), D=TileData.Key.Pack(resolve(corners[3])),
                    Uniform=ReferenceEquals(corners[0],corners[1]) && ReferenceEquals(corners[0],corners[2]) &&
                            ReferenceEquals(corners[0],corners[3])};
            }
            catch(Exception){++Unsupported;return false;}
            if(Data.Fill(pending,uv,colors)){++ColorHits;return true;}
            collectColor=true;
            return false;
        }
        private static void EndColors(List<Vector2> uv,List<Color32> colors)
        {
            if(!collectColor)return;
            collectColor=false;
            Data.Learn(pending,uv,colors);
            ++Samples;
        }
        private static CodeInstruction Method(string name)=>
            new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(ZonePaths),name));
        private static CodeInstruction Field(string name)=>
            new CodeInstruction(OpCodes.Ldfld,AccessTools.DeclaredField(Map,name));
        private static CodeInstruction Buffer(string name)=>
            new CodeInstruction(OpCodes.Ldsfld,AccessTools.DeclaredField(Map,name));

        // Applied after the existing triangle optimization, which only edits a later loop.
        internal static void InsertAxes(List<CodeInstruction> body,ILGenerator generator)
        {
            AxesInstalled=false;
            vertex=AccessTools.DeclaredMethod(Map,"CalcVertex",new[]{typeof(int),typeof(int)});
            if(vertex==null || Patched(vertex) || !body[32].Calls(vertex) ||
               body[65].opcode!=OpCodes.Ldarg_0 || body[23].opcode!=OpCodes.Ldc_I4_0 ||
               !body[22].Calls(typeof(List<Vector3>).GetMethod("Clear")) ||
               !Equals(body[21].operand,AccessTools.Field(Map,"s_tempVertices")))return;
            var end=generator.DefineLabel();
            body[65].labels.Add(end);
            body.InsertRange(65,new[]{Buffer("s_tempVertices"),new CodeInstruction(OpCodes.Ldarg_0),
                Field("m_scale"),Method(nameof(EndAxes))});
            body.InsertRange(23,new[]{Buffer("s_tempVertices"),new CodeInstruction(OpCodes.Ldarg_0),
                Field("m_heights"),new CodeInstruction(OpCodes.Ldarg_0),Field("m_scale"),
                new CodeInstruction(OpCodes.Ldloc_0),new CodeInstruction(OpCodes.Ldloca_S,(byte)1),
                new CodeInstruction(OpCodes.Ldloca_S,(byte)2),Method(nameof(BeginAxes)),new CodeInstruction(OpCodes.Brtrue,end)});
            AxesInstalled=true;
        }
        internal static IEnumerable<CodeInstruction> Paint(IEnumerable<CodeInstruction> instructions,ILGenerator generator)
        {
            Installed=false;
            var body=new List<CodeInstruction>(instructions);
            if(body.Count!=206 || body[54].opcode!=OpCodes.Ldc_I4_0 ||
               !body[53].Calls(typeof(List<Color32>).GetMethod("Clear")) ||
               !Equals(body[48].operand,AccessTools.Field(Map,"s_tempUVs")) ||
               !Equals(body[52].operand,AccessTools.Field(Map,"s_tempColors")) ||
               !body[66].Calls(paintDependencies[3]) || !body[80].Calls(paintDependencies[3]) ||
               !body[142].Calls(paintDependencies[5]) || !body[141].Calls(paintDependencies[1]) || body[158].opcode!=OpCodes.Ldarg_0 ||
               body[157].opcode!=OpCodes.Blt)return body;
            var end=generator.DefineLabel();
            SurfaceBasis.Rewrite(body);
            body[158].labels.Add(end);
            body.InsertRange(158,new[]{Buffer("s_tempUVs"),Buffer("s_tempColors"),Method(nameof(EndColors))});
            body.InsertRange(54,new[]{new CodeInstruction(OpCodes.Ldloc_1),
                new CodeInstruction(OpCodes.Ldarg_0),Field("m_isDistantLod"),
                new CodeInstruction(OpCodes.Ldarg_0),Field("m_cornerBiomes"),
                Buffer("s_tempUVs"),Buffer("s_tempColors"),Method(nameof(BeginColors)),
                new CodeInstruction(OpCodes.Brtrue,end)});
            Installed=true;
            return body;
        }
        internal static void Reset(){Enabled=false;data=null;collectColor=collectAxis=false;}
    }
}
