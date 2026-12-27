using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace OathforgePerformance
{
    internal static class PackWork
    {
        [ThreadStatic] internal static string Applied;
        internal static long KeyHits,FocusReads,HorseReads,HandlerRuns;
        [ThreadStatic] static Dictionary<string,int?[]> keys;
        [ThreadStatic] static string lastSlot;
        [ThreadStatic] static int?[] lastKeys;

        // The slot is immutable text. Never store the value, equipment or owner.
        internal static int Join(string slot,string suffix)
        {
            int k=suffix=="MaxVariantHTD"?0:suffix=="LevelHTD"?1:suffix=="MaxLevelHTD"?2:
                  suffix=="Variant"?3:suffix=="VariantHTD"?4:-1;
            if(k<0 || string.IsNullOrEmpty(slot) || slot.Length>48)return string.Concat(slot,suffix).GetStableHashCode();
            if(!ReferenceEquals(lastSlot,slot)){
                if(keys==null)keys=new Dictionary<string,int?[]>(StringComparer.Ordinal);
                if(!keys.TryGetValue(slot,out var entry)){
                    if(keys.Count>=32)return string.Concat(slot,suffix).GetStableHashCode();
                    keys.Add(slot,entry=new int?[5]);
                }
                lastSlot=slot;
                lastKeys=entry;
            }
            if(lastKeys[k].HasValue){++KeyHits;return lastKeys[k].Value;}
            int key=string.Concat(slot,suffix).GetStableHashCode();
            lastKeys[k]=key;
            return key;
        }
        internal static int Variant(string slot,string part,string tail)
        {
            if(part=="Variant" && (tail=="" || tail=="HTD"))
                return Join(slot,tail==""?"Variant":"VariantHTD");
            return string.Concat(slot,part,tail).GetStableHashCode();
        }
        static MethodInfo Own(string name)=>AccessTools.DeclaredMethod(typeof(PackWork),name);
        static CodeInstruction Call(string name)=>new CodeInstruction(OpCodes.Call,Own(name));
        internal static IEnumerable<CodeInstruction> SlotKeys(IEnumerable<CodeInstruction> instructions,MethodBase original)
        {
            var b=new List<CodeInstruction>(instructions);
            Applied=null;
            if(!PackGuard.Allow(original,nameof(SlotKeys),b))return b;
            try{return SlotBody((MethodInfo)original,new List<CodeInstruction>(b));}
            catch(Exception){return b;}
        }
        static List<CodeInstruction> SlotBody(MethodInfo method,List<CodeInstruction> b)
        {
            var t=typeof(string);
            var two=t.GetMethod("Concat",new[]{t,t});
            var three=t.GetMethod("Concat",new[]{t,t,t});
            var sites=new List<int>();
            for(int i=0;i<b.Count;i++)if(b[i].Calls(two)||b[i].Calls(three))sites.Add(i);
            if(sites.Count!=4)return b;
            // This game's string overload just converts the name and calls
            // GetInt(int,int). Never bypass a third-party hook on the converter.
            var text=typeof(ZDO).GetMethod("GetInt",new[]{t,typeof(int)});
            var lookup=typeof(ZDO).GetMethod("GetInt",new[]{typeof(int),typeof(int)});
            var convert=typeof(StringExtensionMethods).GetMethod("GetStableHashCode",new[]{t});
            if(text==null || lookup==null || convert==null ||
               text.Module.ModuleVersionId!=new Guid("b3cf4adf-0876-4019-8324-77f50fd4f5af") ||
               convert.Module.ModuleVersionId!=new Guid("a12c5259-df2c-44c7-a06f-8aba1b23683b") ||
               lookup.Module!=text.Module || text.ReturnType!=typeof(int) || lookup.ReturnType!=typeof(int) ||
               convert.ReturnType!=typeof(int) || two==null || three==null ||
               t.Module.ModuleVersionId!=new Guid("b614edc3-7372-4a61-a1d1-a1bf528f0724") ||
               !EpicRecheck.Record(method,nameof(SlotKeys),new MethodBase[]{text,lookup,convert,two,three}))return b;
            for(int j=0;j<4;j++){
                int i=sites[j];
                if(!b[i].Calls(j==0?three:two) || i+2>=b.Count ||
                    !b[i+2].Calls(text))return b;
            }
            var variant=Own(nameof(Variant));var join=Own(nameof(Join));
            if(variant==null || join==null)return b;
            for(int j=0;j<4;j++){
                int site=sites[j];
                b[site]=new CodeInstruction(b[site]){operand=(j==0?variant:join)};
                b[site+2]=new CodeInstruction(b[site+2]){operand=lookup};
            }
            Applied=nameof(SlotKeys);
            return b;
        }

        static void FocusRead(){++FocusReads;}
        static void HorseRead(){++HorseReads;}
        // Only a Unity null check separates the two getter calls. Keep both the
        // null semantics and the selection/name query. Nothing escapes this call.
        static IEnumerable<CodeInstruction> ReadOnce(IEnumerable<CodeInstruction> code,ILGenerator il,bool horse,MethodBase original)
        {
            var b=new List<CodeInstruction>(code);
            Applied=null;
            if(!PackGuard.Allow(original,horse?nameof(Horse):nameof(Focus),b))return b;
            try{return ReadBody(new List<CodeInstruction>(b),il,horse,(MethodInfo)original);}
            catch(Exception){return b;}
        }
        static List<CodeInstruction> ReadBody(List<CodeInstruction> b,ILGenerator il,bool horse,MethodInfo method)
        {
            int first=horse?7:0,second=horse?14:6;
            if(b.Count!=(horse?40:34) || !(b[first].operand is MethodInfo getter) ||
               (b[first].opcode!=OpCodes.Call && b[first].opcode!=OpCodes.Callvirt) ||
               b[first].opcode!=b[second].opcode || b[first+2].opcode!=OpCodes.Call ||
               getter.IsStatic==horse || getter.GetParameters().Length!=0 ||
               (horse && (b[6].opcode!=OpCodes.Ldarg_0 || getter.DeclaringType!=typeof(UnityEngine.Component))) ||
               getter.Name!=(horse?"get_gameObject":"get_current") ||
               getter.DeclaringType.FullName!=(horse?"UnityEngine.Component":"UnityEngine.EventSystems.EventSystem") ||
               !b[second].Calls(getter) || b[first+1].opcode!=OpCodes.Ldnull ||
               !(b[first+2].operand is MethodInfo check) || check.DeclaringType!=typeof(UnityEngine.Object) ||
               check.Name!=(horse?"op_Equality":"op_Inequality") ||
               (horse && (b[13].opcode!=OpCodes.Ldarg_0 || b[14].labels.Count!=0)) ||
               !PackGuard.ReadMethods(getter,check,horse,method))return b;
            var observe=Call(horse?nameof(HorseRead):nameof(FocusRead));
            if(observe.operand==null)return b;
            var value=il.DeclareLocal(getter.ReturnType);
            if(horse)b[13]=new CodeInstruction(b[13]){opcode=OpCodes.Nop,operand=null};
            b[second]=new CodeInstruction(b[second]){opcode=OpCodes.Ldloc,operand=value};
            // Record a use only if the second read was reached. The original
            // Unity null branch can legitimately bypass that read entirely.
            b.Insert(second+1,observe);
            b.InsertRange(first+1,new[]{new CodeInstruction(OpCodes.Dup),new CodeInstruction(OpCodes.Stloc,value)});
            Applied=horse?nameof(Horse):nameof(Focus);
            return b;
        }
        internal static IEnumerable<CodeInstruction> Focus(IEnumerable<CodeInstruction> instructions,ILGenerator il,MethodBase original)=>ReadOnce(instructions,il,false,original);
        internal static IEnumerable<CodeInstruction> Horse(IEnumerable<CodeInstruction> instructions,ILGenerator il,MethodBase original)=>ReadOnce(instructions,il,true,original);

        // A strongly typed open delegate calls the original handler, including
        // multicast delegates. The array, character and accumulator stay local.
        static class Invoker<T,TContext>
        {
            internal static readonly Func<T,TContext,double,double> Run=
                (Func<T,TContext,double,double>)Delegate.CreateDelegate(typeof(Func<T,TContext,double,double>),
                    typeof(T).GetMethod("Invoke"));
        }
        internal static double Fold<T,TContext>(T[] handlers,double speed,TContext character)
        {
            if(handlers==null)throw new ArgumentNullException("source");
            ++HandlerRuns;
            var run=Invoker<T,TContext>.Run;
            for(int i=0;i<handlers.Length;++i)speed=run(handlers[i],character,speed);
            return speed;
        }
        internal static IEnumerable<CodeInstruction> Handlers(IEnumerable<CodeInstruction> instructions,MethodBase original)
        {
            Applied=null;
            var b=new List<CodeInstruction>(instructions);
            try{EpicRecheck.Observe(original,nameof(Handlers));}
            catch(Exception){return b;}
            if(!EpicProof.Allowed(original,b))return b;
            try{return RewriteHandlers((MethodInfo)original,b);}
            catch(Exception){return b;}
        }
        static IEnumerable<CodeInstruction> RewriteHandlers(MethodInfo original,List<CodeInstruction> b)
        {
            if(b.Count!=55 || b[0].opcode!=OpCodes.Newobj || b[4].opcode!=OpCodes.Stfld ||
               !(b[4].operand is FieldInfo field) || field.FieldType!=typeof(Character) ||
               !(b[28].operand is FieldInfo table) || table.Name!="handlers" ||
               b[34].opcode!=OpCodes.Ldelem_Ref || b[35].opcode!=OpCodes.Ldloc_2 ||
               b[36].opcode!=OpCodes.Ldloc_0 || b[37].opcode!=OpCodes.Ldftn ||
               !(b[37].operand is MethodInfo lambda) || lambda.Name!="<wrapper>b__0" ||
               lambda.DeclaringType!=field.DeclaringType || b[38].opcode!=OpCodes.Newobj ||
               !(b[39].operand is MethodInfo sum) || sum.DeclaringType!=typeof(System.Linq.Enumerable) ||
               sum.Name!="Aggregate" || b[40].opcode!=OpCodes.Stloc_3 || Harmony.GetPatchInfo(lambda)?.Owners.Count>0)return b;
            var t=table.FieldType.GetElementType()?.GetElementType();
            if(t==null || t.BaseType!=typeof(MulticastDelegate) || sum.GetGenericArguments()[0]!=t)return b;
            var invoke=t.GetMethod("Invoke",new[]{typeof(Character),typeof(double)});
            if(invoke?.ReturnType!=typeof(double))return b;
            foreach(int i in new[]{0,1,2,3,4,36,37,38,39})if(b[i].labels.Count!=0 || b[i].blocks.Count!=0)return b;
            if(!EpicRecheck.Capture(original,b,invoke))return b;
            // Validate binding before modifying any instructions.
            var bind=typeof(Invoker<,>).MakeGenericType(t,typeof(Character)).GetField("Run",BindingFlags.NonPublic|BindingFlags.Static);
            if(bind.GetValue(null)==null)return b;
            var replacement=typeof(PackWork).GetMethod(nameof(Fold),BindingFlags.Static|BindingFlags.NonPublic)
                .MakeGenericMethod(t,typeof(Character));
            b=new List<CodeInstruction>(b);
            foreach(int i in new[]{0,1,2,3,4,37,38})b[i]=new CodeInstruction(OpCodes.Nop);
            b[36]=new CodeInstruction(OpCodes.Ldarg_0);
            b[39]=new CodeInstruction(OpCodes.Call,replacement);
            Applied=nameof(Handlers);
            return b;
        }
    }
}
