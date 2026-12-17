using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using Ember.Basic;
using Ember.Core.Fsm;
using UnityEngine;

namespace Game.HiddenObject
{
    public sealed class HiddenObjectDiagnostic : Exception
    {
        public string Code { get; }
        public string LevelId { get; }
        public string Field { get; }
        public string Reason { get; }
        public string Details { get; internal set; }
        public float ActualArea { get; internal set; }
        public int InstanceCount { get; internal set; }
        public HiddenObjectDiagnostic(string code, string level, string field, string reason)
            : base(code + " · " + level + " > " + field + " · " + reason) { Code = code; LevelId = level; Field = field; Reason = reason; }
    }

    public sealed class HiddenObjectTaskPlan
    {
        public string Id { get; }
        public string Title { get; }
        public int Required { get; }
        public int Group { get; }
        public float Reward { get; }
        public string ConditionDescription { get; }
        public HiddenObjectTaskPresentationPlan Presentation {get;}
        public int Guarantee { get; internal set; }
        public int Supply { get; internal set; }
        internal readonly bool[] Matches;
        internal HiddenObjectTaskPlan(HiddenObjectTask task, bool[] matches, string description, float rewardMultiplier=1,HiddenObjectTaskPresentationPlan presentation=null)
        { Id = task.Id; Title = task.Title; Required = task.Count; Group = task.Group; Reward = task.Reward * rewardMultiplier; Matches = matches; ConditionDescription = description; Presentation=presentation; }
        public bool MatchesItem(int index) => index >= 0 && index < Matches.Length && Matches[index];
    }

    public readonly struct HiddenObjectSpawn
    {
        public int InstanceId { get; }
        public int ItemIndex { get; }
        public Vector2 Position { get; }
        public float Rotation { get; }
        public float Radius { get; }
        public float Scale { get; }
        public int OwnerLeaf { get; }
        public float BaseAngle { get; }
        public float JitterAngle { get; }
        public int OrientationChoice { get; }
        public HiddenObjectVisualRole VisualRole { get; }
        public int SelectedProposal {get;}
        public float FirstProposalAngle {get;}
        public int EffectRecipeIndex { get; }
        public float MotionPadding { get; }
        internal HiddenObjectSpawn(int id, int item, Vector2 position, float rotation, float radius, float scale=1, int ownerLeaf=-1, float baseAngle=float.NaN,float jitterAngle=0,int orientationChoice=-1,HiddenObjectVisualRole visualRole=HiddenObjectVisualRole.SmallAccent,float motionPadding=0,int effectRecipeIndex=0,int selectedProposal=0,float firstProposalAngle=float.NaN)
        { InstanceId = id; ItemIndex = item; Position = position; Rotation = rotation; Radius = radius; Scale=scale; OwnerLeaf=ownerLeaf;BaseAngle=float.IsNaN(baseAngle)?rotation:baseAngle;JitterAngle=jitterAngle;OrientationChoice=orientationChoice;VisualRole=visualRole;MotionPadding=motionPadding;EffectRecipeIndex=effectRecipeIndex;SelectedProposal=selectedProposal;FirstProposalAngle=float.IsNaN(firstProposalAngle)?rotation:firstProposalAngle; }
        internal HiddenObjectSpawn WithPosition(Vector2 position,int leaf)=>new(InstanceId,ItemIndex,position,Rotation,Radius,Scale,leaf,BaseAngle,JitterAngle,OrientationChoice,VisualRole,MotionPadding,EffectRecipeIndex,SelectedProposal,FirstProposalAngle);
        internal HiddenObjectSpawn WithOrientation(HiddenObjectOrientationChoice choice,int proposal,float firstAngle)=>new(InstanceId,ItemIndex,Position,choice.Rotation,Radius,Scale,OwnerLeaf,choice.BaseAngle,choice.JitterAngle,choice.Choice,VisualRole,MotionPadding,EffectRecipeIndex,proposal,firstAngle);
    }


    /// <summary>预览、确认、重试与正式世界共用的不可变配置和实例快照。</summary>
    public sealed partial class HiddenObjectPlan
    {
        #region 内部参数
        public const int ALGORITHM_VERSION = 7;
        public int AlgorithmVersion=>LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy?8:ALGORITHM_VERSION;
        public HiddenObjectLayoutMode LayoutMode {get;internal set;}
        public HiddenObjectAdaptiveLayoutSettings Adaptive {get;internal set;}
        public HiddenObjectAdaptiveReport AdaptiveReport {get;internal set;}
        public HiddenObjectWindowSnapshot WindowSnapshot {get;internal set;}
        public const float PLAYFIELD_LOGICAL_HEIGHT = 360f * 470f / 720f;
        public string LevelId { get; internal set; }
        public string Title { get; internal set; }
        public string ContentHash { get; internal set; }
        public string PlanHash { get; internal set; }
        public int Seed { get; internal set; }
        public HiddenObjectQueueMode Mode { get; internal set; }
        public int Slots { get; internal set; }
        public Rect Region { get; internal set; }
        internal HiddenObjectContinuity VisualOccupancy {get;set;}
        public string AngleDiagnostics {get;internal set;}
        public HiddenObjectContinuityReport Continuity {get;internal set;}
        public HiddenObjectViewportSpec Viewport {get;internal set;}
        public HiddenObjectScrollMode ScrollMode {get;internal set;}
        public HiddenObjectScrollFrame ScrollFrame=>Viewport.Frame(Region);
        public HiddenObjectRotationDifficultyPolicy RotationDifficultyPolicy {get;internal set;}
        public HiddenObjectEffectiveSettings Settings { get; internal set; }
        public HiddenObjectDistributionReport Report { get; internal set; }
        public float InitialSeconds { get; internal set; }
        public float MisclickPenalty { get; internal set; }
        public float ExtraSeconds { get; internal set; }
        public int Hints { get; internal set; }
        public int TimeProps { get; internal set; }
        public int Clears { get; internal set; }
        public int ClearCount { get; internal set; }
        public float Sensitivity { get; internal set; }
        public float Damping { get; internal set; }
        public bool Tutorial { get; internal set; }
        public double GenerationCpuMilliseconds {get;internal set;}
        public double GenerationMaximumSliceMilliseconds {get;internal set;}
        public double GenerationMilliseconds { get; internal set; }
        public double SupplyMilliseconds { get; internal set; }
        public double LayoutMilliseconds { get; internal set; }
        public float Density { get; internal set; }
        public HiddenObjectClickLimits ClickLimits {get;private set;}=HiddenObjectClickLimits.Defaults;
        public bool UsesLegacyClickLimits {get;private set;}
        internal readonly Dictionary<string,(float side,float core)> ClickWorldSizes=new();
        private (string id,int instance,HiddenObjectOrientationSnapshot range) _shortWitness,_coreWitness;
        public string MinimumShortItemId=>_shortWitness.id;
        public string MinimumCoreItemId=>_coreWitness.id;

