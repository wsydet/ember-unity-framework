using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Game.HiddenObject
{
    [Serializable] public sealed class HiddenObjectGenerationSlice
    {public int index,atoms;public string stage,maxAtomStage;public double milliseconds,maxAtomMilliseconds;}
    [Serializable] public sealed class HiddenObjectGenerationAtom
    {public int slice;public string stage,phase;public double milliseconds;public long allocatedBytes;public int gen0,gen1,gen2;}
    [Serializable] public sealed class HiddenObjectGenerationStage
    {public string stage;public long atoms;public double milliseconds,maximumAtomMilliseconds;}
    /// <summary>同一计数有界核心，分片只决定何时让帧，不改变随机消费或结果。</summary>
    public sealed class HiddenObjectGenerationJob : IDisposable
    {
        /// <summary>Adaptive整局单调计费访问上限；不表示内存或时间，每个native模型仍有独立预算。</summary>
        public const long AdaptiveWorkBudget=64_000_000;
        private HiddenObjectPlan _candidate;
        private IEnumerator<bool> _steps;
        private readonly Stopwatch _watch=Stopwatch.StartNew();
        private bool _done;
        private readonly int _instanceCount;
        private readonly HiddenObjectDistribution _layout;
        private HiddenObjectAdaptiveBuilder _adaptive;
        private string _captureStage="adaptive/capture/settings";
        private string Stage=>_adaptive?.Stage??_layout?.CurrentStage??_captureStage;
        private readonly HiddenObjectLevel _sourceLevel;
        private readonly string _levelId;
        private readonly bool _isAdaptive;
        private double _captureMilliseconds;
        private long _sliceStartedTicks;
        private int _preparationCallsInSlice;
        private HiddenObjectLayoutLedger _adaptiveLedger;
        internal HiddenObjectLayoutLedger ReportLedger=>_adaptiveLedger;
        internal const long ENTRY_PREFLIGHT_UPPER=4096;
        internal const string ENTRY_PREFLIGHT_PHASE="adaptive/entry-window-preflight-upper";
        public HiddenObjectAdaptiveReport AdaptiveReport=>_candidate.AdaptiveReport;
        internal HiddenObjectPlan DiagnosticCandidate=>_candidate;
        internal IReadOnlyList<HiddenObjectSpawn> DiagnosticSpawns=>_adaptive?.CandidateSpawns;
        internal void ChargeDelivery(long upper)=>_adaptive?.ChargeDelivery(upper);
        private const int TraceRows=8192,TraceStages=2048,TraceLabel=256;
        private readonly List<HiddenObjectGenerationSlice> _slices;
        private readonly List<HiddenObjectGenerationAtom> _slowAtoms;
        private readonly Dictionary<string,HiddenObjectGenerationStage> _stages;
        private readonly IReadOnlyList<HiddenObjectGenerationSlice> _sliceView;
        private readonly IReadOnlyList<HiddenObjectGenerationAtom> _slowAtomView;
        public IReadOnlyList<HiddenObjectGenerationSlice> Slices=>_sliceView;
        public IReadOnlyList<HiddenObjectGenerationAtom> SlowAtoms=>_slowAtomView;
        public IReadOnlyCollection<HiddenObjectGenerationStage> Stages=>_stages.Values;
        private static Guid _runtimePreparedVersion,_conditionPreparedVersion;
        private static HashSet<RuntimeMethodHandle> _runtimePrepared;
        private static bool _runtimePreparationComplete;
        public int RuntimePreparedMethods {get;private set;}
        public int RuntimeReusedMethods {get;private set;}
        public bool RuntimePreparationCacheHit {get;private set;}
        public double RuntimePreparationMilliseconds {get;private set;}
        public int RuntimeGroupedMethods {get;private set;}
        public int RuntimeIsolatedMethods {get;private set;}
        public long RuntimeInspectionBytes {get;private set;}
        public long RuntimeInspectionUpper {get;private set;}
        public double ConstructionMilliseconds {get;}
        public double WorkMilliseconds {get;private set;}
        public double MaximumSliceMilliseconds {get;private set;}
        public HiddenObjectPlan Result
        {
            get
            {
                if(!_done)throw new InvalidOperationException("生成尚未完整成功");
                _candidate.ValidateClickSource(_sourceLevel);
                return _candidate;
            }
        }
        public HiddenObjectGenerationJob(HiddenObjectLevel level,int seed,HiddenObjectEntryOptions options=null)
            :this(level,seed,options,null){}
        internal HiddenObjectGenerationJob(HiddenObjectLevel level,int seed,HiddenObjectEntryOptions options,HiddenObjectLayoutLedger prepaidEntry)
        {var construction=Stopwatch.StartNew();_sourceLevel=level;_levelId=level==null?"?":level.Id;_isAdaptive=level!=null&&level.LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy;
            if(_isAdaptive){int candidates=(int)HiddenObjectEffectiveSettings.Resolve(level)[HiddenObjectSetting.CandidateBudget];if(prepaidEntry!=null)RequirePrepaidEntry(_levelId,candidates,prepaidEntry);_adaptiveLedger=prepaidEntry??new HiddenObjectLayoutLedger(_levelId,AdaptiveWorkBudget,candidates);_adaptiveLedger.OwnCleanup(4096);_adaptiveLedger.Visit(2L*(TraceRows*2+TraceStages)+TraceRows*32L+TraceStages*(TraceLabel*2L+16),"adaptive/trace-capacity");_steps=CaptureAndBuild(level,seed,options).GetEnumerator();}
            else{if(prepaidEntry!=null)throw new HiddenObjectDiagnostic("EntryLedgerOwner",_levelId,"entry/ledger","Shared prepaid entry is Adaptive only");_candidate=HiddenObjectPlan.Capture(level,seed,out var inventory,options);_instanceCount=inventory.Count;_layout=new HiddenObjectDistribution(_candidate,inventory);_steps=_layout.Run();}
            _slices=new List<HiddenObjectGenerationSlice>(TraceRows);_slowAtoms=new List<HiddenObjectGenerationAtom>(TraceRows);_stages=new Dictionary<string,HiddenObjectGenerationStage>(TraceStages);_sliceView=_slices.AsReadOnly();_slowAtomView=_slowAtoms.AsReadOnly();ConstructionMilliseconds=construction.Elapsed.TotalMilliseconds;}
        internal static void RequirePrepaidEntry(string levelId,int candidates,HiddenObjectLayoutLedger entry)
        {
            if(entry==null||!entry.IsExclusiveEntry||entry.LevelId!=levelId||entry.Limit!=AdaptiveWorkBudget||entry.CandidateLimit!=candidates||entry.Used!=ENTRY_PREFLIGHT_UPPER||entry.SoftUsed!=0||entry.Free!=AdaptiveWorkBudget-ENTRY_PREFLIGHT_UPPER||entry.LastPhase!=ENTRY_PREFLIGHT_PHASE)
                throw new HiddenObjectDiagnostic("EntryLedgerOwner",levelId,"entry/ledger","Expected exclusive same-level prepaid entry ledger before generation");
        }
        private IEnumerable<bool> CaptureAndBuild(HiddenObjectLevel level,int seed,HiddenObjectEntryOptions options)
        {
            foreach(var preparation in PrepareRuntimeMethods())yield return preparation;
            List<int> inventory=null;
            foreach(var step in HiddenObjectPlan.CaptureSteps(level,seed,options,(plan,items)=>{_candidate=plan;inventory=items;},_adaptiveLedger,stage=>_captureStage=stage))yield return step;
            _candidate.SupplyMilliseconds=_captureMilliseconds;_adaptive=new HiddenObjectAdaptiveBuilder(_candidate,inventory,_adaptiveLedger);yield return false;
            using(var steps=_adaptive.Run())while(steps.MoveNext())yield return steps.Current;
        }
        // Mono compiles a method on first use. Prepare only this production path, inside the
        // same cold job's measured Steps and ledger. A true yield ends the current production
        // slice, so an opaque compiler call cannot be appended to an almost-full slice.
        private IEnumerable<bool> PrepareRuntimeMethods()
        {
#if ENABLE_MONO || UNITY_EDITOR
            _captureStage="adaptive/capture/jit/metadata";
            _adaptiveLedger.Visit(64,"adaptive/runtime-code-version");
            var runtimeVersion=typeof(HiddenObjectPlan).Module.ModuleVersionId;
            var conditionVersion=typeof(Ember.Core.Fsm.EmberConditionCatalog<HiddenObjectItem>).Module.ModuleVersionId;
            if(_runtimePrepared==null||_runtimePreparedVersion!=runtimeVersion||_conditionPreparedVersion!=conditionVersion)
            {
                _adaptiveLedger.Visit(64L+(_runtimePrepared?.Count??0)*8L,"adaptive/runtime-cache-reset");
                _runtimePrepared=new HashSet<RuntimeMethodHandle>();_runtimePreparedVersion=runtimeVersion;_conditionPreparedVersion=conditionVersion;_runtimePreparationComplete=false;
            }
            if(_runtimePreparationComplete)
            {RuntimePreparationCacheHit=true;RuntimeReusedMethods=_runtimePrepared.Count;_captureStage="adaptive/capture/settings";yield break;}
            yield return true;
            var hosts=new[]{typeof(HiddenObjectPlan),typeof(HiddenObjectAdaptiveBuilder),typeof(HiddenObjectContinuity),typeof(HiddenObjectShape),typeof(HiddenObjectGeometry),typeof(HiddenObjectItem),typeof(HiddenObjectHitShape),typeof(HiddenObjectTaskPresentationPlan),typeof(HiddenObjectPropertySnapshot),typeof(HiddenObjectCatalog),typeof(Ember.Core.Fsm.EmberConditionCatalog<HiddenObjectItem>),typeof(Ember.Core.Fsm.EmberConditionPlan<HiddenObjectItem>)};
            int prepared=0;
            var inspection=new Dictionary<System.Reflection.Module,long[]>();
            foreach(var host in hosts)
            {
                if(!inspection.TryGetValue(host.Module,out var capacity))
                {
                    var path=host.Module.FullyQualifiedName;
                    _adaptiveLedger.Visit(64L+path.Length*2L,"adaptive/runtime-module-metadata");
                    long length=System.IO.File.Exists(path)?new System.IO.FileInfo(path).Length:0;
                    capacity=new[]{length,0L};inspection.Add(host.Module,capacity);
                    if(length>0&&length<=4*1024*1024)
                    {_adaptiveLedger.Visit(length*2,"adaptive/runtime-il-source-copy-upper");RuntimeInspectionUpper+=length*2;}
                }
                foreach(var method in RuntimeMethods(host))
                {
                    _adaptiveLedger.Visit(16,"adaptive/runtime-method-lookup");
                    var handle=method.MethodHandle;
                    if(_runtimePrepared.Contains(handle)){RuntimeReusedMethods++;continue;}
                    // The C# module image bounds the sum of unique method IL bodies copied below.
                    // Pay source/copy capacity before inspection; no body is executed here.
                    bool isolated=true;
                    var methodCapacity=inspection[method.Module];
                    if(methodCapacity[0]>0&&methodCapacity[0]<=4*1024*1024)
                    {
                        var body=method.GetMethodBody();var il=body?.GetILAsByteArray();
                        methodCapacity[1]+=il?.Length??0;RuntimeInspectionBytes+=il?.Length??0;
                        if(methodCapacity[1]>methodCapacity[0])throw new HiddenObjectDiagnostic("AdaptiveRuntimeILCertificate",_levelId,"runtime/il","Unique method IL exceeded its prepaid module image methodCapacity");
                        isolated=il==null||il.Length>128;
                    }
                    if(isolated){RuntimeIsolatedMethods++;if(_preparationCallsInSlice>0||(Stopwatch.GetTimestamp()-_sliceStartedTicks)*1000d/Stopwatch.Frequency>.25)yield return true;}else RuntimeGroupedMethods++;
                    if(++prepared>1024||_runtimePrepared.Count>=1024)throw new HiddenObjectDiagnostic("AdaptiveRuntimeMetadataBudget",_levelId,"runtime/methods","Bounded preparation metadata exceeded");
                    _captureStage="adaptive/capture/jit/"+method.DeclaringType.Name+"."+method.Name;
                    _adaptiveLedger.Visit(128L+method.Name.Length+method.DeclaringType.Name.Length,"adaptive/runtime-method-metadata");
                    // GetFunctionPointer compiles a Mono method without executing its body.
                    // The address is neither invoked nor retained; IL2CPP has no JIT preparation.
                    long preparationStart=Stopwatch.GetTimestamp();handle.GetFunctionPointer();
                    RuntimePreparationMilliseconds+=(Stopwatch.GetTimestamp()-preparationStart)*1000d/Stopwatch.Frequency;RuntimePreparedMethods++;_runtimePrepared.Add(handle);_preparationCallsInSlice++;
                    yield return isolated;
                }
            }
            _runtimePreparationComplete=true;
#endif
            _captureStage="adaptive/capture/settings";
        }
        private IEnumerable<System.Reflection.MethodBase> RuntimeMethods(Type host)
        {
            var flags=System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.DeclaredOnly;
            _adaptiveLedger.Visit(128,"adaptive/runtime-type-metadata");
            var types=new List<Type>{host};
            foreach(var nested in host.GetNestedTypes(flags))
            {
                if(!nested.Name.StartsWith("<",StringComparison.Ordinal)&&nested.Name!="Node"&&nested.Name!="Edge"&&nested.Name!="BuildWorkspace"&&nested.Name!="DistanceCursor"&&nested.Name!="BuildSourceUpperCache")continue;
                int ownerEnd=nested.Name.IndexOf('>');
                if(nested.Name.StartsWith("<",StringComparison.Ordinal)&&ownerEnd>1&&!RuntimeMethodRequired(host,nested.Name.Substring(1,ownerEnd-1)))continue;
                var type=nested;
                if(type.ContainsGenericParameters)
                {var args=host.GetGenericArguments();if(type.GetGenericArguments().Length!=args.Length)continue;type=type.MakeGenericType(args);}
                types.Add(type);
            }
            foreach(var type in types)
            {
                var methods=type.GetMethods(flags);var constructors=type.GetConstructors(flags);
                _adaptiveLedger.Visit(64L+methods.Length*8L+constructors.Length*8L,"adaptive/runtime-member-metadata");
                foreach(var method in methods)
                {
                    if(method.IsAbstract||method.ContainsGenericParameters||method.GetMethodBody()==null)continue;
                    if(type==host&&!RuntimeMethodRequired(host,method.Name))continue;
                    int ownerEnd=method.Name.IndexOf('>');
                    if(method.Name.StartsWith("<",StringComparison.Ordinal)&&ownerEnd>1&&!RuntimeMethodRequired(host,method.Name.Substring(1,ownerEnd-1)))continue;
                    yield return method;
                }
                foreach(var constructor in constructors)if(!constructor.ContainsGenericParameters)yield return constructor;
            }
        }
        private static bool RuntimeMethodRequired(Type host,string name)
        {
            if(name.StartsWith("get_",StringComparison.Ordinal))return true;
            if(host==typeof(HiddenObjectPlan))return name=="CreateCapturePlan"||name=="CaptureRecipe"||name=="CaptureProperties"||name=="StartCanonical"||name=="TaskSourceCost"||name=="TaskSourceToken"||name=="FrozenConditions"||name=="CaptureSteps"||name=="CaptureItems"||name=="CaptureTask"||name=="Compose"||name=="Pick"||name=="Conditions"||name=="ValidateTree"||name=="FinishWithLedger";
            if(host==typeof(HiddenObjectContinuity))return name=="BuildNative"||name=="OverlapsCell"||name=="SetItem"||name=="RemoveItem"||name=="TrackChanged"||name=="Measure"||name=="RefreshPrefix"||name=="WindowViews"||name=="PrepareFrozenNative"||name=="CertifyFullMeasure"||name=="NativeCost"||name=="Visit"||name=="FrozenNative"||name=="InitializeWorkspace";
            if(host==typeof(HiddenObjectCatalog))return name=="ResolvePropertyDefinitions"||name=="ResolvePropertyGroups"||name=="ValidatePropertyConfiguration"||name=="ValidateProperties"||name=="GetPropertyLabels";
            if(host==typeof(HiddenObjectShape))return name!="Separation";
            return true;
        }
        private void RecordAtom(string stage,long start,HiddenObjectGenerationSlice slice,long allocated=0,int gen0=0,int gen1=0,int gen2=0)
        {
            double elapsed=(Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency;
            if(stage.StartsWith("adaptive/capture",StringComparison.Ordinal))_captureMilliseconds+=elapsed;
            if(stage.Length>TraceLabel||_slices.Count>=TraceRows||_slowAtoms.Count>=TraceRows||_stages.Count>=TraceStages)throw new HiddenObjectDiagnostic("GenerationTraceCapacity",_levelId,"trace","Bounded trace exhausted; no rows discarded");
            if(!_stages.TryGetValue(stage,out var total))_stages.Add(stage,total=new HiddenObjectGenerationStage{stage=stage});
            total.atoms++;total.milliseconds+=elapsed;total.maximumAtomMilliseconds=Math.Max(total.maximumAtomMilliseconds,elapsed);slice.atoms++;
            if(elapsed>slice.maxAtomMilliseconds){slice.maxAtomMilliseconds=elapsed;slice.maxAtomStage=stage;}
            if(elapsed>=.25)_slowAtoms.Add(new HiddenObjectGenerationAtom{slice=slice.index,stage=stage,phase=_adaptiveLedger?.LastPhase,milliseconds=elapsed,allocatedBytes=allocated,gen0=gen0,gen1=gen1,gen2=gen2});
        }
        public bool Step(int maxWork=64,double maxMilliseconds=4)
        {
            if(_done)return true;if(_steps==null)throw new ObjectDisposedException(nameof(HiddenObjectGenerationJob));
            var slice=Stopwatch.StartNew();_sliceStartedTicks=Stopwatch.GetTimestamp();_preparationCallsInSlice=0;var trace=new HiddenObjectGenerationSlice{index=_slices.Count,stage=Stage};
            try{for(int i=0;i<Math.Max(1,maxWork);i++)
            {
                if(_isAdaptive&&ConstructionMilliseconds+WorkMilliseconds+slice.Elapsed.TotalMilliseconds>8000)throw new HiddenObjectDiagnostic("AdaptiveTimeBudgetExceeded",_levelId,Stage,"全job active达到8s止损");
                string stage=Stage;long allocation=GC.GetAllocatedBytesForCurrentThread();int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);long atom=Stopwatch.GetTimestamp();bool next;
                try{next=_steps.MoveNext();}finally{RecordAtom(stage==Stage?stage:stage+"→"+Stage,atom,trace,GC.GetAllocatedBytesForCurrentThread()-allocation,GC.CollectionCount(0)-g0,GC.CollectionCount(1)-g1,GC.CollectionCount(2)-g2);}
                if(!next){atom=Stopwatch.GetTimestamp();try{_layout?.CompletePlanFinish();}finally{RecordAtom("finish/canonical",atom,trace);}_candidate.ValidateClickSource(_sourceLevel);_candidate.GenerationMilliseconds=_watch.Elapsed.TotalMilliseconds;_done=true;_steps.Dispose();_steps=null;return true;}
                if((_isAdaptive&&_steps.Current)||slice.Elapsed.TotalMilliseconds>=maxMilliseconds)break;
            }}catch(HiddenObjectDiagnostic error){long atom=Stopwatch.GetTimestamp();try{_adaptive?.UpdateEvidence();}finally{RecordAtom("failure/serialization",atom,trace);}if(error.ActualArea<=0&&_candidate!=null&&_candidate.Density>0)error.ActualArea=_candidate.Density*_candidate.Region.width*_candidate.Region.height;error.InstanceCount=_adaptive?.CandidateSpawns.Count??_instanceCount;throw;}
            finally
            {double elapsed=slice.Elapsed.TotalMilliseconds;trace.milliseconds=elapsed;_slices.Add(trace);WorkMilliseconds+=elapsed;MaximumSliceMilliseconds=Math.Max(MaximumSliceMilliseconds,elapsed);if(_done){_candidate.GenerationCpuMilliseconds=_isAdaptive?WorkMilliseconds+ConstructionMilliseconds:WorkMilliseconds+_candidate.SupplyMilliseconds;_candidate.GenerationMaximumSliceMilliseconds=MaximumSliceMilliseconds;}}
            return false;
        }
        public void Dispose(){try{_steps?.Dispose();}finally{_steps=null;_layout?.ReleaseProductionReservations();if(_adaptiveLedger!=null&&_adaptiveLedger.CleanupDebt>0)_adaptiveLedger.CompleteCleanup(_adaptiveLedger.CleanupDebt,"adaptive/cleanup");_adaptive?.Dispose();_adaptiveLedger?.ReleaseAll();}}
    }
}