        private HiddenObjectLevel _pendingClickSource;
        internal void CheckPendingClickSource(bool claimed=false)
        {
            if(ReferenceEquals(_pendingClickSource,null))return;
            ValidateClickSource(_pendingClickSource);
            // 领取后重试沿用冻结值，结束对作者关卡的依赖。
            if(claimed)_pendingClickSource=null;
        }

        public void ValidateClickSource(HiddenObjectLevel source)
        {
            Require(source!=null&&source.ClickLimits.Equals(ClickLimits)&&source.UsesLegacyClickLimits==UsesLegacyClickLimits,
                "ClickLimitsChanged","clickLimits","关卡点击配置已变更，请重新生成");
            VerifySourceItems(source);
        }

        internal void RecordClickSize(string id,int instance,HiddenObjectOrientationSnapshot range,float side,float core,float original=float.NaN)
        {
            var witness=(id,instance,range);
            ClickWorldSizes[id]=(side,core);
            _originalCore[id]=float.IsNaN(original)?core:original;
            CheckClickSize(witness,Viewport,"RotationClickSizeConflict");
            if(_shortWitness.id==null||side<ClickWorldSizes[_shortWitness.id].side)
            {
                _shortWitness=witness;
                MinimumLogicalPixels=side*Viewport.LogicalPixelsPerWorld;
            }
            if(_coreWitness.id==null||core<ClickWorldSizes[_coreWitness.id].core)
            {
                _coreWitness=witness;
                MinimumCorePixels=core*Viewport.LogicalPixelsPerWorld;
            }
        }

        internal void ValidateClickViewport(HiddenObjectViewportSpec view)
        {
            Require(_shortWitness.id!=null&&_coreWitness.id!=null,"ViewportClickSize","viewport","缺少冻结点击尺寸");
            CheckClickSize(_shortWitness,view,"ViewportClickSize");
            if(_coreWitness.id!=_shortWitness.id)CheckClickSize(_coreWitness,view,"ViewportClickSize");
        }

        private void CheckClickSize((string id,int instance,HiddenObjectOrientationSnapshot range) witness,HiddenObjectViewportSpec view,string code)
        {
            var size=ClickWorldSizes[witness.id];
            var failure=ClickLimits.Evaluate(LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy,size.side,size.core,view);
            if(failure==null)return;
            int instance=witness.instance;
            // 自适应整池预检还没有实例。只在失败时从最终提交列表取真实编号，排除回滚的补位。
            if(instance<0&&Spawns!=null)
                foreach(var spawn in Spawns)
                    if(Items[spawn.ItemIndex].Id==witness.id){instance=spawn.InstanceId;break;}
            string identity=instance<0?"池预检":$"instance={instance}";
            var source=UsesLegacyClickLimits?"旧版默认":"关卡覆盖";
            Require(false,code,"item/"+witness.id+"/rotationRange",
                $"{failure}；原始内核={_originalCore[witness.id]:R}U 有效内核={size.core:R}U；{source} {LayoutMode} {identity} angle={witness.range.EffectiveRange} {witness.range.Source} recipe={EffectRecipeSignature}");
        }

        public float MinimumLogicalPixels { get; internal set; }
        public float MinimumCorePixels { get; internal set; }
        public int Attempts { get; internal set; }
        public int SupplyInstances { get; internal set; }
        public HiddenObjectItemEffectSettings EffectSettings { get; private set; }
        public HiddenObjectItemEffectRecipe EffectRecipe { get; private set; }
        public string EffectRecipeSignature { get; private set; }
        public string EffectDependencySignature { get; private set; }
        private HiddenObjectItemEffectDefinition _effectDefinition;
        private bool _hadEffectDefinition;
        public IReadOnlyList<HiddenObjectItem> Items { get; internal set; }
        public IReadOnlyList<HiddenObjectTaskPlan> Tasks { get; internal set; }
        public HiddenObjectPropertySnapshot Properties {get;private set;}
        internal long CaptureOwnedBytesUpper {get;private set;}
        public IReadOnlyList<HiddenObjectSpawn> Spawns { get; internal set; }
        /// <summary>最终独立重建的完整可见轮廓外框加运动包络；用于窗口可达性和Hint。</summary>
        public IReadOnlyList<Rect> SafetyBounds {get;internal set;}
        internal static Func<HiddenObjectItem,bool> ResourceValidator;
        public static event Action ResourcesChanged;
        internal static void NotifyResourcesChanged()=>ResourcesChanged?.Invoke();
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        internal void Require(bool condition,string code,string field,string reason)
        {if(!condition)throw new HiddenObjectDiagnostic(code,LevelId,field,reason);}

        private static int Pick(IReadOnlyList<int> candidates,HiddenObjectItem[] items,int[] counts,float penalty,ref HiddenObjectRandom random)
        {
            double total=0;foreach(int k in candidates)total+=items[k].Weight/(1.0+penalty*counts[k]);
            double value=random.Unit()*total;
            foreach(int k in candidates){value-=items[k].Weight/(1.0+penalty*counts[k]);if(value<0)return k;}
            return candidates[candidates.Count-1];
        }

        internal static HiddenObjectPlan Capture(HiddenObjectLevel level,int seed,out List<int> inventory,HiddenObjectEntryOptions options=null)
        {
            HiddenObjectPlan result=null;List<int> captured=null;
            foreach(var step in CaptureSteps(level,seed,options,(plan,items)=>{result=plan;captured=items;})){}
            inventory=captured;return result;
        }

        internal static IEnumerable<bool> CaptureSteps(HiddenObjectLevel level,int seed,HiddenObjectEntryOptions options,Action<HiddenObjectPlan,List<int>> complete,HiddenObjectLayoutLedger ledger=null,Action<string> capturePhase=null)
        {
            capturePhase?.Invoke("adaptive/capture/settings");
            var watch=Stopwatch.StartNew();var plan=CreateCapturePlan(level,seed,options);
            var settings=plan.Settings;var region=plan.Region;var viewport=plan.Viewport;
            void Check(bool c,string code,string field,string reason)=>plan.Require(c,code,field,reason);
            yield return false;capturePhase?.Invoke("adaptive/capture/recipe");
            var catalog=level.Catalog;
            CaptureRecipe(plan,level);
            yield return false;capturePhase?.Invoke("adaptive/capture/properties");
            foreach(var step in CaptureProperties(plan,level,ledger,capturePhase))yield return step;
            var items=new HiddenObjectItem[level.Pool.Count];
            foreach(var step in CaptureItems(plan,level,items,ledger,capturePhase))yield return step;
            plan.Items=Array.AsReadOnly(items);
            capturePhase?.Invoke("adaptive/capture/canonical");
            var conditions=FrozenConditions(plan.Properties);var tasks=new HiddenObjectTaskPlan[level.Tasks.Count];var taskIds=new HashSet<string>(StringComparer.Ordinal);var sourceGuards=new List<Action>();
            var canonical=StartCanonical(plan,level);yield return false;
            foreach(var it in items)
            {
                canonical.Append(it.Id).Append('|').Append(it.Title).Append('|').Append(it.ResourceSignature).Append('|').Append(it.Weight).Append('|').Append((int)it.SizeClass);
                foreach(var tag in it.Tags.OrderBy(t=>t,StringComparer.Ordinal))canonical.Append('|').Append(tag);
                foreach(var group in it.SimilarityGroups.OrderBy(t=>t,StringComparer.Ordinal))canonical.Append('|').Append(group);
                it.Orientation.AppendCanonical(canonical);
                HiddenObjectGeometry.Append(canonical,it.Size);HiddenObjectGeometry.Append(canonical,it.Rotation);HiddenObjectGeometry.Append(canonical,it.ScaleRange);
                foreach(var c in it.Contours){canonical.Append(';');foreach(var p in c.Points)HiddenObjectGeometry.Append(canonical,p);}it.HitShape.AppendCanonical(canonical);
                if(it.HasAssist)canonical.Append("|assist/1|").Append(it.AssistSeal);
                yield return false;
            }
            capturePhase?.Invoke("adaptive/capture/tasks");
            for(int i=0;i<tasks.Length;i++)
            {
                int index=i;foreach(var step in CaptureTask(plan,level,index,items,conditions,taskIds,canonical,value=>tasks[index]=value,ledger,capturePhase,guard=>sourceGuards.Add(guard)))yield return step;
            }
            if(level.Mode==HiddenObjectQueueMode.Grouped)
            {
                var groups=tasks.GroupBy(t=>t.Group).ToArray();Check(groups.All(g=>g.Count() is >=1 and <=3)&&tasks[0].Group==0&&tasks.Select(t=>t.Group).SequenceEqual(tasks.Select(t=>t.Group).OrderBy(x=>x))&&groups.Select(g=>g.Key).SequenceEqual(Enumerable.Range(0,groups.Length)),"GroupsInvalid","tasks/group","组须从0连续递增，每组1–3条");
            }
            capturePhase?.Invoke("adaptive/capture/content-hash");yield return ledger!=null;
            plan.Tasks=Array.AsReadOnly(tasks);plan.ContentHash=CryptographyUtils.GetMD5(canonical.ToString());
            yield return false;capturePhase?.Invoke("adaptive/capture/supply");
            foreach(var t in tasks)
            {t.Guarantee=t.Required+Mathf.CeilToInt(t.Required*settings[HiddenObjectSetting.Redundancy]);foreach(var other in tasks)if(!ReferenceEquals(t,other)&&Enumerable.Range(0,items.Length).Any(k=>t.Matches[k]&&other.Matches[k]))t.Guarantee+=other.Required;}
            var random=new HiddenObjectRandom(seed,0xa341316c);var inventory=new List<int>();var counts=new int[items.Length];var candidates=new List<int>();
            foreach(var t in tasks)
            {
                candidates.Clear();for(int i=0;i<items.Length;i++)if(t.Matches[i])candidates.Add(i);
                while(t.Supply<t.Guarantee)
                {
                    Check(inventory.Count<512,"SupplyBudget","tasks/"+t.Id,"重叠供给证明超过512");int k=Pick(candidates,items,counts,settings[HiddenObjectSetting.RepeatPenalty],ref random);inventory.Add(k);counts[k]++;
                    foreach(var target in tasks)if(target.Matches[k])target.Supply++;
                    yield return false;
                }
            }
            plan.SupplyInstances=inventory.Count;
            int total=settings[HiddenObjectSetting.CountMode]==0?settings.Total:inventory.Count+Mathf.CeilToInt(inventory.Count*settings[HiddenObjectSetting.DistractorRatio]);
            Check(total>=inventory.Count,"SupplyExceedsBudget","totalInstances","整关证明需"+inventory.Count+"实例，配置"+total);
            Check(total<=512,"BudgetInvalid","totalInstances","最终实例数超过512");
            capturePhase?.Invoke("adaptive/capture/composition");yield return false;
            foreach(var step in Compose(plan,items,tasks,inventory,counts,total,ledger))yield return step;
            plan.SupplyMilliseconds=watch.Elapsed.TotalMilliseconds;
            foreach(var guard in sourceGuards){guard();yield return false;}
            foreach(var task in tasks)foreach(var step in task.Presentation.VerifyResourceSteps(ledger))yield return step;
            foreach(var step in plan.Properties.VerifySourceSteps(ledger,true))yield return step;
            plan.ValidateClickSource(level);
            complete(plan,inventory);
        }

        private static HiddenObjectPlan CreateCapturePlan(HiddenObjectLevel level,int seed,HiddenObjectEntryOptions options)
        {
            if(level==null)throw new HiddenObjectDiagnostic("LevelMissing","?","level","请选择关卡");
            var settings=HiddenObjectEffectiveSettings.Resolve(level);
            var region=options?.Region??level.Region;var scrollMode=options?.ScrollMode??options?.Viewport?.Mode??level.ScrollMode;
            var viewport=options?.Viewport??level.ViewportFor(scrollMode,region);
            var window=options?.WindowSnapshot;
            if(level.LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy)
            {
                if(options?.Region!=null)throw new HiddenObjectDiagnostic("AdaptiveBoundsInvalid",level.Id,"entry/region","旧Region覆盖不能隐式解释为Adaptive最大区域");
                if(window==null&&options?.Viewport==null)window=HiddenObjectWindowSnapshot.Resolve(level,options,new HiddenObjectWindowContext(new Vector2(Screen.width,Screen.height),Screen.safeArea,0,0));
                if(window!=null)viewport=window.Viewport(scrollMode);
                if(viewport.ActualPixelHeight<=0)throw new HiddenObjectDiagnostic("ViewportPreflightMissing",level.Id,"viewport/pixels","Adaptive作者预演也须明确实际像素规格");
                float s=Mathf.Clamp(settings.Total/(float)level.Adaptive.CentersPerScreen(level.Difficulty),level.Adaptive.InitialMinimumScreens,level.Adaptive.InitialMaximumScreens);
                var size=viewport.VisibleWorldSize;
                if(scrollMode==HiddenObjectScrollMode.Horizontal)size.x*=s;else if(scrollMode==HiddenObjectScrollMode.Vertical)size.y*=s;else size*=Mathf.Sqrt(s);
                region=new Rect(-size.x*.5f,-size.y*.5f,size.x,size.y);
            }
            var plan=new HiddenObjectPlan{LevelId=level.Id,Title=level.Title,Seed=seed,Settings=settings,Mode=level.Mode,Slots=level.Slots,Region=region,ScrollMode=scrollMode,
                InitialSeconds=settings[HiddenObjectSetting.InitialSeconds],MisclickPenalty=settings[HiddenObjectSetting.MisclickPenalty],ExtraSeconds=settings[HiddenObjectSetting.ExtraSeconds],
                Hints=(int)settings[HiddenObjectSetting.Hints],TimeProps=(int)settings[HiddenObjectSetting.TimeProps],Clears=(int)settings[HiddenObjectSetting.Clears],ClearCount=(int)settings[HiddenObjectSetting.ClearCount],
                Sensitivity=level.Sensitivity,Damping=level.Damping,Tutorial=level.Tutorial,Viewport=viewport,RotationDifficultyPolicy=level.RotationDifficultyPolicy};
            plan._pendingClickSource=level;plan.ClickLimits=level.ClickLimits;plan.UsesLegacyClickLimits=level.UsesLegacyClickLimits;
            plan.LayoutMode=level.LayoutMode;plan.Adaptive=level.Adaptive.Copy(true);plan.WindowSnapshot=window;
            void Check(bool c,string code,string field,string reason)=>plan.Require(c,code,field,reason);
            Check(!string.IsNullOrWhiteSpace(level.Id)&&level.Catalog!=null,"CatalogMissing","catalog/id","设置稳定ID并引用物品库");
            Check(level.Mode==HiddenObjectQueueMode.Refill||level.Mode==HiddenObjectQueueMode.Grouped,"QueueModeInvalid","mode","选择补位或分组");
            Check(level.Slots is >=1 and <=3,"BudgetInvalid","slots","槽位1–3");
            Check(viewport.Mode==scrollMode,"ViewportSpecInvalid","viewport/mode","入口模式和参考规格模式须一致");_ = plan.ScrollFrame;
            Check(float.IsFinite(region.x)&&float.IsFinite(region.y)&&float.IsFinite(region.width)&&float.IsFinite(region.height)&&region.width>0&&region.height>0&&float.IsFinite(plan.Sensitivity)&&plan.Sensitivity>0&&float.IsFinite(plan.Damping)&&plan.Damping>0,"RegionInvalid","region/feel","设置有限正区域与手感值");
            Check(level.Pool.Count is >0 and <=256&&level.Pool.Distinct(StringComparer.Ordinal).Count()==level.Pool.Count,"PoolInvalid","pool","物品池须1–256个不同ID");
            Check(level.Tasks.Count is >0 and <=32&&level.Tasks.Sum(t=>t==null?65:t.Count)<=64,"TaskBudget","tasks","最多32条，总需求不超过64");
            return plan;
        }

        private static void CaptureRecipe(HiddenObjectPlan plan,HiddenObjectLevel level)
        {
            var catalog=level.Catalog;
            void Check(bool c,string code,string field,string reason)=>plan.Require(c,code,field,reason);
            plan.EffectSettings=level.EffectOverrides.Resolve(catalog.Effects);
            plan._effectDefinition=level.EffectOverrides.OverrideDefinition?level.EffectOverrides.Definition:catalog.EffectDefinition;
            plan._hadEffectDefinition=plan._effectDefinition!=null;
            plan.EffectDependencySignature=HiddenObjectEffects.DefinitionSignature(plan._effectDefinition);
            plan.EffectRecipe=HiddenObjectEffects.Freeze(plan.EffectSettings,plan._effectDefinition);
            plan.EffectRecipeSignature=HiddenObjectEffects.RecipeSignature(plan.EffectRecipe);
            Check(catalog.Items.All(i=>i!=null&&!string.IsNullOrWhiteSpace(i.Id))&&catalog.Items.Select(i=>i.Id).Distinct(StringComparer.Ordinal).Count()==catalog.Items.Count&&catalog.Tags.All(t=>!string.IsNullOrWhiteSpace(t))&&catalog.Tags.Distinct(StringComparer.Ordinal).Count()==catalog.Tags.Count,"CatalogIds","catalog","修正空/重复物品和标签ID");
        }

        private static IEnumerable<bool> CaptureProperties(HiddenObjectPlan plan,HiddenObjectLevel level,HiddenObjectLayoutLedger ledger,Action<string> capturePhase)
        {
            var catalog=level.Catalog;
            capturePhase?.Invoke("adaptive/capture/property-snapshot");
            foreach(var step in HiddenObjectPropertySnapshot.CaptureSteps(catalog,ledger,value=>plan.Properties=value))yield return step;
            yield return false;
        }

        private static StringBuilder StartCanonical(HiddenObjectPlan plan,HiddenObjectLevel level)
        {
            var catalog=level.Catalog;var settings=plan.Settings;var region=plan.Region;
            var canonical=new StringBuilder(plan.EffectRecipeSignature).Append(plan.EffectDependencySignature);plan.EffectSettings.AppendCanonical(canonical);plan.Viewport.AppendCanonical(canonical);canonical.Append((int)level.RotationDifficultyPolicy).Append('|');canonical.Append(settings.PresetRevision).Append('|');canonical.Append(plan.AlgorithmVersion).Append('|').Append(level.Id).Append('|').Append(level.Title).Append('|').Append((int)level.Mode).Append('|').Append(level.Slots).Append('|');
            if(plan.LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy){canonical.Append("|adaptive-strategy|").Append(HiddenObjectAdaptiveBuilder.STRATEGY_REVISION);plan.Adaptive.AppendCanonical(canonical);plan.WindowSnapshot?.AppendCanonical(canonical);if(plan.ClickLimits.Equals(HiddenObjectClickLimits.Defaults))canonical.Append("|click:18/8dp360:24/12px|");}
            var limits=plan.ClickLimits;
            if(!limits.Equals(HiddenObjectClickLimits.Defaults))
            {
                canonical.Append("|click-v1|");
                foreach(float value in new[]{limits.fixedLogicalShort,limits.fixedLogicalCore,limits.adaptiveLogicalShort,limits.adaptiveLogicalCore,limits.adaptiveActualShort,limits.adaptiveActualCore})
                    canonical.Append(value.ToString("R",CultureInfo.InvariantCulture)).Append('|');
            }
            if(catalog.PropertySchema==1)plan.Properties.AppendCanonical(canonical);
            HiddenObjectGeometry.Append(canonical,region.position);HiddenObjectGeometry.Append(canonical,region.size);HiddenObjectGeometry.Append(canonical,level.Sensitivity);HiddenObjectGeometry.Append(canonical,level.Damping);canonical.Append(level.Tutorial);
            canonical.Append("|position-strategy|").Append(HiddenObjectDistribution.POSITION_STRATEGY_REVISION);
            canonical.Append("|orientation-stream|").Append(HiddenObjectOrientationSnapshot.RANDOM_STREAM_REVISION);
            for(int f=0;f<(int)HiddenObjectSetting.Count;f++){HiddenObjectGeometry.Append(canonical,settings[(HiddenObjectSetting)f]);canonical.Append(settings.Source((HiddenObjectSetting)f)).Append('|');}
            return canonical;
        }

        private static IEnumerable<bool> CaptureItems(HiddenObjectPlan plan,HiddenObjectLevel level,HiddenObjectItem[] items,HiddenObjectLayoutLedger ledger,Action<string> capturePhase)
        {
            long bytes=0;
            var catalog=level.Catalog;var settings=plan.Settings;var viewport=plan.Viewport;
            void Check(bool c,string code,string field,string reason)=>plan.Require(c,code,field,reason);
            // Stable ID order decouples all streams from catalog/pool presentation order.
            capturePhase?.Invoke("adaptive/capture/item-list");yield return false;
            var ids=level.Pool.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            var frozenAssists=new Dictionary<(string resource,string seal),HiddenObjectAssist>();
            var frozenHits=new Dictionary<string,HiddenObjectHitShape>(StringComparer.Ordinal);
            yield return false;
            for(int i=0;i<items.Length;i++)
            {
                capturePhase?.Invoke("adaptive/capture/item-range");
                var it=catalog.Items.FirstOrDefault(x=>x.Id==ids[i]);Check(it!=null,"ItemMissing","pool/"+ids[i],"物品库未登记");
                ledger?.Visit(it.HitShape==null?128:128+it.HitShape.ByteCount*4L,"adaptive/capture/freeze-seal-copy");
                yield return false;
                capturePhase?.Invoke("adaptive/capture/item-orientation");
                try{it.Orientation.Resolve(it.Rotation,settings[HiddenObjectSetting.Rotation],level.RotationDifficultyPolicy);}
                catch(HiddenObjectDiagnostic error){throw new HiddenObjectDiagnostic(error.Code,level.Id,"item/"+it.Id+"/"+error.Field,error.Reason){Details=error.Details};}
                Check(it.Sprite!=null&&it.GeometryCertified,"GeometryNeedsBake","item/"+it.Id,"请在制作草稿中烘焙并认证可见几何");
                Check(it.BakeMaxScale>0&&it.BakeError*it.Size*it.ScaleRange.y/it.BakeMaxScale*viewport.LogicalPixelsPerWorld/it.BakeLogicalPixelsPerWorld<=2,"GeometryNeedsBake","item/"+it.Id,"尺寸/最大缩放或世界像素比变化后请重新认证，误差不能超过2px");
                yield return false;
                capturePhase?.Invoke("adaptive/capture/resource-signature");
                Check(ResourceValidator==null||ResourceValidator(it),"GeometrySignatureChanged","item/"+it.Id,"Sprite导入资源已变化，请重新烘焙");
                Check(it.Weight is >0 and <=10000&&float.IsFinite(it.Size)&&it.Size>0&&float.IsFinite(it.Rotation)&&it.Rotation is >=0 and <=180&&it.Tags.All(catalog.Tags.Contains),"ItemInvalid","item/"+it.Id,"检查权重、尺寸、旋转与标签");
                Check(it.Contours.Count<=16&&it.Contours.Sum(c=>c.Points.Count)<=512&&it.Contours.All(c=>c.Points.Count>=3&&c.Points.All(p=>float.IsFinite(p.x)&&float.IsFinite(p.y))&&Mathf.Abs(HiddenObjectGeometry.Area(c.Points))>1e-6f&&HiddenObjectGeometry.IsSimple(c.Points)),"OutlineInvalid","item/"+it.Id,"轮廓退化、超预算或非有限");
                Check(float.IsFinite(it.ScaleRange.x)&&float.IsFinite(it.ScaleRange.y)&&it.ScaleRange.x>0&&it.ScaleRange.y>=it.ScaleRange.x,"TransformRangeInvalid","item/"+it.Id,"缩放范围非法");
                yield return false;
                capturePhase?.Invoke("adaptive/capture/geometry-seal");
                Check(it.VerifyGeometry(),"GeometrySealInvalid","item/"+it.Id,"认证后几何数据已变化，请重新烘焙；不能用较小Collider冒充像素覆盖");
                yield return false;
                capturePhase?.Invoke("adaptive/capture/item-freeze");
                long extra=it.AssistBytes;
                if(extra>0)
                {
                    long work=checked(extra*16+it.HitShape.ByteCount*4L);
                    ledger?.Visit(work,"adaptive/capture/assist");
                    plan.AssistWork+=work;
                }
                Check(it.VerifyAssist(),"AssistSealInvalid","item/"+it.Id,"辅助数据缺失或与来源不符，请检查配置并重新烘焙");
                bool fresh=!frozenHits.TryGetValue(it.ResourceSignature,out var sharedHit);
                Check(fresh||sharedHit.SameSource(it.HitShape),"HitShapeSourceConflict","item/"+it.Id,"相同资源的原生点击数据不一致");
                var key=(it.ResourceSignature,it.AssistSeal);
                bool duplicate=frozenAssists.TryGetValue(key,out var sharedAssist);
                long hitBytes=it.HitShape.ByteCount;
                long meshBytes=256L+8L*it.HitShape.MeshVertices.Length+4L*it.HitShape.MeshTriangles.Length;
                bytes=checked(bytes+(fresh?hitBytes:0)+(duplicate?0:extra));
                Check(FitsHitBudget(bytes),"HitShapeBudgetExceeded","catalog/hitShapes","去重Alpha和辅助数据超过32MiB");
                plan.HitDataBytes=bytes;
                plan.GeometryOwnedBytes=checked(plan.GeometryOwnedBytes+hitBytes+meshBytes+extra+
                    (fresh?hitBytes+meshBytes:0)+(duplicate?it.AssistSettings.Bytes:extra));
                Check(plan.LayoutMode!=HiddenObjectLayoutMode.AdaptiveLegacy||plan.GeometryOwnedBytes<=64L*1024*1024,
                    "AdaptiveMemoryBudget","catalog/hitShapes","源、冻结与网格容量超过64MiB");
                if(fresh)frozenHits[it.ResourceSignature]=sharedHit=it.HitShape.Freeze();
                if(it.HasAssist&&!duplicate)frozenAssists[key]=sharedAssist=it.AssistData.Copy();
                var groups=it.SimilarityGroups.ToList();
                if(catalog.PropertySchema==0)
                {foreach(var definition in catalog.TagDefinitions)if(definition.Category!=HiddenObjectTagCategory.Other&&(catalog.SimilarityCategoryMask&(1<<(int)definition.Category))!=0&&it.HasTag(definition.Id))groups.Add("tag/"+(int)definition.Category+"/"+definition.Id);}
                else foreach(var definition in plan.Properties.Definitions)if(it.HasProperty(definition.Id))
                {var group=plan.Properties.Groups.FirstOrDefault(g=>g.Id==definition.GroupId);if(group!=null&&group.UseForSimilarity)groups.Add(group.LegacyCategory!=HiddenObjectTagCategory.Other?"tag/"+(int)group.LegacyCategory+"/"+definition.Id:"property/"+group.Id+"/"+definition.Id);}
                items[i]=it.Freeze(sharedHit,groups.Distinct(StringComparer.Ordinal).OrderBy(g=>g,StringComparer.Ordinal).ToArray(),sharedAssist);
                yield return false;
            }
            Check(bytes<=32*1024*1024,"HitShapeBudgetExceeded","catalog/hitShapes","去重alpha数据超过32MiB");
        }

        private static long TaskSourceCost(HiddenObjectTask task)
        {
            long cost=1024+(task.Id?.Length??0)*12L+(task.Title?.Length??0)*12L;
            if(task.Condition!=null)foreach(var node in task.Condition.Nodes)
            {cost+=512+((node.Id?.Length??0)+(node.Kind?.Length??0))*12L;foreach(var p in node.Parameters)cost+=128+((p.Name?.Length??0)+(p.Text?.Length??0))*12L;foreach(string child in node.Children)cost+=64+(child?.Length??0)*12L;}
            return cost;
        }
        private static string TaskSourceToken(HiddenObjectTask task,HiddenObjectLayoutLedger ledger)
        {ledger?.Visit(TaskSourceCost(task),"adaptive/capture/task-source-guard");return JsonUtility.ToJson(task);}
        private static IEnumerable<bool> CaptureTask(HiddenObjectPlan plan,HiddenObjectLevel level,int i,HiddenObjectItem[] items,EmberConditionCatalog<HiddenObjectItem> conditions,HashSet<string> taskIds,StringBuilder canonical,Action<HiddenObjectTaskPlan> complete,HiddenObjectLayoutLedger ledger=null,Action<string> capturePhase=null,Action<Action> sourceGuard=null)
        {
            var catalog=level.Catalog;var settings=plan.Settings;
            void Check(bool c,string code,string field,string reason)=>plan.Require(c,code,field,reason);
                var task=level.Tasks[i];Check(task!=null&&!string.IsNullOrWhiteSpace(task.Id)&&taskIds.Add(task.Id)&&task.Count>0&&task.Group>=0&&float.IsFinite(task.Reward)&&task.Reward>=0,"TaskInvalid","tasks/"+i,"需求正数、ID唯一、组号和奖励非负");
                // Tokens, compiled tree, bounded depth-8 labels, details and temporary joins.
                long captureUpper=checked(TaskSourceCost(task)*32L+65536L);
                Check(plan.CaptureOwnedBytesUpper+captureUpper<=8L*1024*1024,"TaskMemoryBudget","tasks/capture","Task capture capacity exceeded");
                ledger?.Visit(captureUpper,"adaptive/capture/task-capacity");plan.CaptureOwnedBytesUpper+=captureUpper;
                string sourceToken=TaskSourceToken(task,ledger);
                sourceGuard?.Invoke(()=>{if(sourceToken!=TaskSourceToken(task,ledger))throw new HiddenObjectDiagnostic("TaskSourceChanged",level.Id,"task/"+task.Id,"Task changed during capture");});
                capturePhase?.Invoke("adaptive/capture/task-compile");yield return ledger!=null;
                EmberConditionPlan<HiddenObjectItem> compiled;
                try{ValidateTree(task.Condition);compiled=conditions.Compile(task.Condition);}catch(Exception e){throw new HiddenObjectDiagnostic("ConditionInvalid",level.Id,"tasks/"+task.Id,e.Message);}
                yield return ledger!=null;
                capturePhase?.Invoke("adaptive/capture/task-match");
                ledger?.Visit(items.Length*3L,"adaptive/capture/task-match-source-zero");
                var matches=new bool[items.Length];
                for(int n=0;n<items.Length;n++){matches[n]=compiled.Evaluate(items[n]);yield return false;}
                Check(matches.Any(x=>x),"TaskNoCandidates","tasks/"+task.Id,"物品池无匹配种类");
                yield return false;
                capturePhase?.Invoke("adaptive/capture/task-presentation");
                HiddenObjectTaskPresentationPlan presentation=null;
                foreach(var step in HiddenObjectTaskPresentationPlan.CaptureSteps(task,plan.Properties,compiled,ledger,value=>presentation=value))yield return step;
                yield return false;capturePhase?.Invoke("adaptive/capture/task-freeze");
                complete(new HiddenObjectTaskPlan(task,matches,compiled.Description,settings[HiddenObjectSetting.RewardMultiplier],presentation));
                if(catalog.PropertySchema==1||task.Icon!=null||task.ShowSpecifiedItemIcon)presentation.AppendCanonical(canonical);
                canonical.Append('|').Append(task.Id).Append('|').Append(task.Title).Append('|').Append(task.Count).Append('|').Append(task.Group).Append('|').Append(JsonUtility.ToJson(task.Condition));HiddenObjectGeometry.Append(canonical,task.Reward);
                yield return false;
        }

        private static IEnumerable<bool> Compose(HiddenObjectPlan plan,HiddenObjectItem[] items,HiddenObjectTaskPlan[] tasks,List<int> inventory,int[] counts,int total,HiddenObjectLayoutLedger ledger=null)
        {
            var settings=plan.Settings;int deficit=total-inventory.Count;
            var candidates=Enumerable.Range(0,items.Length).Where(i=>tasks.All(t=>!t.Matches[i])).ToArray();
            plan.Require(deficit==0||candidates.Length>0,"DistractorMissing","pool","需要全队列之外的干扰候选");
            if(deficit==0)yield break;
            int cap=(int)settings[HiddenObjectSetting.RepeatCap],distinct=Math.Min(deficit,(int)settings[HiddenObjectSetting.DistinctDistractors]);
            plan.Require(candidates.Length>=distinct&&candidates.Length*cap>=deficit,"DistractorCapacity","pool/repeatCap","候选="+candidates.Length+"，每种上限="+cap+"，干扰需求="+deficit+"，最少种类="+distinct);
            bool Similar(int k)=>items[k].SimilarityGroups.Count>0&&Enumerable.Range(0,items.Length).Any(t=>tasks.Any(task=>task.Matches[t])&&t!=k&&items[k].SimilarityGroups.Intersect(items[t].SimilarityGroups,StringComparer.Ordinal).Any());
            var similar=Enumerable.Range(0,items.Length).Select(Similar).ToArray();int similarRequired=Mathf.RoundToInt(deficit*settings[HiddenObjectSetting.SimilarFraction]);
            plan.Require(candidates.Count(k=>similar[k])*cap>=similarRequired&&candidates.Count(k=>!similar[k])*cap>=deficit-similarRequired,"SimilarityUnavailable","similarFraction/pool","相似或非相似候选容量不足");
            var lower=new int[3];var upper=new int[3];var classCounts=new int[3];
            foreach(int k in inventory)classCounts[(int)items[k].SizeClass]++;
            for(int c=0;c<3;c++)
            {
                float ratio=settings[(HiddenObjectSetting)((int)HiddenObjectSetting.SmallRatio+c)],tol=settings[HiddenObjectSetting.MixTolerance];
                lower[c]=Math.Max(0,Mathf.CeilToInt(total*(ratio-tol)-.0001f));upper[c]=Math.Min(total,Mathf.FloorToInt(total*(ratio+tol)+.0001f));
                plan.Require(classCounts[c]<=upper[c]&&classCounts[c]+candidates.Count(k=>(int)items[k].SizeClass==c)*cap>=lower[c],"SizeMixConflict","size/"+c,"供给或候选容量与大小配额冲突");
            }
            var cells=new int[3,2];foreach(int k in candidates)cells[(int)items[k].SizeClass,similar[k]?1:0]+=cap;
            var capacity=new HiddenObjectCompositionCapacity();
            plan.Require(capacity.Feasible(deficit,similarRequired,classCounts,lower,upper,cells),"SizeMixConflict","size/similarity/repeatCap","大小、相似和重复配额的联合容量不足；各单项容量可满足但无法共同组成完整清单");
            // Prefer exact preset centers when jointly feasible; range bounds remain the public contract.
            if(!settings.Legacy)
            {
                var goal=new int[3];for(int c=0;c<3;c++)goal[c]=Math.Max(classCounts[c],Mathf.Clamp(Mathf.FloorToInt(total*settings[(HiddenObjectSetting)((int)HiddenObjectSetting.SmallRatio+c)]),lower[c],upper[c]));
                for(int pass=0;pass<1024&&goal.Sum()!=total;pass++)
                {
                    bool add=goal.Sum()<total;int best=-1;float score=float.MinValue;
                    for(int c=0;c<3;c++)if(add?goal[c]<upper[c]:goal[c]>Math.Max(lower[c],classCounts[c]))
                    {float value=(total*settings[(HiddenObjectSetting)((int)HiddenObjectSetting.SmallRatio+c)]-goal[c])*(add?1:-1);if(value>score){score=value;best=c;}}
                    if(best<0)break;goal[best]+=add?1:-1;
                }
                if(goal.Sum()==total&&capacity.Feasible(deficit,similarRequired,classCounts,goal,goal,cells)){Array.Copy(goal,lower,3);Array.Copy(goal,upper,3);}
            }
            int sim=0;var used=new HashSet<int>();var distractorCounts=new int[items.Length];var random=new HiddenObjectRandom(plan.Seed,0x92537731);
            var feasible=new List<int>();
            for(int n=0;n<deficit;n++)
            {
                ledger?.Visit(512L+candidates.Length*256L,"adaptive/capture/composition-upper");
                feasible.Clear();int remaining=deficit-n-1;
                foreach(int k in candidates)
                {
                    int c=(int)items[k].SizeClass;
                    if(distractorCounts[k]>=cap||classCounts[c]>=upper[c]||similar[k]&&sim>=similarRequired||!similar[k]&&n-sim>=deficit-similarRequired)continue;
                    if(distinct-used.Count==deficit-n&&used.Contains(k))continue;
                    classCounts[c]++;distractorCounts[k]++;cells[c,similar[k]?1:0]--;
                    int newSim=sim+(similar[k]?1:0),neededSim=similarRequired-newSim;
                    bool ok=capacity.Feasible(remaining,neededSim,classCounts,lower,upper,cells);
                    ok&=used.Count+(used.Contains(k)?0:1)+Math.Min(remaining,candidates.Count(j=>!used.Contains(j)&&j!=k&&distractorCounts[j]<cap&&classCounts[(int)items[j].SizeClass]<upper[(int)items[j].SizeClass]&&(similar[j]?neededSim>0:remaining-neededSim>0)))>=distinct;
                    classCounts[c]--;distractorCounts[k]--;cells[c,similar[k]?1:0]++;if(ok)feasible.Add(k);
                }
                plan.Require(feasible.Count>0,"CompositionBudgetExhausted","composition/"+n,"联合配额有界构造无可行候选；检查大小/相似/重复限制");
                // Prefer deficient classes while preserving weighted diversity inside those classes.
                int maxNeed=feasible.Max(k=>lower[(int)items[k].SizeClass]-classCounts[(int)items[k].SizeClass]);
                if(maxNeed>0)feasible.RemoveAll(k=>lower[(int)items[k].SizeClass]-classCounts[(int)items[k].SizeClass]<maxNeed);
                if(!settings.Legacy)
                {
                    int Need(int k)=>Mathf.RoundToInt(total*settings[(HiddenObjectSetting)((int)HiddenObjectSetting.SmallRatio+(int)items[k].SizeClass)])-classCounts[(int)items[k].SizeClass];
                    int desired=feasible.Max(Need);if(desired>0)feasible.RemoveAll(k=>Need(k)<desired);
                }
                int selected=Pick(feasible,items,counts,settings[HiddenObjectSetting.RepeatPenalty],ref random);inventory.Add(selected);counts[selected]++;distractorCounts[selected]++;classCounts[(int)items[selected].SizeClass]++;if(similar[selected])sim++;cells[(int)items[selected].SizeClass,similar[selected]?1:0]--;used.Add(selected);
                yield return false;
            }
            plan.Require(sim==similarRequired&&used.Count>=distinct&&Enumerable.Range(0,3).All(c=>classCounts[c]>=lower[c]&&classCounts[c]<=upper[c]),"CompositionBudgetExhausted","composition/final","最终组成约束未满足");
        }

        internal void Finish()=>FinishWithLedger(null);
        internal void FinishWithLedger(Action<long> fee)
        {
            var b=new StringBuilder(ContentHash).Append('|').Append(AlgorithmVersion).Append('|').Append(Seed);
            if(LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy){HiddenObjectGeometry.Append(b,Region.position);HiddenObjectGeometry.Append(b,Region.size);}
            foreach(var s in Spawns){fee?.Invoke(32L+Items[s.ItemIndex].Id.Length);b.Append('|').Append(s.InstanceId).Append('|').Append(Items[s.ItemIndex].Id).Append('|');HiddenObjectGeometry.Append(b,s.Position);HiddenObjectGeometry.Append(b,s.Rotation);HiddenObjectGeometry.Append(b,s.Scale);HiddenObjectGeometry.Append(b,s.BaseAngle);HiddenObjectGeometry.Append(b,s.JitterAngle);b.Append(s.OrientationChoice).Append((int)s.VisualRole).Append(s.EffectRecipeIndex);HiddenObjectGeometry.Append(b,s.MotionPadding);b.Append(s.SelectedProposal);HiddenObjectGeometry.Append(b,s.FirstProposalAngle);}
            if(LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy&&AdaptiveReport!=null)
            {
                b.Append("|adaptive-provenance|").Append(AdaptiveReport.BaseCount);
                foreach(var g in AdaptiveReport.Growths)
                {fee?.Invoke(256);HiddenObjectGeometry.Append(b,g.before.position);HiddenObjectGeometry.Append(b,g.before.size);HiddenObjectGeometry.Append(b,g.after.position);HiddenObjectGeometry.Append(b,g.after.size);b.Append('|').Append(g.instance).Append('|').Append(g.oldProposals).Append('|').Append(g.newProposals).Append('|').Append(g.oldAccepted).Append('|').Append(g.newAccepted);}
                foreach(var f in AdaptiveReport.Fill)
                {fee?.Invoke(128);b.Append('|').Append(f.pass).Append('|').Append(f.beforeCount).Append('|').Append(f.afterCount).Append('|').Append(f.rolledBack);HiddenObjectGeometry.Append(b,f.beforeMaximum);HiddenObjectGeometry.Append(b,f.afterMaximum);HiddenObjectGeometry.Append(b,f.beforeSum);HiddenObjectGeometry.Append(b,f.afterSum);}
            }
            fee?.Invoke(2L*b.Length);PlanHash=CryptographyUtils.GetMD5(b.ToString());
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public HiddenObjectContinuityReport ValidateViewport(HiddenObjectViewportSpec actual)
        {
            using var job=new HiddenObjectViewportValidationJob(this,actual);
            while(!job.Step(int.MaxValue,double.MaxValue)){}return job.Result;
        }
        public void ValidateResources()
        {Require(EffectRecipeSignature==HiddenObjectEffects.RecipeSignature(EffectRecipe),"EffectDefinitionInvalid","effects/recipe","冻结Recipe被修改");Require((!_hadEffectDefinition||_effectDefinition!=null)&&EffectDependencySignature==HiddenObjectEffects.DefinitionSignature(_effectDefinition),"EffectDependencyChanged","effects/definition","效果依赖磁盘/内存已变化，请重新生成");Require(Properties==null||Properties.ResourcesValid(),"PropertyResourceChanged","properties/resources","属性图标或例子资源已变化，请重新生成");foreach(var task in Tasks)Require(task.Presentation==null||task.Presentation.ResourcesValid(),"PropertyResourceChanged","tasks/"+task.Id+"/presentation","任务展示资源已变化，请重新生成");foreach(var item in Items)Require(item.Sprite!=null&&item.VerifyAssist()&&(ResourceValidator==null||ResourceValidator(item)),"GeometrySignatureChanged","item/"+item.Id,"资源导入身份已变化，请返回选关重新烘焙配置");}
        [HasGC] public static HiddenObjectPlan Generate(HiddenObjectLevel level,int seed)
            =>Generate(level,seed,null);
        [HasGC] public static HiddenObjectPlan Generate(HiddenObjectLevel level,int seed,HiddenObjectEntryOptions options)
        {using var job=new HiddenObjectGenerationJob(level,seed,options);while(!job.Step(int.MaxValue,double.MaxValue)){}return job.Result;}
        [HasGC] public static async Cysharp.Threading.Tasks.UniTask<HiddenObjectPlan> GenerateAsync(HiddenObjectLevel level,int seed,System.Threading.CancellationToken cancellation=default)
            =>await GenerateAsync(level,seed,null,cancellation);
        [HasGC] public static async Cysharp.Threading.Tasks.UniTask<HiddenObjectPlan> GenerateAsync(HiddenObjectLevel level,int seed,HiddenObjectEntryOptions options,System.Threading.CancellationToken cancellation)
        {
            using var job=new HiddenObjectGenerationJob(level,seed,options);
            while(!job.Step(4096,4)){cancellation.ThrowIfCancellationRequested();await Cysharp.Threading.Tasks.UniTask.Yield(Cysharp.Threading.Tasks.PlayerLoopTiming.Update,cancellation);}
            cancellation.ThrowIfCancellationRequested();return job.Result;
        }
        [HasGC]
        private static EmberConditionCatalog<HiddenObjectItem> FrozenConditions(HiddenObjectPropertySnapshot frozen)
        {
            EmberConditionLeaf<HiddenObjectItem> Leaf(string kind,string title,bool tag)=>new(kind,title,new[]{new EmberConditionParameterSpec("id","稳定ID",EmberConditionValueKind.Text)},parameters=>
            {string id=parameters[0].Text;if(string.IsNullOrWhiteSpace(id)||!(tag?frozen.HasDefinition(id):frozen.HasItem(id)))throw new ArgumentException("未知"+title+" ID："+id+"；先在物品库登记");return (item,trace)=>new EmberConditionSample(tag?item.HasTag(id):item.Id==id);},p=>title+" "+p[0].Text);
            return new EmberConditionCatalog<HiddenObjectItem>(Leaf("item","指定物品",false),Leaf("tag","标签",true));
        }
        public static EmberConditionCatalog<HiddenObjectItem> Conditions(HiddenObjectCatalog catalog)
        {
            EmberConditionLeaf<HiddenObjectItem> Leaf(string kind, string title, bool tag) => new(kind, title,
                new[] { new EmberConditionParameterSpec("id", "稳定ID", EmberConditionValueKind.Text) },
                parameters =>
                {
                    string id = parameters[0].Text;
                    if (string.IsNullOrWhiteSpace(id) || !(tag ? catalog.Tags.Contains(id) : catalog.Items.Any(i => i.Id == id)))
                        throw new ArgumentException("未知" + title + " ID：" + id + "；先在物品库登记");
                    return (item, trace) => new EmberConditionSample(tag ? item.HasTag(id) : item.Id == id);
                }, p => title + " " + p[0].Text);
            return new EmberConditionCatalog<HiddenObjectItem>(Leaf("item", "指定物品", false), Leaf("tag", "标签", true));
        }

        internal static void ValidateTree(EmberConditionExpression expression)
        {
            if (expression == null || expression.Nodes.Count > 64) throw new ArgumentException("条件缺失或超过64节点");
            var map = expression.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
            var visited = new HashSet<string>();
            void Walk(string id, int depth)
            {
                if (depth > 8 || !map.TryGetValue(id, out var node) || !visited.Add(id)) throw new ArgumentException("条件超过8层、含环或缺节点");
                if (node.Kind == "true") throw new ArgumentException("任务须有物品/标签条件");
                foreach (var child in node.Children) Walk(child, depth + 1);
            }
            Walk(expression.Root, 1);
        }

        [HasGC]
        public static EmberConditionExpression ItemCondition(string id) => new("root", new EmberConditionNode("root", "item",
            new[] { new EmberConditionParameter("id", EmberConditionValueKind.Text, text: id) }));
        [HasGC]
        public static EmberConditionExpression TagCondition(string id) => new("root", new EmberConditionNode("root", "tag",
            new[] { new EmberConditionParameter("id", EmberConditionValueKind.Text, text: id) }));

        [HasGC]
        public static IReadOnlyList<HiddenObjectItem> MatchingItems(HiddenObjectLevel level, int task)
        {
            ValidateTree(level.Tasks[task].Condition);
            var compiled = Conditions(level.Catalog).Compile(level.Tasks[task].Condition);
            return Array.AsReadOnly(level.Catalog.Items.Where(i => level.Pool.Contains(i.Id) && compiled.Evaluate(i)).ToArray());
        }

        #endregion
    }
}
