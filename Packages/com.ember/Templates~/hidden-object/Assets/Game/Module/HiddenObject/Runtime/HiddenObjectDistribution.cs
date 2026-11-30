using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    [Serializable]
    internal sealed class HiddenObjectLayoutFailure
    {
        public int round,instance,placed,band,forcedNeighbour,candidates,repairs,geometryRejects,neighbourRejects,acceptedCandidates,lastConflict;
        public string item;
        public bool representative;
        public float domainX,domainY,domainWidth,domainHeight,coverage,safeOccupancy,lastDistance;
        public int[] representativeIds,representativeBands,neighbours,neighbourRejectsByRepresentative;
        public float[] representativeX,representativeY;
    }
    [Serializable] internal sealed class HiddenObjectLayoutFailures { public HiddenObjectLayoutFailure[] rounds; }
    public readonly struct HiddenObjectBspLeaf
    {
        public Rect Region { get; }
        public float Weight { get; }
        public int Quota { get; }
        public int Actual { get; }
        public int Depth { get; }
        public float VisibleCoverage { get; }
        internal HiddenObjectBspLeaf(Rect region,float weight,int quota,int actual,int depth,float visibleArea){Region=region;Weight=weight;Quota=quota;Actual=actual;Depth=depth;VisibleCoverage=visibleArea/(region.width*region.height);}
    }
    public sealed class HiddenObjectDistributionReport
    {
        public IReadOnlyList<HiddenObjectBspLeaf> Leaves { get; internal set; }
        public IReadOnlyList<int> TargetBands { get; internal set; }
        public IReadOnlyList<int> FirstScreen { get; internal set; }
        public IReadOnlyList<int> Neighbours { get; internal set; }
        public int BspNodes { get; internal set; }
        public IReadOnlyList<Rect> SearchZones {get;internal set;}
        public IReadOnlyList<float> SearchZoneCoverage {get;internal set;}
        public int BuiltAngleVariants {get;internal set;}
        public double ShapeConstructionMilliseconds {get;internal set;}
        public int ContinuityRepairs {get;internal set;}
        public int ContinuityValidations {get;internal set;}
        public float FirstAngleAcceptanceFraction {get;internal set;}
        public int CrossLeafCount { get; internal set; }
        public int LayoutRounds { get; internal set; }
        public int LocalRepairs { get; internal set; }
        public int RelaxationSweeps { get; internal set; }
        public int RelocatedItems { get; internal set; }
        public long EdgePairs { get; internal set; }
        public float SafeOccupancyEstimate { get; internal set; }
        public float LocalCoverageCV { get; internal set; }
        public float LeafCoverageCV { get; internal set; }
        public float NonEmptyBandCoverageCV { get; internal set; }
        public float MinimumDistance { get; internal set; }
        public float VisibleAreaP90P10 { get; internal set; }
        public float VisibleAreaP10 {get;internal set;}
        public float VisibleAreaP90 {get;internal set;}
        public float VisibleAreaMaximum {get;internal set;}
        public float AspectP90 { get; internal set; }
        public float EmptyCellFraction { get; internal set; }
        public float LargestEmptyBlockFraction { get; internal set; }
        public float SoftWhiteSpaceOccupiedFraction { get; internal set; }
        public float PaddingP50 { get; internal set; }
        public float PaddingP95 { get; internal set; }
        public double FinalValidationMilliseconds { get; internal set; }
    }

    internal sealed partial class HiddenObjectDistribution
    {
        #region 内部参数
        private readonly HiddenObjectPlan _plan;
        private readonly List<int> _inventory;
        private readonly HiddenObjectSpawn[] _spawns;
        private readonly Vector2[][][] _local,_world;
        private readonly Rect[] _bounds;
        private readonly HiddenObjectShape[] _shapes;
        private int[] _band,_representatives,_uniqueRepresentatives,_neighbourOf;
        private readonly int[] _repairCounts;
        private readonly Variant[][] _variants;
        private readonly HiddenObjectOrientationChoice[][] _proposals;
        private readonly float[] _priorityFootprints;
        private HiddenObjectContinuity _continuity;
        private HiddenObjectPlacementGuide _placementGuide;
        private float _initialContinuityEmpty;private int _initialBadWindows;
        private int _continuityRepairs,_continuityValidations;
        private int _builtVariants;
        private double _shapeMilliseconds;
        private string _stage="initialization";
        internal string CurrentStage=>_stage;
        private long _stageEdgeStart;
        private readonly List<StageUse> _stageUse=new();
        private StageUse _currentStage;
        [Serializable] private sealed class StageUse {public string name;public int candidates;public long edges;}
        private void Stage(string stage)
        {
            if(_stage==stage&&_currentStage!=null)return;
            if(_currentStage!=null)_currentStage.edges+=_edgePairs-_stageEdgeStart;
            _stage=stage;_stageEdgeStart=_edgePairs;_currentStage=_stageUse.FirstOrDefault(s=>s.name==stage);
            if(_currentStage==null){_currentStage=new StageUse{name=stage};_stageUse.Add(_currentStage);}
        }
        private int Charge(int amount=1)
        {
            _plan.Require(_attempts<=_candidateBudget-amount,"LayoutBudgetExhausted","candidateBudget","stage="+_stage+"，已用="+_attempts+"，请求="+amount+"，上限="+_candidateBudget+"；未证明不可装");
            _globalLedger?.Candidate(amount);_attempts+=amount;if(_currentStage!=null)_currentStage.candidates+=amount;return _attempts;
        }
        private readonly List<AngleAttempt> _angleAttempts=new();
        private sealed class Variant {public Vector2[][] local;public HiddenObjectShape shape;}
        [Serializable] private sealed class AngleAttempts {public AngleAttempt[] attempts;}
        [Serializable] private sealed class AngleAttempt {public int instance,round,proposal,geometryRejects,neighbourRejects;public float angle;public string result;}
        private readonly float[] _areas,_radii,_padding,_nativeAxes;
        private float _maxPadding;
        private readonly List<(Vector2 center,Vector2 axes)> _whiteSpaces=new();
        private float _medianDiameter;
        private readonly bool[] _target,_placed;
        private readonly List<(Rect rect,float weight,int depth)> _leaves=new();
        private readonly Dictionary<(int,int),List<int>> _grid=new();
        private readonly HashSet<int> _near=new();
        private readonly List<int> _placedIds=new();
        private readonly Dictionary<int,Vector2> _repairHints=new();
        private readonly int _bandCount;
        private readonly float _spacing;
        private readonly HiddenObjectSearchZones _zones;
        private int[] _quota,_actual,_order;
        private float[] _areaQuota,_actualArea;
        private readonly List<int> _candidateAnchors=new();
        private int _attempts,_rounds;
        private int _repairs,_totalRepairs;
        private int _atomicAttempts,_atomicSuccesses;
        private bool _atomicSucceeded;
        private int _relaxationSweeps;
        private int _relocatedItems;
        private readonly List<NeighbourMoveTrace> _neighbourMoves=new();
        [Serializable] private sealed class NeighbourMoveTrace {public int round,sweep,representative,instance;public float x,y,nextX,nextY;public int[] before,after;public bool moved;}
        private bool _relaxationSucceeded;
        private int _geometryRejects,_neighbourRejects,_acceptedCandidates,_lastConflict=-1;
        private float _lastDistance;
        private int[] _neighbourRejectsByRepresentative;
        private readonly List<HiddenObjectLayoutFailure> _failures=new();
        private long _edgePairs;
        private readonly long _edgeBudget;
        private readonly int _candidateBudget;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        internal HiddenObjectDistribution(HiddenObjectPlan plan,List<int> inventory)
        {
            _plan=plan;_inventory=inventory;int n=inventory.Count;_spawns=new HiddenObjectSpawn[n];_local=new Vector2[n][][];_world=new Vector2[n][][];_bounds=new Rect[n];_shapes=new HiddenObjectShape[n];_areas=new float[n];_radii=new float[n];_padding=new float[n];_nativeAxes=new float[n];_target=new bool[n];_placed=new bool[n];_band=Enumerable.Repeat(-1,n).ToArray();_neighbourOf=Enumerable.Repeat(-1,n).ToArray();
            _variants=new Variant[n][];_proposals=new HiddenObjectOrientationChoice[n][];_priorityFootprints=new float[n];
            _repairCounts=new int[n];_spacing=plan.Settings.Spacing;_candidateBudget=Math.Min((int)plan.Settings[HiddenObjectSetting.CandidateBudget],Math.Min(300000,n*256*3));_edgeBudget=(long)plan.Settings[HiddenObjectSetting.EdgeBudget];
            _zones=new HiddenObjectSearchZones(plan.ScrollFrame);_bandCount=_zones.Count;
        }
        private IEnumerable<bool> Initialize()
        {
            var plan=_plan;var inventory=_inventory;int n=_spawns.Length;var random=new HiddenObjectRandom(plan.Seed,0x4af209b7);float density=0,minPixels=float.MaxValue,minCore=float.MaxValue;
            var snapshots=plan.Items.Select(item=>item.Orientation.Resolve(item.Rotation,plan.Settings[HiddenObjectSetting.Rotation],plan.RotationDifficultyPolicy)).ToArray();
            for(int i=0;i<n;i++)
            {
                var item=plan.Items[inventory[i]];var snapshot=snapshots[inventory[i]];
                float low=Mathf.Max(item.ScaleRange.x,plan.Settings[HiddenObjectSetting.ScaleMin]),high=Mathf.Min(item.ScaleRange.y,plan.Settings[HiddenObjectSetting.ScaleMax]);
                if(item.ScaleRange.x==item.ScaleRange.y)low=high=item.ScaleRange.x;
                plan.Require(high>=low,"TransformRangeConflict","item/"+item.Id,"物品缩放范围与难度范围没有交集");
                float scale=item.Size*random.Between(low,high);int count=snapshot.Variable?(int)plan.Settings[HiddenObjectSetting.AngleProposals]:1;
                _proposals[i]=new HiddenObjectOrientationChoice[count];_variants[i]=new Variant[count];
                for(int k=0;k<count;k++)_proposals[i][k]=snapshot.Sample(plan.Seed,item.Id,i,k);
                var pose=_proposals[i][0];
                _padding[i]=HiddenObjectMotionEnvelope.PaddingForRecipe(HiddenObjectMotionEnvelope.Radius(item,HiddenObjectMotionEnvelope.Pivot(item),scale),plan.EffectRecipe);_maxPadding=Mathf.Max(_maxPadding,_padding[i]);
                foreach(var contour in item.Contours){_areas[i]+=Mathf.Abs(HiddenObjectGeometry.Area(contour.Points))*scale*scale;foreach(var point in contour.Points)_radii[i]=Mathf.Max(_radii[i],point.magnitude*scale);}
                var native=HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(item,Vector2.zero,0,scale));_nativeAxes[i]=native.height>native.width?90:0;
                foreach(var proposal in _proposals[i])
                {float a=proposal.Rotation*Mathf.Deg2Rad,c=Mathf.Abs(Mathf.Cos(a)),sn=Mathf.Abs(Mathf.Sin(a)),margin=_spacing+2*_padding[i];_priorityFootprints[i]=Mathf.Max(_priorityFootprints[i],(native.width*c+native.height*sn+margin)*(native.width*sn+native.height*c+margin));}
                float minScale=plan.EffectRecipe.Limits.Capture.ScaleMin*Mathf.Min(1,plan.EffectRecipe.Limits.PressScaleMin),authorScale=item.Size*low;
                var visibleBounds=item.HitShape.VisibleBoundsForLayout(_globalLedger);float pixels=Mathf.Min(visibleBounds.width,visibleBounds.height)*authorScale*minScale*plan.Viewport.LogicalPixelsPerWorld;
                float denominator=snapshot.WorstCoreDenominator(plan.EffectRecipe.Limits.Capture.RotationMax);
                float core=item.HitShape.CoreSide*authorScale*minScale/denominator*plan.Viewport.LogicalPixelsPerWorld;
                plan.Require(pixels>=32&&core>=20,"RotationClickSizeConflict","item/"+item.Id+"/rotationRange","全许可范围最坏短边="+pixels.ToString("F2")+"px，完整可点内核="+core.ToString("F2")+"px；所需内核world="+(20/plan.Viewport.LogicalPixelsPerWorld)+" / "+snapshot.Source+" / recipe="+plan.EffectRecipeSignature);
                minPixels=Mathf.Min(minPixels,pixels);minCore=Mathf.Min(minCore,core);density+=_areas[i];
                _target[i]=plan.Tasks.Any(t=>t.MatchesItem(inventory[i]));_spawns[i]=new HiddenObjectSpawn(i,inventory[i],Vector2.zero,pose.Rotation,_radii[i],scale,-1,pose.BaseAngle,pose.JitterAngle,pose.Choice,item.Orientation.VisualRole,_padding[i],0,0,pose.Rotation);
                SelectVariant(i,0);yield return false;
            }
            density/=plan.Region.width*plan.Region.height;plan.Density=density;plan.MinimumLogicalPixels=minPixels;plan.MinimumCorePixels=minCore;
            if(density<plan.Settings.Density.x||density>plan.Settings.Density.y)throw new HiddenObjectDiagnostic("DensityOutsideRange",plan.LevelId,"density/region/totalInstances","实际可见保守覆盖="+density.ToString("F4")+"，期望="+plan.Settings.Density+"；请显式调整实例数/范围"){ActualArea=density*plan.Region.width*plan.Region.height,InstanceCount=n};
            MakeBsp();MakeCompositionFields();AllocateTargets();
            // D11 owns its private window graph; the old donor/initial-guide path is not a default prepass.
            _representatives=new int[plan.Tasks.Count];
            for(int t=0;t<_representatives.Length;t++)
            {
                int preferred=FirstTask(t)?t%_bandCount:_bandCount==1?0:1+t%(_bandCount-1);bool future=!FirstTask(t);
                _representatives[t]=Enumerable.Range(0,n).Where(i=>plan.Tasks[t].MatchesItem(inventory[i])&&_band[i]>=0)
                    .OrderBy(i=>future&&_band[i]==0?1:0).ThenBy(i=>Math.Abs(_band[i]-preferred)).ThenBy(i=>i).First();
            }
            _uniqueRepresentatives=_representatives.Distinct().ToArray();
            _neighbourRejectsByRepresentative=new int[_uniqueRepresentatives.Length];
            int nextD=0;var distractors=Enumerable.Range(0,n).Where(i=>!_target[i]).OrderBy(i=>_areas[i]).ThenBy(i=>i).ToArray();
            foreach(int rep in _uniqueRepresentatives)for(int k=0;k<(int)plan.Settings[HiddenObjectSetting.NeighbourMin];k++)
            {plan.Require(nextD<distractors.Length,"TargetDistributionUnreachable","neighbourMin","干扰实例不足以构造代表目标邻域");_neighbourOf[distractors[nextD++]]=rep;}
            // Reserve only representative anchors and their mandatory neighbours; all remaining targets and distractors share the same largest-first order.
            _order=Enumerable.Range(0,n).OrderBy(i=>Array.IndexOf(_uniqueRepresentatives,i)>=0?0:_neighbourOf[i]>=0?1:_band[i]>=0?2:3).ThenByDescending(i=>SpatialFootprint(i)).ThenBy(i=>HiddenObjectRandom.Mix((uint)i^(uint)plan.Seed)).ToArray();
        }
        private void SelectVariant(int id,int proposal)
        {
            _plan.Require(!_placed[id],"LayoutVariantState","instance/"+id,"切换角度前必须撤去空间索引");
            var choice=_proposals[id][proposal];var variant=_variants[id][proposal];
            if(variant==null)
            {
                var watch=Stopwatch.StartNew();var geometry=HiddenObjectGeometry.Transform(_plan.Items[_inventory[id]],Vector2.zero,choice.Rotation,_spawns[id].Scale);
                _variants[id][proposal]=variant=new Variant{local=geometry,shape=new HiddenObjectShape(geometry)};_builtVariants++;_shapeMilliseconds+=watch.Elapsed.TotalMilliseconds;
            }
            _local[id]=variant.local;_shapes[id]=variant.shape;_world[id]=variant.local.Select(path=>new Vector2[path.Length]).ToArray();
            _spawns[id]=_spawns[id].WithOrientation(choice,proposal,_proposals[id][0].Rotation);
            var bounds=HiddenObjectGeometry.Bounds(variant.local);bounds.position+=_spawns[id].Position;_bounds[id]=bounds;
        }
        private void MakeBsp()
        {
            var random=new HiddenObjectRandom(_plan.Seed,0x881e30ab);int nodes=1;var pending=new Queue<(Rect rect,int depth)>();pending.Enqueue((_plan.Region,0));
            while(pending.Count>0)
            {
                var node=pending.Dequeue();var r=node.rect;float expected=_inventory.Count*r.width*r.height/(_plan.Region.width*_plan.Region.height);
                bool horizontal=r.width/r.height>1.35f||(r.width/r.height>.75f&&random.Unit()<.5f);
                float side=horizontal?r.width:r.height,minSide=horizontal?2.4f:2.1f;
                if(node.depth>=6||nodes+2>47||expected<=14||side<minSide*2.4f)
                {_leaves.Add((r,random.Between(1-_plan.Settings[HiddenObjectSetting.DensityVariation],1+_plan.Settings[HiddenObjectSetting.DensityVariation]),node.depth));continue;}
                float fraction=random.Between(.35f,.65f),cut=side*fraction;
                var a=r;var b=r;if(horizontal){a.width=cut;b.xMin=r.xMin+cut;}else{a.height=cut;b.yMin=r.yMin+cut;}
                pending.Enqueue((a,node.depth+1));pending.Enqueue((b,node.depth+1));nodes+=2;
            }
            _quota=new int[_leaves.Count];_actual=new int[_leaves.Count];_areaQuota=new float[_leaves.Count];_actualArea=new float[_leaves.Count];double sum=_leaves.Sum(l=>(double)l.rect.width*l.rect.height*l.weight);
            var fractions=new List<(int index,double fraction)>();int allocated=0;
            for(int i=0;i<_leaves.Count;i++){_areaQuota[i]=(float)(_areas.Sum()*_leaves[i].rect.width*_leaves[i].rect.height*_leaves[i].weight/sum);double q=_inventory.Count*_leaves[i].rect.width*_leaves[i].rect.height*_leaves[i].weight/sum;_quota[i]=(int)q;allocated+=_quota[i];fractions.Add((i,q-_quota[i]));}
            foreach(var f in fractions.OrderByDescending(f=>f.fraction).ThenBy(f=>f.index).Take(_inventory.Count-allocated))_quota[f.index]++;
        }
        private bool FirstTask(int t)=>_plan.Mode==HiddenObjectQueueMode.Grouped?_plan.Tasks[t].Group==0:t<_plan.Slots;
        private void AllocateTargets()
        {
            for(int t=0;t<_plan.Tasks.Count;t++)
            {
                var task=_plan.Tasks[t];var matches=Enumerable.Range(0,_spawns.Length).Where(i=>task.MatchesItem(_inventory[i])).ToArray();
                int first=FirstTask(t)&&!_plan.Settings.Legacy?Math.Min(task.Supply,Math.Max(1,Mathf.CeilToInt(task.Required*_plan.Settings[HiddenObjectSetting.FirstScreenFraction]))):0;
                foreach(int i in matches.Where(i=>_band[i]==0))if(first>0)first--;
                foreach(int i in matches.Where(i=>_band[i]<0).Take(first))_band[i]=0;
                int required=Math.Min(task.Supply,Math.Min(_bandCount,(int)_plan.Settings[HiddenObjectSetting.TargetBands]));
                for(int b=0;b<required;b++)
                {
                    // Overlapping tasks can already have enough distinct bands from earlier anchors.
                    // The hard contract is a minimum count, not this task's preferred band-id pattern.
                    if(matches.Where(i=>_band[i]>=0).Select(i=>_band[i]).Distinct().Count()>=required)break;
                    int offset=FirstTask(t)||_bandCount==1?0:1+t%(_bandCount-1);
                    int band=((required==1?0:Mathf.RoundToInt(b*(_bandCount-1f)/(required-1)))+offset)%_bandCount;
                    if(matches.Any(i=>_band[i]==band))continue;
                    int index=matches.Where(i=>_band[i]<0).DefaultIfEmpty(-1).First();
                    _plan.Require(index>=0,"TargetDistributionUnreachable","tasks/"+task.Id,"交集目标无法同时满足首屏/跨带锚点");_band[index]=band;
                }
            }
        }
        private Rect Domain(int i)
        {
            var r=_zones.LegalCenters(_band[i],HiddenObjectGeometry.Bounds(_local[i]),_spacing*.5f+_padding[i]);
            _plan.Require(r.width>0&&r.height>0,"LayoutCapacity","item/"+_plan.Items[_inventory[i]].Id,"物品完整轮廓不能置于要求的地图/搜索带");return r;
        }
        private int Leaf(Vector2 point)
        {for(int k=0;k<_leaves.Count;k++)if(_leaves[k].rect.Contains(point))return k;return _leaves.Count-1;}
        private void Nearby(Rect r)
        {
            _near.Clear();int x0=Mathf.FloorToInt((r.xMin-_spacing-2*_maxPadding)/2),x1=Mathf.FloorToInt((r.xMax+_spacing+2*_maxPadding)/2),y0=Mathf.FloorToInt((r.yMin-_spacing-2*_maxPadding)/2),y1=Mathf.FloorToInt((r.yMax+_spacing+2*_maxPadding)/2);
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)if(_grid.TryGetValue((x,y),out var ids))foreach(int i in ids)_near.Add(i);
        }
        private void AddGrid(int i)
        {var r=_bounds[i];for(int y=Mathf.FloorToInt(r.yMin/2);y<=Mathf.FloorToInt(r.yMax/2);y++)for(int x=Mathf.FloorToInt(r.xMin/2);x<=Mathf.FloorToInt(r.xMax/2);x++){if(!_grid.TryGetValue((x,y),out var ids))_grid[(x,y)]=ids=new List<int>();ids.Add(i);}}
        private float NeighbourRadius(int rep)=>Mathf.Sqrt(_areas[rep]/Mathf.PI)*4;
        private int Neighbours(int rep,Vector2? extra=null)
        {int n=0;float r=NeighbourRadius(rep);for(int i=0;i<_spawns.Length;i++)if(_placed[i]&&!_target[i]&&Vector2.Distance(_spawns[i].Position,_spawns[rep].Position)<=r)n++;if(extra.HasValue&&Vector2.Distance(extra.Value,_spawns[rep].Position)<=r)n++;return n;}
        private void MakeCompositionFields()
        {
            var field=new HiddenObjectRandom(_plan.Seed,0x38fed12);var diameter=_areas.Select(a=>2*Mathf.Sqrt(a/Mathf.PI)).OrderBy(x=>x).ToArray();_medianDiameter=diameter[diameter.Length/2];
            if(_plan.Settings[HiddenObjectSetting.WhiteSpaceStrength]<=0)return;
            if(_plan.ScrollMode!=HiddenObjectScrollMode.Horizontal)
            {for(int i=0;i<Math.Min(12,_zones.Count);i++){var r=_zones[i];_whiteSpaces.Add((new Vector2(field.Between(r.xMin+r.width*.2f,r.xMax-r.width*.2f),field.Between(r.yMin+r.height*.2f,r.yMax-r.height*.2f)),new Vector2(_medianDiameter*field.Between(.8f,1.5f),_medianDiameter*field.Between(.55f,1))));}return;}
            float window=_plan.Viewport.VisibleWorldWidth;int count=Math.Min(12,Mathf.CeilToInt(_plan.Region.width/window));
            for(int i=0;i<count;i++)_whiteSpaces.Add((new Vector2(Mathf.Min(_plan.Region.xMax-_medianDiameter,_plan.Region.xMin+(i+field.Between(.2f,.8f))*window),field.Between(_plan.Region.yMin+_plan.Region.height*.2f,_plan.Region.yMax-_plan.Region.height*.2f)),new Vector2(_medianDiameter*field.Between(.8f,1.5f),_medianDiameter*field.Between(.55f,1.0f))));
        }
        private float CompositionScore(int id,Vector2 point)
        {
            float score=0,windowArea=0,placedArea=0,nearest=float.MaxValue,halfWindow=_plan.Viewport.VisibleWorldWidth*.5f;
            foreach(var empty in _whiteSpaces){var p=point-empty.center;float q=p.x*p.x/(empty.axes.x*empty.axes.x)+p.y*p.y/(empty.axes.y*empty.axes.y);if(q<1)score-=(1-q)*.5f*_plan.Settings[HiddenObjectSetting.WhiteSpaceStrength];}
            foreach(int other in _placedIds)
            {
                placedArea+=_areas[other];var box=_bounds[other];
                if(_plan.ScrollMode==HiddenObjectScrollMode.Horizontal){float overlap=Mathf.Max(0,Mathf.Min(point.x+halfWindow,box.xMax)-Mathf.Max(point.x-halfWindow,box.xMin));windowArea+=_areas[other]*overlap/Mathf.Max(.001f,box.width);}
                else{var view=_plan.ScrollFrame.View(point);float w=Mathf.Max(0,Mathf.Min(view.xMax,box.xMax)-Mathf.Max(view.xMin,box.xMin)),h=Mathf.Max(0,Mathf.Min(view.yMax,box.yMax)-Mathf.Max(view.yMin,box.yMin));windowArea+=_areas[other]*w*h/Mathf.Max(.001f,box.width*box.height);}
                var delta=point-_spawns[other].Position;float radius=_radii[id]+_radii[other]+Clearance(id,other)+_medianDiameter;
                nearest=Mathf.Min(nearest,delta.magnitude-Mathf.Sqrt(_areas[other]/Mathf.PI));
                if(delta.sqrMagnitude>radius*radius)continue;
                if(_inventory[id]==_inventory[other])score-=.14f*(1-delta.magnitude/radius);
                if(_areas[id]<_areas[other]*.6f && _plan.Items[_inventory[other]].Orientation.VisualRole!=HiddenObjectVisualRole.SmallAccent)
                {
                    float angle=(_spawns[other].Rotation+_nativeAxes[other])*Mathf.Deg2Rad;
                    float side=Vector2.Dot(delta.normalized,new Vector2(Mathf.Cos(angle),Mathf.Sin(angle)));
                    if((HiddenObjectRandom.Mix((uint)other^(uint)_plan.Seed)&1)==0)side=-side;
                    score+=(side>0?-.18f*side:.12f*-side)*_plan.Settings[HiddenObjectSetting.WhiteSpaceStrength];
                }
            }
            if(_plan.Settings[HiddenObjectSetting.ContinuityEnabled]>0&&placedArea>0)
            {float expected=placedArea*(_plan.ScrollMode==HiddenObjectScrollMode.Horizontal?Mathf.Min(_plan.Region.width,halfWindow*2)/_plan.Region.width:Mathf.Min(_plan.Region.width,_plan.Viewport.VisibleWorldWidth)*Mathf.Min(_plan.Region.height,_plan.Viewport.VisibleWorldHeight)/(_plan.Region.width*_plan.Region.height));score+=Mathf.Clamp((expected-windowArea)/Mathf.Max(.001f,expected),-1,1)*.35f;}
            if(_plan.ScrollMode!=HiddenObjectScrollMode.Horizontal&&nearest<float.MaxValue)
                score+=.75f*Mathf.Clamp01(nearest/Mathf.Max(.01f,_medianDiameter*1.5f));
            return score;
        }
        private float SpatialFootprint(int id)
        {
            return _priorityFootprints[id];
        }
        private float Clearance(int i,int j)=>_spacing+_padding[i]+_padding[j];
        private int _safeBlocker=-1;
        private string _safeRejectKind;
        private bool Safe(int i,Vector2 position)
        {
            _safeBlocker=-1;_safeRejectKind=null;
            for(int p=0;p<_local[i].Length;p++)for(int v=0;v<_local[i][p].Length;v++)_world[i][p][v]=_local[i][p][v]+position;
            _bounds[i]=HiddenObjectGeometry.Bounds(_world[i]);Nearby(_bounds[i]);
            foreach(int j in _near)if(HiddenObjectGeometry.BoundsNear(_bounds[i],_bounds[j],Clearance(i,j)))
            {float distance=_shapes[i].Distance(_shapes[j],position,_spawns[j].Position,Clearance(i,j)+HiddenObjectGeometry.EPSILON,ref _edgePairs,_edgeBudget);_plan.Require(distance>=0,"GeometryBudgetExhausted","edgeBudget","几何边对预算="+_edgeBudget+"，候选="+_attempts);if(distance<Clearance(i,j)+HiddenObjectGeometry.EPSILON){_geometryRejects++;_safeBlocker=j;_safeRejectKind="geometry";_lastConflict=j;_lastDistance=distance;return false;}}
            if(!_target[i])for(int r=0;r<_uniqueRepresentatives.Length;r++)if(Neighbours(_uniqueRepresentatives[r],position)>_plan.Settings[HiddenObjectSetting.NeighbourMax]){_neighbourRejects++;_safeBlocker=_uniqueRepresentatives[r];_safeRejectKind="neighbour";_neighbourRejectsByRepresentative[r]++;return false;}
            _acceptedCandidates++;
            return true;
        }
        internal string FailureDetails()
        {
            SnapshotGlobalTrace();return JsonUtility.ToJson(new FailureSnapshot{globalBuild=_globalTrace,initialGuideRefinements=_initialGuideRefinements.ToArray(),initialGuideRefinementVisits=_placementGuide?.RefinementWork??0,initialGuideRefinementPairs=_placementGuide?.RefinementCompleted??0,initialGuideRefinementBudgetSkips=_placementGuide?.RefinementBudgetSkips??0,continuityFinalSafe=_continuityFinalSafe.ToArray(),nativeSourceQueries=_continuity?.NativeSourceQueries??0,nativeSourceCacheHits=_continuity?.NativeSourceCacheHits??0,nativeSourceVisits=_continuity?.NativeSourceWork??0,nativeSourceStops=_continuity?.NativeSourceStops??0,sourceWitnessVisits=_continuity?.SourceWitnessWork??0,sourceWitnessStops=_continuity?.SourceWitnessStops??0,continuitySourceRisks=_continuitySourceRisks.ToArray(),continuityBaselines=_continuityBaselines.ToArray(),continuityPairs=_continuityPairs.ToArray(),sourceRankingCells=_continuity?.SourceRankingCells??0,sourceRankingStride=_continuity?.SourceRankingStride??0,sourceRankingVisits=_continuity?.SourceRankingWork??0,sourceRankingStops=_continuity?.SourceRankingStops??0,neighbourMoves=_neighbourMoves.ToArray(),initialGuideVisits=_placementGuide?.Work??0,initialGuideRefreshes=_placementGuide?.Refreshes??0,initialContinuityEmpty=_initialContinuityEmpty,initialBadWindows=_initialBadWindows,groupSelections=_groupSelections.ToArray(),continuityRejects=_continuityRejects.ToArray(),groupReplays=_groupReplayTraces.ToArray(),coarseAlphaQueries=_coarseAlphaQueries,continuityDonors=_continuityDonors.ToArray(),continuityUnreachable=_continuityUnreachable.ToArray(),continuityInPlace=_continuityInPlace.ToArray(),continuityTrials=_continuityTrials.ToArray(),residual=_residualTraces.ToArray(),stages=_stageUse.Select(v=>new StageUse{name=v.name,candidates=v.candidates,edges=v.edges+(ReferenceEquals(v,_currentStage)?_edgePairs-_stageEdgeStart:0)}).ToArray(),algorithm=HiddenObjectPlan.ALGORITHM_VERSION,seed=_plan.Seed,configHash=_plan.ContentHash,recipe=_plan.EffectRecipeSignature,attempts=_attempts,candidateBudget=_candidateBudget,edgePairs=_edgePairs,edgeBudget=_edgeBudget,rounds=_rounds,sweeps=_relaxationSweeps,angleAttempts=_angleAttempts.ToArray(),builtVariants=_builtVariants,shapeMilliseconds=_shapeMilliseconds,continuityRepairs=_continuityRepairs,continuityValidations=_continuityValidations,continuityGridVisits=_continuity==null?0:_continuity.Work,continuityWindowRatio=_continuity?.Report?.WindowCoverageRatio??0,continuityEmpty=_continuity?.Report?.MaxThickEmptyRectFraction??0,continuityWorstRect=_continuity?.Report==null?null:new[]{_continuity.Report.WorstEmptyRect.x,_continuity.Report.WorstEmptyRect.y,_continuity.Report.WorstEmptyRect.width,_continuity.Report.WorstEmptyRect.height},continuityWindows=_continuity?.Report==null?null:_continuity.Report.Windows.Select(w=>new FailureWindow{x=w.View.x,y=w.View.y,width=w.View.width,height=w.View.height,coverage=w.Coverage,empty=w.ThickEmptyFraction,emptyX=w.ThickEmptyRect.x,emptyY=w.ThickEmptyRect.y,emptyWidth=w.ThickEmptyRect.width,emptyHeight=w.ThickEmptyRect.height}).ToArray(),atomicAttempts=_atomicAttempts,atomicSuccesses=_atomicSuccesses,coverage=_plan.Density,failures=_failures.ToArray(),spawns=_spawns.Select(s=>new FailedSpawn{id=s.InstanceId,item=_plan.Items[s.ItemIndex].Id,x=s.Position.x,y=s.Position.y,angle=s.Rotation,firstAngle=s.FirstProposalAngle,proposal=s.SelectedProposal,scale=s.Scale,padding=s.MotionPadding,band=_band[s.InstanceId],neighbourOf=_neighbourOf[s.InstanceId],representative=Array.IndexOf(_uniqueRepresentatives??Array.Empty<int>(),s.InstanceId)>=0,placed=_placed[s.InstanceId]}).ToArray()},true);
        }
        [Serializable] private sealed class FailureSnapshot{public GlobalBuildTrace globalBuild;public InitialGuideRefinementTrace[] initialGuideRefinements;public long initialGuideRefinementVisits;public int initialGuideRefinementPairs,initialGuideRefinementBudgetSkips;public ContinuityFinalSafeTrace[] continuityFinalSafe;public int nativeSourceQueries,nativeSourceCacheHits;public long nativeSourceVisits;public int nativeSourceStops;public long sourceWitnessVisits;public int sourceWitnessStops;public ContinuitySourceRisk[] continuitySourceRisks;public ContinuityBaseline[] continuityBaselines;public ContinuityPairTrace[] continuityPairs;public int sourceRankingCells,sourceRankingStride;public long sourceRankingVisits;public int sourceRankingStops;public NeighbourMoveTrace[] neighbourMoves;public long initialGuideVisits;public int initialGuideRefreshes;public float initialContinuityEmpty;public int initialBadWindows;public GroupSelectionTrace[] groupSelections;public ContinuityReject[] continuityRejects;public GroupReplayTrace[] groupReplays;public long coarseAlphaQueries;public ContinuityDonor[] continuityDonors;public ContinuityUnreachable[] continuityUnreachable;public ContinuityInPlace[] continuityInPlace;public ContinuityTrial[] continuityTrials;public ResidualTrace[] residual;public float[] continuityWorstRect;public FailureWindow[] continuityWindows;public StageUse[] stages;public AngleAttempt[] angleAttempts;public int continuityRepairs,continuityValidations;public long continuityGridVisits;public float continuityWindowRatio,continuityEmpty;public int builtVariants;public double shapeMilliseconds;public int algorithm,seed,attempts,candidateBudget,rounds,sweeps,atomicAttempts,atomicSuccesses;public long edgePairs,edgeBudget;public float coverage;public string configHash,recipe;public HiddenObjectLayoutFailure[] failures;public FailedSpawn[] spawns;}
        [Serializable] private sealed class FailureWindow {public float x,y,width,height,coverage,empty,emptyX,emptyY,emptyWidth,emptyHeight;}
        [Serializable] private sealed class FailedSpawn{public int id,band,neighbourOf,proposal;public string item;public float x,y,angle,firstAngle,scale,padding,domainX,domainY,domainWidth,domainHeight;public bool representative,placed;}
        private void RecordFailure(int i,Rect domain)
        {
            _failures.Add(new HiddenObjectLayoutFailure{round=_rounds,instance=i,item=_plan.Items[_inventory[i]].Id,placed=_placedIds.Count,band=_band[i],forcedNeighbour=_neighbourOf[i],representative=Array.IndexOf(_uniqueRepresentatives,i)>=0,
                domainX=domain.x,domainY=domain.y,domainWidth=domain.width,domainHeight=domain.height,coverage=_plan.Density,safeOccupancy=_spawns.Sum(s=>_areas[s.InstanceId]+(_spacing+2*_padding[s.InstanceId])*4*_radii[s.InstanceId]+Mathf.PI*Mathf.Pow(_spacing+2*_padding[s.InstanceId],2)*.25f)/(_plan.Region.width*_plan.Region.height),
                candidates=_attempts,repairs=_repairs,geometryRejects=_geometryRejects,neighbourRejects=_neighbourRejects,acceptedCandidates=_acceptedCandidates,lastConflict=_lastConflict,lastDistance=_lastDistance,
                representativeIds=(int[])_uniqueRepresentatives.Clone(),representativeBands=_uniqueRepresentatives.Select(r=>_band[r]).ToArray(),representativeX=_uniqueRepresentatives.Select(r=>_spawns[r].Position.x).ToArray(),representativeY=_uniqueRepresentatives.Select(r=>_spawns[r].Position.y).ToArray(),neighbours=_uniqueRepresentatives.Select(r=>Neighbours(r)).ToArray(),neighbourRejectsByRepresentative=(int[])_neighbourRejectsByRepresentative.Clone()});
        }
        private Vector2 Candidate(int i,Rect domain,int candidate,ref HiddenObjectRandom random)
        {
            if(candidate==0&&_repairHints.Remove(i,out var hint))return hint;
            if(_stage=="initialPlacement"&&_placementGuide!=null&&_band[i]<0&&_neighbourOf[i]<0&&candidate%4==0&&_placementGuide.TryPoint(domain,HiddenObjectGeometry.Bounds(_local[i]).center,ref random,out var guided))return guided;
            int rep=_neighbourOf[i];
            if(rep>=0)
            {float angle=random.Between(0,Mathf.PI*2),radius=random.Between((_radii[i]+_radii[rep]+Clearance(i,rep))*.65f,NeighbourRadius(rep)*.95f);var p=_spawns[rep].Position+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;return new Vector2(Mathf.Clamp(p.x,domain.xMin,domain.xMax),Mathf.Clamp(p.y,domain.yMin,domain.yMax));}
            if(candidate%2==1&&_candidateAnchors.Count>0)
            {
                int anchor=_candidateAnchors[random.Range(_candidateAnchors.Count)];float angle=random.Between(0,Mathf.PI*2);var direction=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                if(candidate%4==3&&TryGap(i,anchor,candidate,ref random,out var gap))
                    return new Vector2(Mathf.Clamp(gap.x,domain.xMin,domain.xMax),Mathf.Clamp(gap.y,domain.yMin,domain.yMax));
                float low=0,high=_radii[i]+_radii[anchor]+Clearance(i,anchor)+.02f;
                for(int step=0;step<10;step++)
                {
                    float mid=(low+high)*.5f;var point=_spawns[anchor].Position+direction*mid;
                    float distance=_shapes[i].Distance(_shapes[anchor],point,_spawns[anchor].Position,Clearance(i,anchor)+.005f,ref _edgePairs,_edgeBudget);
                    _plan.Require(distance>=0,"GeometryBudgetExhausted","edgeBudget","贴边候选达到精确边对预算");
                    if(distance>=Clearance(i,anchor)+.004f)high=mid;else low=mid;
                }
                var p=_spawns[anchor].Position+direction*(high+random.Between(.001f,.025f));
                return new Vector2(Mathf.Clamp(p.x,domain.xMin,domain.xMax),Mathf.Clamp(p.y,domain.yMin,domain.yMax));
            }
            int leaf=random.Range(_leaves.Count);float sum=0;for(int l=0;l<_leaves.Count;l++)sum+=Mathf.Max(.2f,_areaQuota[l]-_actualArea[l]);float pick=random.Unit()*sum;
            for(int l=0;l<_leaves.Count;l++){pick-=Mathf.Max(.2f,_areaQuota[l]-_actualArea[l]);if(pick<=0){leaf=l;break;}}
            Rect chosen=_leaves[leaf].rect;
            if(candidate%4==0)chosen=_plan.Region;
            else if(candidate%10<3){chosen.xMin-=_radii[i];chosen.xMax+=_radii[i];chosen.yMin-=_radii[i];chosen.yMax+=_radii[i];}
            float left=Mathf.Max(domain.xMin,chosen.xMin),right=Mathf.Min(domain.xMax,chosen.xMax),bottom=Mathf.Max(domain.yMin,chosen.yMin),top=Mathf.Min(domain.yMax,chosen.yMax);
            if(left>=right||bottom>=top)return new Vector2(random.Between(domain.xMin,domain.xMax),random.Between(domain.yMin,domain.yMax));
            return new Vector2(random.Between(left,right),random.Between(bottom,top));
        }
        private bool TryGap(int i,int anchor,int candidate,ref HiddenObjectRandom random,out Vector2 point)
        {
            point=default;int a=-1,b=-1,c=-1;float da=float.MaxValue,db=da,dc=da;
            foreach(int other in _candidateAnchors)
            {
                if(other==anchor)continue;float d=(_spawns[other].Position-_spawns[anchor].Position).sqrMagnitude;
                if(d<da){c=b;dc=db;b=a;db=da;a=other;da=d;}else if(d<db){c=b;dc=db;b=other;db=d;}else if(d<dc){c=other;dc=d;}
            }
            if(a<0)return false;int count=c>=0?3:b>=0?2:1,choice=random.Range(count),second=choice==0?a:choice==1?b:c;
            bool equivalent=candidate%8==7;
            float Radius(int id)=>equivalent?Mathf.Sqrt(_areas[id]/Mathf.PI):_radii[id];
            float r1=Radius(i)+Radius(anchor)+Clearance(i,anchor)+.007f,r2=Radius(i)+Radius(second)+Clearance(i,second)+.007f;
            var delta=_spawns[second].Position-_spawns[anchor].Position;float distance=delta.magnitude;
            if(distance<=Mathf.Abs(r1-r2)+.00001f||distance>=r1+r2||distance<.00001f)return false;
            float along=(r1*r1-r2*r2+distance*distance)/(2*distance),height=Mathf.Sqrt(Mathf.Max(0,r1*r1-along*along));
            var axis=delta/distance;float sign=random.Unit()<.5f?-1:1;
            point=_spawns[anchor].Position+axis*along+new Vector2(-axis.y,axis.x)*(height+.002f)*sign;return true;
        }
        private int[] Repair(int i,Rect domain,ref HiddenObjectRandom random)
        {
            int[] best=null;Vector2 bestPoint=default;int score=int.MaxValue;
            for(int c=0;c<64;c++)
            {
                _plan.Require(Charge()<=_candidateBudget,"LayoutBudgetExhausted","candidateBudget","局部重排已达到总候选预算");
                var p=new Vector2(random.Between(domain.xMin,domain.xMax),random.Between(domain.yMin,domain.yMax));var box=HiddenObjectGeometry.Bounds(_local[i]);box.position+=p;Nearby(box);var victims=new List<int>();bool valid=true;
                foreach(int j in _near)
                {
                    if(!HiddenObjectGeometry.BoundsNear(box,_bounds[j],Clearance(i,j)))continue;
                    float d=_shapes[i].Distance(_shapes[j],p,_spawns[j].Position,Clearance(i,j)+.001f,ref _edgePairs,_edgeBudget);
                    _plan.Require(d>=0,"GeometryBudgetExhausted","edgeBudget","重排达到精确边对预算");
                    if(d>=Clearance(i,j)+.001f)continue;
                    if(_areas[j]>_areas[i]||_band[j]>=0||_neighbourOf[j]>=0||Array.IndexOf(_uniqueRepresentatives,j)>=0||victims.Count>=8){valid=false;break;}victims.Add(j);
                }
                if(!valid||victims.Count==0)continue;int cost=victims.Count+victims.Count(j=>_target[j])*8;
                if(cost<score){score=cost;best=victims.ToArray();bestPoint=p;}
            }
            if(best==null)return null;
            foreach(int victim in best){_placed[victim]=false;_actual[_spawns[victim].OwnerLeaf]--;_actualArea[_spawns[victim].OwnerLeaf]-=_areas[victim];_placedIds.Remove(victim);}
            foreach(var entry in _grid)entry.Value.RemoveAll(id=>!_placed[id]);
            _repairHints[i]=bestPoint;_repairs++;_repairCounts[i]++;_totalRepairs++;return best.OrderByDescending(id=>_areas[id]).ToArray();
        }
        private IEnumerable<bool> AtomicRepair(int id,Rect domain,int round)
        {
            _atomicSucceeded=false;
            // A pocket can be blocked by an earlier larger item. Move a bounded set atomically,
            // retaining hard anchors and every frozen type/scale/angle. Failed trials restore all state.
            if(_atomicAttempts>=16)yield break;
            var random=new HiddenObjectRandom(_plan.Seed,0xc241df65^(uint)(round*521+id*17+_atomicAttempts));
            for(int probe=0;probe<12&&_atomicAttempts<16;probe++)
            {
                _plan.Require(Charge()<=_candidateBudget,"LayoutBudgetExhausted","candidateBudget","原子重排达到同一总候选预算");
                var point=new Vector2(random.Between(domain.xMin,domain.xMax),random.Between(domain.yMin,domain.yMax));
                var box=HiddenObjectGeometry.Bounds(_local[id]);box.position+=point;Nearby(box);
                var victims=new List<int>();int larger=0;bool eligible=true;
                foreach(int other in _near)
                {
                    if(!HiddenObjectGeometry.BoundsNear(box,_bounds[other],Clearance(id,other)))continue;
                    float distance=_shapes[id].Distance(_shapes[other],point,_spawns[other].Position,Clearance(id,other)+.001f,ref _edgePairs,_edgeBudget);
                    _plan.Require(distance>=0,"GeometryBudgetExhausted","edgeBudget","原子重排达到同一精确边对预算");
                    if(distance>=Clearance(id,other)+.001f)continue;
                    if(_band[other]>=0||_neighbourOf[other]>=0||Array.IndexOf(_uniqueRepresentatives,other)>=0||victims.Count>=8||SpatialFootprint(other)>SpatialFootprint(id)&&++larger>2){eligible=false;break;}
                    victims.Add(other);
                }
                yield return false;
                if(!eligible||victims.Count==0)continue;
                _atomicAttempts++;
                var ids=victims.OrderByDescending(SpatialFootprint).ThenBy(i=>i).ToArray();
                var snapshots=ids.Select(i=>_spawns[i]).ToArray();var original=_spawns[id];bool committed=false;
                try
                {
                    foreach(int victim in ids)_placed[victim]=false;RebuildPlacementIndex();
                    if(!Safe(id,point))continue;
                    Move(id,point,domain);_placed[id]=true;RebuildPlacementIndex();bool complete=true;
                    foreach(int victim in ids)
                    {
                        var bounds=Domain(victim);_candidateAnchors.Clear();_candidateAnchors.AddRange(_placedIds);bool found=false;
                        for(int candidate=0;candidate<96;candidate++)
                        {
                            _plan.Require(Charge()<=_candidateBudget,"LayoutBudgetExhausted","candidateBudget","原子重放达到同一总候选预算");
                            var candidatePoint=Candidate(victim,bounds,candidate,ref random);
                            if(Safe(victim,candidatePoint)){Move(victim,candidatePoint,bounds);_placed[victim]=true;RebuildPlacementIndex();found=true;}
                            yield return false;if(found)break;
                        }
                        if(!found){complete=false;break;}
                    }
                    if(complete){committed=true;_atomicSucceeded=true;_atomicSuccesses++;_totalRepairs++;_relocatedItems+=ids.Length;yield break;}
                }
                finally
                {
                    if(!committed)
                    {
                        _spawns[id]=original;_placed[id]=false;Move(id,original.Position,domain);
                        for(int v=0;v<ids.Length;v++){_spawns[ids[v]]=snapshots[v];Move(ids[v],snapshots[v].Position,Domain(ids[v]));_placed[ids[v]]=true;}
                        RebuildPlacementIndex();
                    }
                }
            }
        }
        private float ContinuityFit(int id,Rect target)
        {
            // A donor only needs to cut an empty block; it need not fit wholly inside it.
            var source=_plan.Items[_inventory[id]].HitShape.VisibleBounds;float width=source.width*_spawns[id].Scale,height=source.height*_spawns[id].Scale,best=0;
            foreach(var proposal in _proposals[id]){float angle=proposal.Rotation*Mathf.Deg2Rad,c=Mathf.Abs(Mathf.Cos(angle)),sn=Mathf.Abs(Mathf.Sin(angle));best=Mathf.Max(best,Mathf.Min(width*c+height*sn,target.width)*Mathf.Min(width*sn+height*c,target.height));}
            return -best;
        }
        private float AlphaSplitScore(int id,Vector2 point,Rect target)
        {
            var footprint=HiddenObjectGeometry.Bounds(_local[id]);footprint.position+=point;
            float x0=Mathf.Max(footprint.xMin,target.xMin),x1=Mathf.Min(footprint.xMax,target.xMax),y0=Mathf.Max(footprint.yMin,target.yMin),y1=Mathf.Min(footprint.yMax,target.yMax);
            if(x1<=x0||y1<=y0)return -1;int hits=0;Vector2 min=new(float.MaxValue,float.MaxValue),max=new(float.MinValue,float.MinValue);
            var spawn=_spawns[id];var item=_plan.Items[_inventory[id]];
            for(int y=0;y<7;y++)for(int x=0;x<7;x++)
            {
                var sample=new Vector2(Mathf.Lerp(x0,x1,(x+.5f)/7),Mathf.Lerp(y0,y1,(y+.5f)/7));
                if(!HiddenObjectGeometry.ContainsVisible(item,sample,point,spawn.Rotation,spawn.Scale))continue;hits++;min=Vector2.Min(min,sample);max=Vector2.Max(max,sample);
            }
            if(hits==0)return -1;
            float remaining=Mathf.Max(Mathf.Max((min.x-target.xMin)*target.height,(target.xMax-max.x)*target.height),Mathf.Max((min.y-target.yMin)*target.width,(target.yMax-max.y)*target.width));
            return 1-Mathf.Clamp01(remaining/Mathf.Max(.001f,target.width*target.height))+.1f*hits/49f;
        }
        private long _coarseAlphaQueries;
        private float _coarseAlphaResult;
        private ulong _coarseAlphaKey;
        private IEnumerable<bool> CoarseAlphaSplit(int id,Vector2 point,Rect target)
        {
            // A globally anchored coarse alpha set is a ranking/deduplication hint only.
            // It never certifies final coverage, holes, hit shapes or geometry.
            float cell=Mathf.Min(_plan.Viewport.VisibleWorldWidth,_plan.Viewport.VisibleWorldHeight)/24;
            var footprint=HiddenObjectGeometry.Bounds(_local[id]);footprint.position+=point;
            int x0=Mathf.FloorToInt(Mathf.Max(footprint.xMin,target.xMin)/cell),x1=Mathf.CeilToInt(Mathf.Min(footprint.xMax,target.xMax)/cell);
            int y0=Mathf.FloorToInt(Mathf.Max(footprint.yMin,target.yMin)/cell),y1=Mathf.CeilToInt(Mathf.Min(footprint.yMax,target.yMax)/cell);
            ulong key=1469598103934665603UL;_coarseAlphaKey=key;_coarseAlphaResult=-1;if(x1<x0||y1<y0||(long)(x1-x0+1)*(y1-y0+1)>4096)yield break;
            int hits=0,work=0;Vector2 min=new(float.MaxValue,float.MaxValue),max=new(float.MinValue,float.MinValue);var spawn=_spawns[id];var item=_plan.Items[_inventory[id]];
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
            {
                _coarseAlphaQueries++;_continuity.CoarseSampleVisit();var sample=new Vector2((x+.5f)*cell,(y+.5f)*cell);
                if(target.Contains(sample)&&HiddenObjectGeometry.ContainsVisible(item,sample,point,spawn.Rotation,spawn.Scale))
                {unchecked{key=(key^(uint)x)*1099511628211UL;key=(key^(uint)y)*1099511628211UL;}hits++;min=Vector2.Min(min,sample);max=Vector2.Max(max,sample);}
                if((++work&63)==0)yield return false;
            }
            _coarseAlphaKey=key;if(hits==0)yield break;
            float remaining=Mathf.Max(Mathf.Max((min.x-target.xMin)*target.height,(target.xMax-max.x)*target.height),Mathf.Max((min.y-target.yMin)*target.width,(target.yMax-max.y)*target.width));
            _coarseAlphaResult=1-Mathf.Clamp01(remaining/Mathf.Max(.001f,target.width*target.height))+.1f*Mathf.Min(1,hits*cell*cell/(target.width*target.height));
        }
        [Serializable] private sealed class ContinuityTrial
        {public bool localContactCandidate;public float[] domainBounds;public bool candidateNetMeasured;public float coarseNextEmpty,coarseNextSum;public string alphaKey;public bool sourceLossMeasured;public long sourceRankingVisits;public float sourceLossEstimate;public float[] afterWorstEmptyRect,afterWorstWindow;public int layoutEpoch;public float sourceCoverageExcluding,sourceX,sourceY;public int pass,donor,proposal,rank;public float x,y,score,beforeMaximum,beforeSum,afterMaximum,afterSum,beforeEmpty,afterEmpty;public bool accepted;public long visits;}
        [Serializable] private sealed class ContinuityDonor
        {public bool nativeSourceMeasured;public float nativeSourceDeficit;public long nativeSourceVisits;public int band;public bool boundaryReserved;public float boundaryDistance;public bool targetItem;public bool previouslyMoved;public int witnessPrunedFinalists;public float[] witnessRect;public int layoutEpoch;public bool sourceLossMeasured;public long sourceRankingVisits;public float sourceLossEstimate;public int pass,donor,candidates,geometricRejected,neighbourRejected,alphaRejected,finalists;public float sourceCoverageExcluding,sourceX,sourceY,targetX,targetY,targetWidth,targetHeight;}
        [Serializable] private sealed class ContinuityReject
        {public int pass,donor,proposal,candidate,blocker;public string kind;public float x,y,distance;public int[] representatives,predictedNeighbours;}
        private readonly List<ContinuityReject> _continuityRejects=new();
        private readonly List<ContinuityDonor> _continuityDonors=new();
        private readonly List<ContinuityTrial> _continuityTrials=new();
        [Serializable] private sealed class ContinuityInPlace
        {public int pass,donor,proposal,epoch,blocker;public float originalX,originalY,x,y,deltaAngle;public bool noOp,domainClamped,safeRejected,coarseMiss,intersectsTarget,deduplicated,retained,reserved,fine;}
        private readonly List<ContinuityInPlace> _continuityInPlace=new();
        private readonly Dictionary<(int id,int proposal),Rect> _continuityProposalBounds=new();
        [Serializable] private sealed class ContinuityUnreachable
        {public int pass,slot,donor,band;public float[] target;public Rect[] domains,footprints;}
        private readonly List<ContinuityUnreachable> _continuityUnreachable=new();
        private float ContinuityBoundaryDistance(int id,Rect target)
        {var b=_bounds[id];var p=target.center;return (p-new Vector2(Mathf.Clamp(p.x,b.xMin,b.xMax),Mathf.Clamp(p.y,b.yMin,b.yMax))).sqrMagnitude;}
        private bool ContinuityCanReach(int id,Rect target,int pass,int slot)
        {
            var domains=new List<Rect>();var footprints=new List<Rect>();
            for(int proposal=0;proposal<_proposals[id].Length;proposal++)
            {
                if(!_continuityProposalBounds.TryGetValue((id,proposal),out var local))
                {_continuityProposalBounds[(id,proposal)]=local=HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(_plan.Items[_inventory[id]],Vector2.zero,_proposals[id][proposal].Rotation,_spawns[id].Scale));}
                var domain=_zones.LegalCenters(_band[id],local,_spacing*.5f+_padding[id]);
                domains.Add(domain);footprints.Add(local);
                // Minkowski union of every legal center and the complete conservative
                // contour bounds. Off-pivot shapes and internal zone crossings stay covered.
                if(domain.width>0&&domain.height>0&&HiddenObjectGeometry.BoundsNear(Rect.MinMaxRect(domain.xMin+local.xMin,domain.yMin+local.yMin,domain.xMax+local.xMax,domain.yMax+local.yMax),target,HiddenObjectGeometry.EPSILON))return true;
            }
            if(_continuityUnreachable.Count<256)_continuityUnreachable.Add(new ContinuityUnreachable{pass=pass,slot=slot,donor=id,band=_band[id],target=new[]{target.x,target.y,target.width,target.height},domains=domains.ToArray(),footprints=footprints.ToArray()});
            return false;
        }
        private IEnumerable<bool> EnsureContinuity()
        {
            Stage("continuity");var movedDonors=new HashSet<int>();var sourceScores=new Dictionary<int,float>();var sourceCosts=new Dictionary<int,float>();int layoutEpoch=0;
            if(_continuity==null)
            {
                _continuity=new HiddenObjectContinuity(_plan,_spawns.Length);_continuity.ChargeExternalWork(_placementGuide?.Work??0);
                for(int i=0;i<_spawns.Length;i++)foreach(var step in _continuity.SetItem(i,_spawns[i]))yield return step;
                foreach(var step in _continuity.Measure(_plan.Viewport))yield return step;
            }
            _initialContinuityEmpty=_continuity.Report.MaxThickEmptyRectFraction;_initialBadWindows=_continuity.Report.Windows.Count(w=>w.ThickEmptyFraction>_plan.Settings[HiddenObjectSetting.MaxThickEmptyRectFraction]);
            if(_plan.Settings[HiddenObjectSetting.ContinuityEnabled]>0)
            for(int pass=0;pass<(int)_plan.Settings[HiddenObjectSetting.ContinuityRepairPasses]&&!_continuity.Report.Passed&&_continuityValidations<24;pass++)
            {
                bool horizontal=_plan.ScrollMode==HiddenObjectScrollMode.Horizontal;
                var targetAtPassStart=_continuity.Report.WorstEmptyRect;
                // Preserve the already verified horizontal donor stream exactly.
                var horizontalDonors=horizontal?Enumerable.Range(0,_spawns.Length).Where(i=>_band[i]<0&&_neighbourOf[i]<0&&Array.IndexOf(_uniqueRepresentatives,i)<0)
                    .OrderBy(i=>ContinuityFit(i,targetAtPassStart)).ThenBy(i=>ContinuityFit(i,targetAtPassStart)).ThenByDescending(i=>(1-_continuity.Vacancy(_spawns[i].Position,_radii[i]))*_areas[i]).ThenBy(i=>i).Take(8).ToArray():Array.Empty<int>();
                bool passImproved=false;var triedDonors=new HashSet<int>();
                for(int slot=0;slot<8;slot++)
                {
                    if(_continuity.Report.Passed||_continuityValidations>=24)break;
                    var targetNow=_continuity.Report.WorstEmptyRect;if(!horizontal&&targetNow.width<=0)targetNow=_continuity.Report.Windows.OrderBy(w=>w.Coverage).First().View;
                    int donor;float sourceCoverage=0,selectedNativeCost=-1;bool selectedNativeReady=false;bool boundaryReserved=!horizontal&&(slot==0||slot==4);
                    if(horizontal){if(slot>=horizontalDonors.Length)break;donor=horizontalDonors[slot];}
                    else
                    {
                        var reachable=Enumerable.Range(0,_spawns.Length).Where(i=>(_band[i]<0||_target[i])&&_neighbourOf[i]<0&&Array.IndexOf(_uniqueRepresentatives,i)<0&&!triedDonors.Contains(i)&&ContinuityCanReach(i,targetNow,pass,slot)).ToArray();
                        var sourceRisks=new HashSet<int>();foreach(int id in reachable)
                        {bool risk=false;foreach(var step in MeasureContinuitySourceRisk(id,targetNow,layoutEpoch,pass,slot,v=>risk=v))yield return step;if(risk)sourceRisks.Add(id);}
                        var eligible=reachable;
                        foreach(int sourceId in eligible)if(!sourceScores.ContainsKey(sourceId))
                        {
                            sourceScores[sourceId]=_continuity.SourceCoverageExcluding(sourceId,_spawns[sourceId].Position,Mathf.Min(_plan.Viewport.VisibleWorldWidth,_plan.Viewport.VisibleWorldHeight)*.5f);
                            float loss=0;foreach(var rankingStep in _continuity.SourceLossExcluding(sourceId,v=>loss=v))yield return rankingStep;sourceCosts[sourceId]=loss;yield return false;
                        }
                        var saturated=_uniqueRepresentatives.Where(rep=>Neighbours(rep)>=_plan.Settings[HiddenObjectSetting.NeighbourMax]&&Vector2.Distance(targetNow.center,_spawns[rep].Position)<=NeighbourRadius(rep)).ToArray();
                        // If the bounded ranking query is incomplete, use the original
                        // ordering for all eligible donors. Unknown is not zero debt.
                        bool costsReady=eligible.All(i=>sourceCosts[i]>=0);
                        var ordered=eligible.Select(i=>(id:i,coverage:sourceScores[i],sourceLoss:costsReady?sourceCosts[i]:0,quotaDebt:_target[i]?0:saturated.Count(rep=>Vector2.Distance(_spawns[i].Position,_spawns[rep].Position)>NeighbourRadius(rep)),sourceRisk:sourceRisks.Contains(i)))
                            .OrderBy(v=>v.quotaDebt).ThenBy(v=>v.sourceRisk?1:0).ThenBy(v=>movedDonors.Contains(v.id)?1:0).ThenBy(v=>boundaryReserved?ContinuityBoundaryDistance(v.id,targetNow):0).ThenBy(v=>v.sourceLoss).ThenByDescending(v=>v.coverage).ThenBy(v=>ContinuityFit(v.id,targetNow)).ThenByDescending(v=>(1-_continuity.Vacancy(_spawns[v.id].Position,_radii[v.id]))*_areas[v.id]).ThenBy(v=>v.id).ToArray();
                        var shortlist=ordered.Take(8).ToArray();var nativeCosts=new Dictionary<int,float>();
                        foreach(var entry in shortlist)
                        {
                            float cost=-1;Rect empty=default,view=default;foreach(var step in _continuity.NativeSourceDeficit(entry.id,_spawns[entry.id].Position,(d,r,v)=>{cost=d;empty=r;view=v;}))yield return step;
                            nativeCosts[entry.id]=cost;
                            if(cost>_continuity.Report.MaximumDeficit+1e-5f)
                            {
                                _continuitySourceWitnesses[entry.id]=new ContinuitySourceWitness{source=_spawns[entry.id],rectangle=empty,view=view};
                                bool risk=false;foreach(var step in MeasureContinuitySourceRisk(entry.id,targetNow,layoutEpoch,pass,slot,v=>risk=v))yield return step;if(risk)sourceRisks.Add(entry.id);
                            }
                        }
                        // Unknown is not zero source damage. An incomplete shortlist
                        // falls back to the original bounded ordering for this slot.
                        bool nativeReady=shortlist.All(v=>nativeCosts[v.id]>=0);
                        var selected=(nativeReady?shortlist.OrderBy(v=>v.quotaDebt).ThenBy(v=>sourceRisks.Contains(v.id)?Mathf.Max(0,nativeCosts[v.id]-_continuity.Report.MaximumDeficit):0).ThenBy(v=>Array.FindIndex(ordered,o=>o.id==v.id)):ordered.AsEnumerable()).DefaultIfEmpty((id:-1,coverage:0f,sourceLoss:0f,quotaDebt:0,sourceRisk:false)).First();
                        donor=selected.id;sourceCoverage=selected.coverage;selectedNativeReady=nativeReady&&donor>=0;selectedNativeCost=selectedNativeReady?nativeCosts[donor]:-1;
                    }
                    if(donor<0)break;triedDonors.Add(donor);
                    var before=_continuity.Report;var original=_spawns[donor];int originalProposal=original.SelectedProposal;
                    var target=horizontal?(before.WorstEmptyRect.width>0?before.WorstEmptyRect:before.Windows.OrderBy(w=>w.Coverage).First().View):targetNow;
                    var variants=Enumerable.Range(0,_proposals[donor].Length).OrderBy(k=>k==originalProposal?0:1).ThenBy(k=>k).Take(4).ToArray();
                    var rng=new HiddenObjectRandom(_plan.Seed,HiddenObjectRandom.Mix(0x58acb372^(uint)pass*0x9e3779b9^(uint)donor));
                    var finalists=new List<(Vector2 point,int proposal,float score,ulong key,float netMax,float netSum,bool local)>();bool committed=false;var blockedPairs=new List<ContinuityBlockedPose>();int pairTokens=0;bool reservePair=!horizontal&&ContinuityFree(donor);
                    var donorTrace=new ContinuityDonor{nativeSourceMeasured=selectedNativeReady,nativeSourceDeficit=selectedNativeCost,nativeSourceVisits=_continuity.NativeSourceWork,boundaryReserved=boundaryReserved,boundaryDistance=ContinuityBoundaryDistance(donor,targetNow),band=_band[donor],targetItem=_target[donor],previouslyMoved=movedDonors.Contains(donor),sourceLossMeasured=!horizontal&&sourceCosts[donor]>=0,sourceRankingVisits=_continuity.SourceRankingWork,layoutEpoch=layoutEpoch,sourceLossEstimate=horizontal?0:sourceCosts[donor],pass=pass,donor=donor,sourceCoverageExcluding=sourceCoverage,sourceX=original.Position.x,sourceY=original.Position.y,targetX=target.x,targetY=target.y,targetWidth=target.width,targetHeight=target.height};_continuityDonors.Add(donorTrace);
                    int geometryStart=_geometryRejects,neighbourStart=_neighbourRejects;
                    _placed[donor]=false;RebuildPlacementIndex();
                    try
                    {
                        foreach(int proposal in variants)
                        {
                            SelectVariant(donor,proposal);var domain=Domain(donor);yield return false;
                            for(int candidate=0;candidate<16;candidate++)
                            {
                                _plan.Require(Charge()<=_candidateBudget,"LayoutBudgetExhausted","candidateBudget","连续性补救达到同一总候选预算");
                                Vector2 point;
                                if(horizontal)point=new Vector2(Mathf.Clamp((candidate==0?target.center.x:rng.Between(target.xMin,target.xMax)),domain.xMin,domain.xMax),Mathf.Clamp((candidate==0?target.center.y:rng.Between(target.yMin,target.yMax)),domain.yMin,domain.yMax));
                                else
                                {
                                    var footprint=HiddenObjectGeometry.Bounds(_local[donor]);
                                    var center=target.center-footprint.center;
                                    point=candidate==0?center:new Vector2(rng.Between(target.xMin-footprint.xMax,target.xMax-footprint.xMin),rng.Between(target.yMin-footprint.yMax,target.yMax-footprint.yMin));
                                    // Map three existing slots to bounded local moves. Preserve
                                    // the same two position-stream draws for every nonzero slot.
                                    if(candidate>=1&&candidate<=3)
                                    {
                                        var delta=center-original.Position;float factor=candidate==1?.125f:candidate==2?.25f:.5f;
                                        point=original.Position+delta.normalized*Mathf.Min(delta.magnitude,Mathf.Min(target.width,target.height)*factor);
                                    }
                                    else if(candidate==4)point=original.Position;
                                    point=new Vector2(Mathf.Clamp(point.x,domain.xMin,domain.xMax),Mathf.Clamp(point.y,domain.yMin,domain.yMax));
                                }
                                // Consume the original position-stream draws above even for reserved slots.
                                if(reservePair&&candidate>=14){pairTokens++;yield return false;continue;}
                                ContinuityInPlace inPlace=null;
                                if(!horizontal&&candidate==4)
                                {
                                    float deltaAngle=Mathf.Abs(Mathf.DeltaAngle(_proposals[donor][proposal].Rotation,original.Rotation));
                                    inPlace=new ContinuityInPlace{pass=pass,donor=donor,proposal=proposal,epoch=layoutEpoch,originalX=original.Position.x,originalY=original.Position.y,x=point.x,y=point.y,deltaAngle=deltaAngle,domainClamped=!point.Equals(original.Position),noOp=point.Equals(original.Position)&&deltaAngle<=1e-5f};_continuityInPlace.Add(inPlace);
                                }
                                bool intersectsTarget=false;if(!horizontal){var candidateBounds=HiddenObjectGeometry.Bounds(_local[donor]);candidateBounds.position+=point;intersectsTarget=HiddenObjectGeometry.BoundsNear(candidateBounds,target,HiddenObjectGeometry.EPSILON);}
                                bool localContact=!horizontal&&intersectsTarget&&(proposal==originalProposal&&candidate>=1&&candidate<=3&&!point.Equals(original.Position)||candidate==4&&proposal!=originalProposal&&inPlace!=null&&!inPlace.domainClamped&&!inPlace.noOp);
                                if(inPlace!=null)inPlace.intersectsTarget=intersectsTarget;
                                donorTrace.candidates++;if(Safe(donor,point))
                                {
                                    ulong alphaKey=0;float split;
                                    if(_plan.ScrollMode==HiddenObjectScrollMode.Horizontal)split=AlphaSplitScore(donor,point,target);
                                    else{foreach(var sampleStep in CoarseAlphaSplit(donor,point,target))yield return sampleStep;split=_coarseAlphaResult;alphaKey=_coarseAlphaKey;}
                                    if(split<0)donorTrace.alphaRejected++;float score=split+_continuity.Vacancy(point,_radii[donor])*.15f+.05f*CompositionScore(donor,point);
                                    if(inPlace!=null)inPlace.coarseMiss=split<0;
                                    if((split>=0||localContact)&&(!horizontal||!finalists.Any(v=>v.proposal==proposal&&(v.point-point).sqrMagnitude<.01f)))
                                    {
                                        float netMax=-1,netSum=-1;ulong netKey=0;
                                        if(!horizontal)foreach(var rankingStep in _continuity.CandidateSourceObjective(donor,_spawns[donor].WithPosition(point,-1),(a,b,k)=>{netMax=a;netSum=b;netKey=k;}))yield return rankingStep;
                                        if(!horizontal)
                                        {
                                            if(netMax>=0)alphaKey^=netKey+0x9e3779b97f4a7c15UL;
                                            var quant=_continuity.Report.QuantizationLogicalPixels/_plan.Viewport.LogicalPixelsPerWorld;
                                            alphaKey=(alphaKey^unchecked((uint)Mathf.RoundToInt(point.x/quant.x)))*1099511628211UL;
                                            alphaKey=(alphaKey^unchecked((uint)Mathf.RoundToInt(point.y/quant.y)))*1099511628211UL;
                                        }
                                        int duplicate=horizontal?-1:finalists.FindIndex(v=>v.key==alphaKey);
                                        if(inPlace!=null)inPlace.deduplicated=duplicate>=0;
                                        if(duplicate<0)finalists.Add((point,proposal,score,alphaKey,netMax,netSum,localContact));
                                        else if(localContact&&!finalists[duplicate].local)finalists[duplicate]=(point,proposal,score,alphaKey,netMax,netSum,true);
                                        if(inPlace!=null)inPlace.retained=finalists.Any(v=>v.proposal==proposal&&v.point.Equals(point)&&v.local);
                                        if(horizontal)finalists=finalists.OrderByDescending(v=>v.score).ThenBy(v=>v.proposal).Take(3).ToList();
                                    }
                                }
                                else
                                {
                                    if(inPlace!=null){inPlace.safeRejected=true;inPlace.blocker=_safeBlocker;}
                                    if(reservePair&&_safeRejectKind=="geometry"&&ContinuityFree(_safeBlocker)&&intersectsTarget)
                                    {
                                        blockedPairs.Add(new ContinuityBlockedPose{proposal=proposal,point=point,blocker=_safeBlocker,distance=(point-original.Position).sqrMagnitude});
                                        blockedPairs=blockedPairs.OrderBy(p=>p.distance).ThenBy(p=>p.proposal).ThenBy(p=>p.blocker).Take(16).ToList();
                                    }
                                    if(_continuityRejects.Count<2048)_continuityRejects.Add(new ContinuityReject{pass=pass,donor=donor,proposal=proposal,candidate=candidate,blocker=_safeBlocker,kind=_safeRejectKind,x=point.x,y=point.y,distance=_safeRejectKind=="geometry"?_lastDistance:0,representatives=(int[])_uniqueRepresentatives.Clone(),predictedNeighbours=_uniqueRepresentatives.Select(rep=>Neighbours(rep,_target[donor]?(Vector2?)null:point)).ToArray()});
                                }
                                yield return false;
                            }
                        }
                        if(!horizontal)
                        {
                            bool netReady=finalists.All(v=>v.netMax>=0);
                            var ranked=(netReady?finalists.OrderBy(v=>v.netMax).ThenBy(v=>v.netSum).ThenByDescending(v=>v.score).ThenBy(v=>v.proposal):finalists.OrderByDescending(v=>v.score).ThenBy(v=>v.proposal)).ToList();
                            var local=finalists.Where(v=>v.local).OrderBy(v=>(v.point-original.Position).sqrMagnitude).ThenBy(v=>v.netMax).ToArray();
                            finalists=ranked.Take(3).ToList();
                            if(local.Length>0&&!finalists.Any(v=>v.key==local[0].key))finalists=ranked.Take(2).Append(local[0]).ToList();
                        }
                        // The pair may replace one of the existing three fine finalists.
                        bool pairAvailable=reservePair&&blockedPairs.Count>0&&_continuity.CanStartTrial;
                        if(pairAvailable)
                        {
                            // Preserve the closest admitted local pose, including an
                            // alternate angle at the original center, in the two single seats.
                            var localSeat=finalists.Where(v=>v.local).OrderBy(v=>(v.point-original.Position).sqrMagnitude).ThenBy(v=>v.netMax).Take(1).ToArray();
                            var singles=finalists.Take(2).ToList();
                            if(localSeat.Length>0&&!singles.Any(v=>v.key==localSeat[0].key))singles=finalists.Take(1).Append(localSeat[0]).ToList();
                            finalists=singles;
                        }
                        if(!horizontal)
                            foreach(var trace in _continuityInPlace.Where(t=>t.pass==pass&&t.donor==donor&&t.epoch==layoutEpoch))trace.reserved=finalists.Any(v=>v.local&&v.proposal==trace.proposal&&v.point.Equals(new Vector2(trace.x,trace.y)));
                        donorTrace.finalists=finalists.Count;
                        for(int rank=0;rank<finalists.Count&&_continuityValidations<24;rank++)
                        {
                            var finalist=finalists[rank];
                            if(!PrepareContinuityFinalSafe(pass,layoutEpoch,rank,donor,finalist.proposal,finalist.point))continue;
                            Move(donor,finalist.point,Domain(donor));_placed[donor]=true;RebuildPlacementIndex();
                            foreach(var step in _continuity.SetItem(donor,_spawns[donor]))yield return step;
                            foreach(var step in _continuity.Measure(_plan.Viewport))yield return step;_continuityValidations++;
                            foreach(var trace in _continuityInPlace.Where(t=>t.pass==pass&&t.donor==donor&&t.epoch==layoutEpoch&&t.proposal==finalist.proposal&&finalist.point.Equals(new Vector2(t.x,t.y))))trace.fine=true;
                            var next=_continuity.Report;
                            bool improved=next.MaximumDeficit<before.MaximumDeficit-1e-5f||Mathf.Abs(next.MaximumDeficit-before.MaximumDeficit)<=1e-5f&&next.SumDeficit<before.SumDeficit-1e-5f;
                            if(!horizontal&&!improved)RememberContinuitySourceWitness(donor,original,next,before);
                            // A certified empty rectangle persists if none of the remaining
                            // frozen finalists can put alpha into it. This only prunes known
                            // finalists, never a donor or an unmeasured layout globally.
                            float witnessDeficit=next.MaxThickEmptyRectFraction/Mathf.Max(1e-6f,_plan.Settings[HiddenObjectSetting.MaxThickEmptyRectFraction])-1;
                            bool remainingDominated=!improved&&rank+1<finalists.Count&&witnessDeficit>before.MaximumDeficit+1e-5f;
                            if(remainingDominated)
                            {
                                var hit=_plan.Items[_spawns[donor].ItemIndex].HitShape;
                                float halo=(hit.Step.x+hit.Step.y)*original.Scale+2*Mathf.Max(next.QuantizationLogicalPixels.x,next.QuantizationLogicalPixels.y)/_plan.Viewport.LogicalPixelsPerWorld;
                                foreach(var other in finalists.Skip(rank+1))
                                {
                                    // Native visible bounds enclose every alpha-run polygon;
                                    // rotate all corners and include filter/raster halo.
                                    var native=hit.VisibleBounds;float rotation=_proposals[donor][other.proposal].Rotation;
                                    var a=HiddenObjectGeometry.Transform(native.min,other.point,rotation,original.Scale);var b=HiddenObjectGeometry.Transform(native.max,other.point,rotation,original.Scale);
                                    var c=HiddenObjectGeometry.Transform(new Vector2(native.xMin,native.yMax),other.point,rotation,original.Scale);var d=HiddenObjectGeometry.Transform(new Vector2(native.xMax,native.yMin),other.point,rotation,original.Scale);
                                    var min=Vector2.Min(Vector2.Min(a,b),Vector2.Min(c,d));var max=Vector2.Max(Vector2.Max(a,b),Vector2.Max(c,d));
                                    var bounds=Rect.MinMaxRect(min.x-halo,min.y-halo,max.x+halo,max.y+halo);
                                    if(HiddenObjectGeometry.BoundsNear(bounds,next.WorstEmptyRect,0)){remainingDominated=false;break;}
                                }
                            }
                            _continuityTrials.Add(new ContinuityTrial{localContactCandidate=finalist.local,domainBounds=new[]{Domain(donor).x,Domain(donor).y,Domain(donor).width,Domain(donor).height},candidateNetMeasured=finalist.netMax>=0,coarseNextEmpty=finalist.netMax,coarseNextSum=finalist.netSum,sourceLossMeasured=!horizontal&&sourceCosts[donor]>=0,sourceRankingVisits=_continuity.SourceRankingWork,layoutEpoch=layoutEpoch,sourceLossEstimate=horizontal?0:sourceCosts[donor],afterWorstEmptyRect=new[]{next.WorstEmptyRect.x,next.WorstEmptyRect.y,next.WorstEmptyRect.width,next.WorstEmptyRect.height},afterWorstWindow=new[]{next.WorstWindow.x,next.WorstWindow.y,next.WorstWindow.width,next.WorstWindow.height},sourceCoverageExcluding=sourceCoverage,sourceX=original.Position.x,sourceY=original.Position.y,alphaKey=finalist.key.ToString("x16"),pass=pass,donor=donor,proposal=finalist.proposal,rank=rank,x=finalist.point.x,y=finalist.point.y,score=finalist.score,beforeMaximum=before.MaximumDeficit,beforeSum=before.SumDeficit,afterMaximum=next.MaximumDeficit,afterSum=next.SumDeficit,beforeEmpty=before.MaxThickEmptyRectFraction,afterEmpty=next.MaxThickEmptyRectFraction,accepted=improved,visits=_continuity.Work});
                            if(improved){committed=true;passImproved=true;_continuityRepairs++;movedDonors.Add(donor);sourceScores.Clear();sourceCosts.Clear();layoutEpoch++;break;}
                            _placed[donor]=false;SelectVariant(donor,originalProposal);Move(donor,original.Position,Domain(donor));_placed[donor]=true;RebuildPlacementIndex();
                            foreach(var step in _continuity.SetItem(donor,original))yield return step;
                            foreach(var step in _continuity.RestoreReport(before))yield return step;
                            if(remainingDominated){donorTrace.witnessPrunedFinalists=finalists.Count-rank-1;donorTrace.witnessRect=new[]{next.WorstEmptyRect.x,next.WorstEmptyRect.y,next.WorstEmptyRect.width,next.WorstEmptyRect.height};break;}
                        }
                        if(!committed&&pairAvailable&&_continuityValidations<24)
                        {
                            int movedOther=-1;foreach(var step in TryContinuityPair(donor,original,blockedPairs,pairTokens,pass,layoutEpoch,id=>movedOther=id))yield return step;
                            if(movedOther>=0){committed=true;passImproved=true;_continuityRepairs++;movedDonors.Add(donor);movedDonors.Add(movedOther);sourceScores.Clear();sourceCosts.Clear();layoutEpoch++;}
                        }
                    }
                    finally
                    {
                        donorTrace.geometricRejected=_geometryRejects-geometryStart;donorTrace.neighbourRejected=_neighbourRejects-neighbourStart;
                        if(!committed){_placed[donor]=false;SelectVariant(donor,originalProposal);Move(donor,original.Position,Domain(donor));_placed[donor]=true;RebuildPlacementIndex();}
                    }
                }
                if(!passImproved)break;
            }
            var report=_continuity.Report;report.GridVisits=_continuity.Work;
            _plan.Require(_plan.Settings[HiddenObjectSetting.ContinuityEnabled]==0||report.Passed,"LocalContinuityUnreachable","continuity","全局alpha占用="+report.GlobalCoverage+"，最差窗比="+report.WindowCoverageRatio+"，最大厚空矩形="+report.MaxThickEmptyRectFraction+"，接受补救="+_continuityRepairs+"，格访问="+report.GridVisits+"；未提交世界");
            _plan.Continuity=report;_plan.VisualOccupancy=_continuity;
        }
        private void Move(int i,Vector2 position,Rect domain)
        {
            position=new Vector2(Mathf.Clamp(position.x,domain.xMin,domain.xMax),Mathf.Clamp(position.y,domain.yMin,domain.yMax));
            var s=_spawns[i];_spawns[i]=s.WithPosition(position,Leaf(position));
            var box=HiddenObjectGeometry.Bounds(_local[i]);box.position+=position;_bounds[i]=box;
        }
        private void RebuildPlacementIndex()
        {
            Array.Clear(_actual,0,_actual.Length);Array.Clear(_actualArea,0,_actualArea.Length);_grid.Clear();_placedIds.Clear();
            foreach(var s in _spawns)if(_placed[s.InstanceId]){_actual[s.OwnerLeaf]++;_actualArea[s.OwnerLeaf]+=_areas[s.InstanceId];AddGrid(s.InstanceId);_placedIds.Add(s.InstanceId);}
        }
        [Serializable] private sealed class ResidualTrace
        {
            public int round,sweep,edgesBefore,edgesAfter,fixedPairs,candidatesBefore,candidatesAfter,translationUsed,translationLimit,roundLimit,remaining;
            public float deficitBefore,deficitAfter,maximumBefore,maximumAfter,displacement;public ConflictEdge[] conflicts;
            public string reason;public int[] active;public FailedSpawn[] before,after;
            public int[] groupMembers;public int geometryRejects,neighbourRejects;public FailedSpawn[] pairBefore,pairAfter;public PairReject[] pairRejects;
        }
        [Serializable] private sealed class ConflictEdge {public int a,b;public float deficit;}
        private readonly List<ResidualTrace> _residualTraces=new();
        private sealed class ConflictGraph
        { public readonly List<(int a,int b,float deficit)> edges=new();public float total,maximum;public int fixedPairs; }
        private ConflictGraph _conflictGraph;
        private IEnumerable<bool> MeasureConflicts(bool[] fixedItems)
        {
            var graph=new ConflictGraph();int work=0;
            for(int i=0;i<_spawns.Length;i++)for(int j=0;j<i;j++)
            {
                if(HiddenObjectGeometry.BoundsNear(_bounds[i],_bounds[j],Clearance(i,j)+.001f))
                {
                    float distance=_shapes[i].Distance(_shapes[j],_spawns[i].Position,_spawns[j].Position,Clearance(i,j)+.001f,ref _edgePairs,_edgeBudget);
                    _plan.Require(distance>=0,"GeometryBudgetExhausted","edgeBudget","残余冲突图达到同一几何预算");
                    float deficit=Clearance(i,j)+2*HiddenObjectGeometry.EPSILON-distance;
                    if(deficit>1e-5f){graph.edges.Add((i,j,deficit));graph.total+=deficit;graph.maximum=Mathf.Max(graph.maximum,deficit);if(fixedItems[i]&&fixedItems[j])graph.fixedPairs++;}
                }
                if((++work&63)==0)yield return false;
            }
            _conflictGraph=graph;
        }
        private FailedSpawn ResidualSpawn(int id)
        {var s=_spawns[id];var domain=Domain(id);return new FailedSpawn{domainX=domain.x,domainY=domain.y,domainWidth=domain.width,domainHeight=domain.height,id=id,item=_plan.Items[s.ItemIndex].Id,x=s.Position.x,y=s.Position.y,angle=s.Rotation,firstAngle=s.FirstProposalAngle,proposal=s.SelectedProposal,scale=s.Scale,padding=s.MotionPadding,band=_band[id],neighbourOf=_neighbourOf[id],placed=_placed[id]};}
        private IEnumerable<bool> RelocateResidual(bool[] fixedItems,int round,int sweep,int phaseLimit,int translationUsed,int translationLimit)
        {
            Stage("residualReplay");foreach(var step in MeasureConflicts(fixedItems))yield return step;var graph=_conflictGraph;_pairRejects.Clear();
            var trace=new ResidualTrace{round=round,sweep=sweep,edgesBefore=graph.edges.Count,edgesAfter=graph.edges.Count,deficitBefore=graph.total,deficitAfter=graph.total,maximumBefore=graph.maximum,maximumAfter=graph.maximum,fixedPairs=graph.fixedPairs,candidatesBefore=_attempts,translationUsed=translationUsed,translationLimit=translationLimit,roundLimit=phaseLimit,remaining=_candidateBudget-_attempts};
            int geometryBefore=_geometryRejects,neighboursBefore=_neighbourRejects;_lastPairBefore=_lastPairAfter=null;
            trace.conflicts=graph.edges.Select(edge=>new ConflictEdge{a=edge.a,b=edge.b,deficit=edge.deficit}).ToArray();_residualTraces.Add(trace);
            if(graph.edges.Count==0){trace.reason="NoConflict";yield break;}
            if(_attempts+256>phaseLimit){trace.reason="ReservedForLaterRound";yield break;}
            // A bounded partial cover removes one active subset; unrelated old conflicts remain obstacles.
            var victims=new HashSet<int>();
            for(int selection=0;selection<8;selection++)
            {
                var degrees=new float[_spawns.Length];
                foreach(var edge in graph.edges)if(!victims.Contains(edge.a)&&!victims.Contains(edge.b))
                {if(!fixedItems[edge.a])degrees[edge.a]+=edge.deficit;if(!fixedItems[edge.b])degrees[edge.b]+=edge.deficit;}
                int chosen=-1;float best=0;
                for(int i=0;i<degrees.Length;i++){float score=degrees[i]/Mathf.Sqrt(Mathf.Max(.001f,_areas[i]));if(score>best){best=score;chosen=i;}}
                if(chosen<0)break;victims.Add(chosen);
            }
            if(victims.Count==0){trace.reason="FixedPair";yield break;}
            var ids=victims.OrderByDescending(i=>SpatialFootprint(i)).ThenBy(i=>i).ToArray();var originals=ids.Select(i=>_spawns[i]).ToArray();
            trace.active=ids;trace.before=ids.Select(ResidualSpawn).ToArray();
            bool complete=false;int accepted=0;
            try
            {
                foreach(int id in ids)
                {
                    _placed[id]=false;RebuildPlacementIndex();bool found=false;int originalIndex=Array.IndexOf(ids,id);int count=_proposals[id].Length;var order=Enumerable.Range(0,count).OrderBy(k=>k==_spawns[id].SelectedProposal?0:1).ThenBy(k=>k).ToArray();
                    foreach(int proposal in order)
                    {
                        SelectVariant(id,proposal);Rect domain=default;bool valid=true;
                        try{domain=Domain(id);}catch(HiddenObjectDiagnostic error)when(error.Code=="LayoutCapacity"){valid=false;}
                        if(!valid){if(_attempts<phaseLimit)Charge();yield return false;continue;}
                        _candidateAnchors.Clear();_candidateAnchors.AddRange(_placedIds);
                        var random=new HiddenObjectRandom(_plan.Seed,HiddenObjectRandom.Mix(0x60c958f3^(uint)(round*129+sweep)^(uint)id*0x9e3779b9^(uint)proposal*0x521aa321));
                        for(int candidate=0;candidate<224/count&&_attempts<phaseLimit;candidate++)
                        {
                            Charge();Vector2 point;
                            if(candidate<16)
                            {
                                // Contact-scale steps retain narrow boundary pockets that coarse radial steps skip.
                                var origin=originals[originalIndex].Position;Vector2 push=Vector2.zero;float deficit=0;
                                foreach(var edge in graph.edges)if(edge.a==id||edge.b==id)
                                {int other=edge.a==id?edge.b:edge.a;push+=_shapes[id].Separation(_shapes[other],origin,_spawns[other].Position,Clearance(id,other)+.003f);deficit=Mathf.Max(deficit,edge.deficit);}
                                float small=Mathf.Max(.001f,deficit+4*HiddenObjectGeometry.EPSILON);float angle=(candidate%8)*Mathf.PI*.25f;
                                point=candidate==0?origin:candidate==1?origin+push:origin+push*(candidate<8?1:1.5f)+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*small*(candidate<8?.5f:1);
                                point=new Vector2(Mathf.Clamp(point.x,domain.xMin,domain.xMax),Mathf.Clamp(point.y,domain.yMin,domain.yMax));
                            }
                            else point=Candidate(id,domain,candidate,ref random);
                            if(Safe(id,point)){Move(id,point,domain);_placed[id]=true;RebuildPlacementIndex();found=true;}
                            yield return false;if(found)break;
                        }
                        _angleAttempts.Add(new AngleAttempt{instance=id,round=round,proposal=proposal,angle=_proposals[id][proposal].Rotation,result=found?"ResidualAccepted":"ResidualRejected"});
                        if(found||_attempts>=phaseLimit)break;
                    }
                    if(found)accepted++;
                    else{_placed[id]=false;SelectVariant(id,originals[originalIndex].SelectedProposal);Move(id,originals[originalIndex].Position,Domain(id));_placed[id]=true;RebuildPlacementIndex();}
                    if(_attempts>=phaseLimit)break;
                }
                if(accepted>0)
                {
                    foreach(var step in MeasureConflicts(fixedItems))yield return step;var after=_conflictGraph;
                    trace.edgesAfter=after.edges.Count;trace.deficitAfter=after.total;trace.maximumAfter=after.maximum;
                    // Safe certifies each moved item against every outside obstacle; this independent global graph must also improve.
                    if(after.edges.Count<graph.edges.Count&&after.total<graph.total-1e-5f){complete=true;_relocatedItems+=accepted;trace.reason="Accepted";}
                    else trace.reason="NoGlobalImprovement";
                }
                else
                {
                    _pairReplaySucceeded=false;
                    if(_attempts+256<=phaseLimit)foreach(var step in ReplayContactPair(fixedItems,graph,phaseLimit))yield return step;
                    if(_pairReplaySucceeded){complete=true;trace.reason="PairAccepted";trace.edgesAfter=_conflictGraph.edges.Count;trace.deficitAfter=_conflictGraph.total;trace.maximumAfter=_conflictGraph.maximum;}
                    else
                    {
                        trace.reason=_attempts>=phaseLimit?"PhaseBudget":"TrialFailed";
                        if(sweep>=63&&_attempts+64<=phaseLimit)
                        {
                            // Rebuild from current restored poses; history is only a group-selection hint.
                            foreach(var step in MeasureConflicts(fixedItems))yield return step;
                            var baseline=_conflictGraph;
                            _plan.Require(baseline.edges.Count==graph.edges.Count&&baseline.total==graph.total&&baseline.edges.Zip(graph.edges,(a,b)=>a.a==b.a&&a.b==b.b&&a.deficit==b.deficit).All(v=>v),"LocalReplayBaselineChanged","residual/group","成对回滚后的实际冲突图与本次起点不一致");
                            foreach(var step in ReplayGuidedLocalGroup(fixedItems,baseline,round,sweep,phaseLimit))yield return step;
                            if(_groupReplaySucceeded)
                            {
                                complete=true;trace.reason="GroupAccepted";trace.groupMembers=_groupReplayTraces.Last().members;
                                trace.edgesAfter=_conflictGraph.edges.Count;trace.deficitAfter=_conflictGraph.total;trace.maximumAfter=_conflictGraph.maximum;
                            }
                        }
                    }
                }
            }
            finally
            {
                if(!complete)for(int i=0;i<ids.Length;i++){int id=ids[i];_placed[id]=false;SelectVariant(id,originals[i].SelectedProposal);Move(id,originals[i].Position,Domain(id));_placed[id]=true;}
                trace.after=ids.Select(ResidualSpawn).ToArray();trace.candidatesAfter=_attempts;
                trace.geometryRejects=_geometryRejects-geometryBefore;trace.neighbourRejects=_neighbourRejects-neighboursBefore;trace.pairBefore=_lastPairBefore;trace.pairAfter=_lastPairAfter;trace.pairRejects=_pairRejects.ToArray();
                for(int i=0;i<ids.Length;i++)trace.displacement+=Vector2.Distance(originals[i].Position,_spawns[ids[i]].Position);
                RebuildPlacementIndex();
            }
        }
        [Serializable] private sealed class PairReject
        {public int a,b,trial,failed,blocker;public string kind;public float distance,ax,ay,bx,by,angleA,angleB;}
        private readonly List<PairReject> _pairRejects=new();
        private void RecordPairReject(int a,int b,int trial,int failed,Vector2 pa,Vector2 pb)
        {
            if(_pairRejects.Count>=256)return;
            _pairRejects.Add(new PairReject{a=a,b=b,trial=trial,failed=failed,blocker=_safeBlocker,kind=_safeRejectKind,distance=_safeRejectKind=="geometry"?_lastDistance:0,ax=pa.x,ay=pa.y,bx=pb.x,by=pb.y,angleA=_spawns[a].Rotation,angleB=_spawns[b].Rotation});
        }
        [Serializable] private sealed class GroupReplayTrace
        {
            public int round,sweep,candidatesBefore,candidatesAfter,orders,completeTrials,geometryRejected,neighbourRejected;
            public int[] members,representatives,neighboursBefore,neighboursAfter,neighbourDelta;public string trigger,reason;public FailedSpawn[] before,after;
            public int edgesBefore,edgesAfter;public float deficitBefore,deficitAfter;
        }
        [Serializable] private sealed class GroupSelectionTrace
        {public int round,sweep;public int[] members;public string trigger,reason;public bool selected;}
        private readonly List<GroupSelectionTrace> _groupSelections=new();
        private readonly List<GroupReplayTrace> _groupReplayTraces=new();
        private bool _groupReplaySucceeded;

        private List<(int[] ids,string trigger,float priority)> GuidedReplayGroups(bool[] fixedItems,ConflictGraph graph,int round,int sweep)
        {
            var groups=new List<(int[] ids,string trigger,float priority)>();
            // First choice: a real outside blocker observed by the exact pair Safe path.
            foreach(var rejects in _pairRejects.Where(r=>r.kind=="geometry"&&r.blocker>=0&&r.blocker!=r.a&&r.blocker!=r.b
                &&!fixedItems[r.a]&&!fixedItems[r.b]&&!fixedItems[r.blocker])
                .GroupBy(r=>string.Join(",",new[]{r.a,r.b,r.blocker}.OrderBy(i=>i))))
            {
                var row=rejects.First();var ids=new[]{row.a,row.b,row.blocker}.OrderBy(i=>i).ToArray();
                groups.Add((ids,"ExactPairBlocker",100+rejects.Count()));
            }
            // A bounded free conflict component is an alternative; no fixed node is removed
            // or used as a bridge to merge two components. Only <=5 free members qualify.
            var seen=new HashSet<int>();
            foreach(int seed in graph.edges.SelectMany(e=>new[]{e.a,e.b}).Where(i=>!fixedItems[i]).Distinct().OrderBy(i=>i))
            {
                if(!seen.Add(seed))continue;var queue=new Queue<int>();queue.Enqueue(seed);var component=new List<int>();
                while(queue.Count>0)
                {
                    int id=queue.Dequeue();component.Add(id);
                    foreach(var edge in graph.edges)
                    {
                        int other=edge.a==id?edge.b:edge.b==id?edge.a:-1;
                        if(other>=0&&!fixedItems[other]&&seen.Add(other))queue.Enqueue(other);
                    }
                }
                if(component.Count<3||component.Count>5)continue;
                int[] ids=component.OrderBy(i=>i).ToArray();float deficit=graph.edges.Where(e=>component.Contains(e.a)&&component.Contains(e.b)).Sum(e=>e.deficit);
                groups.Add((ids,"FreeConflictComponent",deficit));
            }
            var ranked=groups.GroupBy(g=>string.Join(",",g.ids)).Select(g=>g.OrderByDescending(v=>v.priority).First()).OrderByDescending(g=>g.priority).ThenBy(g=>g.ids[0]).ToList();
            var selected=new List<(int[] ids,string trigger,float priority)>();
            foreach(string kind in new[]{"ExactPairBlocker","FreeConflictComponent"})
            {int at=ranked.FindIndex(g=>g.trigger==kind);if(at>=0)selected.Add(ranked[at]);}
            foreach(var entry in ranked)if(selected.Count<3&&!selected.Any(g=>g.ids.SequenceEqual(entry.ids)))selected.Add(entry);
            foreach(var entry in ranked)if(_groupSelections.Count<256)
            {bool chosen=selected.Any(g=>g.ids.SequenceEqual(entry.ids));_groupSelections.Add(new GroupSelectionTrace{round=round,sweep=sweep,members=entry.ids,trigger=entry.trigger,selected=chosen,reason=chosen?"ReservedGroupType":"SelectionCap"});}
            return selected;
        }

        private IEnumerable<bool> ReplayGuidedLocalGroup(bool[] fixedItems,ConflictGraph before,int round,int sweep,int phaseLimit)
        {
            _groupReplaySucceeded=false;
            if(sweep<63||_attempts+64>phaseLimit)yield break;
            int callStart=_attempts,callLimit=Math.Min(phaseLimit,callStart+768);
            var groups=GuidedReplayGroups(fixedItems,before,round,sweep);int groupAt=0;
            foreach(var group in groups)
            {
                if(_attempts+32>callLimit)
                {if(_groupReplayTraces.Count<48)_groupReplayTraces.Add(new GroupReplayTrace{round=round,sweep=sweep,members=group.ids,trigger=group.trigger,reason="CallBudgetBeforeGroup",candidatesBefore=_attempts,candidatesAfter=_attempts,edgesBefore=before.edges.Count,edgesAfter=before.edges.Count,deficitBefore=before.total,deficitAfter=before.total});groupAt++;continue;}
                int[] ids=group.ids;
                if(ids.Length<3||ids.Length>5||ids.Any(i=>fixedItems[i]))continue;
                var originals=ids.Select(i=>_spawns[i]).ToArray();var originalShapes=ids.Select(i=>_shapes[i]).ToArray();
                var originalLocal=ids.Select(i=>_local[i]).ToArray();var originalWorld=ids.Select(i=>_world[i]).ToArray();var originalBounds=ids.Select(i=>_bounds[i]).ToArray();
                var originalPlaced=ids.Select(i=>_placed[i]).ToArray();bool commit=false;
                var trace=new GroupReplayTrace{round=round,sweep=sweep,members=(int[])ids.Clone(),trigger=group.trigger,
                    candidatesBefore=_attempts,edgesBefore=before.edges.Count,edgesAfter=before.edges.Count,deficitBefore=before.total,deficitAfter=before.total,before=ids.Select(ResidualSpawn).ToArray(),representatives=(int[])_uniqueRepresentatives.Clone(),neighboursBefore=_uniqueRepresentatives.Select(rep=>Neighbours(rep)).ToArray(),reason="NoFeasibleReplay"};
                int geometryStart=_geometryRejects,neighbourStart=_neighbourRejects;
                // A group gets at most 384 candidate charges; all groups also share 768.
                int groupLimit=Math.Min(callLimit,_attempts+Math.Min(384,(callLimit-_attempts)/Math.Max(1,groups.Count-groupAt)));groupAt++;
                try
                {
                    for(int ordering=0;ordering<2&&_attempts<groupLimit;ordering++)
                    {
                        trace.orders++;
                        int orderLimit=Math.Min(groupLimit,_attempts+Math.Min(192,(groupLimit-_attempts)/Math.Max(1,2-ordering)));
                        foreach(int id in ids)_placed[id]=false;
                        for(int p=0;p<ids.Length;p++){SelectVariant(ids[p],originals[p].SelectedProposal);Move(ids[p],originals[p].Position,Domain(ids[p]));}
                        RebuildPlacementIndex();
                        // Both orderings are finite and deterministic. No Random call, new
                        // angle, inventory mutation or change to fixed foundation is allowed.
                        int[] order=ordering==0?ids.OrderByDescending(SpatialFootprint).ThenBy(i=>i).ToArray():ids.OrderBy(SpatialFootprint).ThenByDescending(i=>i).ToArray();
                        var next=new int[ids.Length];int depth=0;
                        while(depth>=0&&_attempts<orderLimit)
                        {
                            if(depth==order.Length)
                            {
                                trace.completeTrials++;
                                foreach(var step in MeasureConflicts(fixedItems))yield return step;
                                bool improves=_conflictGraph.edges.Count<before.edges.Count&&_conflictGraph.total<before.total-1e-5f;
                                bool neighbours=_uniqueRepresentatives.All(rep=>Neighbours(rep)>=_plan.Settings[HiddenObjectSetting.NeighbourMin]&&Neighbours(rep)<=_plan.Settings[HiddenObjectSetting.NeighbourMax]);
                                if(improves&&neighbours)
                                {
                                    trace.edgesAfter=_conflictGraph.edges.Count;trace.deficitAfter=_conflictGraph.total;
                                    trace.reason="Accepted";commit=true;_groupReplaySucceeded=true;_relocatedItems+=ids.Length;yield break;
                                }
                                depth--;_placed[order[depth]]=false;RebuildPlacementIndex();yield return false;continue;
                            }
                            int id=order[depth],slot=Array.IndexOf(ids,id),count=_proposals[id].Length;
                            // Original pose first; then existing K-1 frozen poses. 16 local
                            // positions each; total DFS is stopped by the group/call ledgers.
                            if(next[depth]>=count*16)
                            {
                                next[depth]=0;_placed[id]=false;
                                SelectVariant(id,originals[slot].SelectedProposal);Move(id,originals[slot].Position,Domain(id));
                                depth--;if(depth>=0)_placed[order[depth]]=false;RebuildPlacementIndex();yield return false;continue;
                            }
                            int cursor=next[depth]++,poseRank=cursor/16,candidate=cursor%16;
                            int proposal=poseRank==0?originals[slot].SelectedProposal:poseRank<=originals[slot].SelectedProposal?poseRank-1:poseRank;
                            _placed[id]=false;SelectVariant(id,proposal);RebuildPlacementIndex();Charge();
                            Rect domain=default;bool valid=true;
                            try{domain=Domain(id);}catch(HiddenObjectDiagnostic error)when(error.Code=="LayoutCapacity"){valid=false;}
                            if(!valid){yield return false;continue;}
                            var origin=originals[slot].Position;Vector2 push=Vector2.zero;float deficit=0;
                            foreach(var edge in before.edges)if(edge.a==id||edge.b==id)deficit=Mathf.Max(deficit,edge.deficit);
                            // Pending group members use immutable original geometry/positions;
                            // committed prefix/outside items use their actual current poses.
                            for(int other=0;other<_spawns.Length;other++)if(other!=id)
                            {
                                int otherSlot=Array.IndexOf(ids,other);
                                var shape=otherSlot>=0&&!_placed[other]?originalShapes[otherSlot]:_shapes[other];
                                var position=otherSlot>=0&&!_placed[other]?originals[otherSlot].Position:_spawns[other].Position;
                                if((origin-position).sqrMagnitude>Mathf.Pow(_radii[id]+_radii[other]+Clearance(id,other)+.05f,2))continue;
                                push+=_shapes[id].Separation(shape,origin,position,Clearance(id,other)+.003f);
                            }
                            float stepSize=Mathf.Max(.001f,deficit+4*HiddenObjectGeometry.EPSILON);
                            float angle=(candidate%8)*Mathf.PI*.25f;
                            var tangent=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*stepSize*(candidate<8?.5f:2);
                            var point=candidate==0?origin:candidate==1?origin+push:origin+push*(candidate<8?1:1.5f)+tangent;
                            point=new Vector2(Mathf.Clamp(point.x,domain.xMin,domain.xMax),Mathf.Clamp(point.y,domain.yMin,domain.yMax));
                            if(Safe(id,point))
                            {
                                Move(id,point,domain);_placed[id]=true;RebuildPlacementIndex();depth++;if(depth<next.Length)next[depth]=0;
                            }
                            yield return false;
                        }
                    }
                    if(_attempts>=groupLimit)trace.reason="GroupOrPhaseBudget";
                }
                finally
                {
                    if(!commit)
                    {
                        foreach(int id in ids)_placed[id]=false;
                        for(int p=0;p<ids.Length;p++)
                        {
                            int id=ids[p];_spawns[id]=originals[p];_local[id]=originalLocal[p];_shapes[id]=originalShapes[p];
                            _world[id]=originalWorld[p];_bounds[id]=originalBounds[p];_placed[id]=originalPlaced[p];
                        }
                        _conflictGraph=before;
                    }
                    RebuildPlacementIndex();trace.after=ids.Select(ResidualSpawn).ToArray();trace.candidatesAfter=_attempts;
                    trace.geometryRejected=_geometryRejects-geometryStart;trace.neighbourRejected=_neighbourRejects-neighbourStart;trace.neighboursAfter=_uniqueRepresentatives.Select(rep=>Neighbours(rep)).ToArray();trace.neighbourDelta=trace.neighboursAfter.Zip(trace.neighboursBefore,(a,b)=>a-b).ToArray();
                    if(_groupReplayTraces.Count<48)_groupReplayTraces.Add(trace);
                }
            }
        }
        private bool _pairReplaySucceeded;
        private FailedSpawn[] _lastPairBefore,_lastPairAfter;
        private IEnumerable<bool> ReplayContactPair(bool[] fixedItems,ConflictGraph before,int phaseLimit)
        {
            // A fixed 256-candidate allowance for at most two highest-deficit movable pairs.
            int start=_attempts;
            foreach(var edge in before.edges.Where(e=>!fixedItems[e.a]&&!fixedItems[e.b]).OrderByDescending(e=>e.deficit).ThenBy(e=>e.a).Take(2))
            {
                int a=edge.a,b=edge.b;var originalA=_spawns[a];var originalB=_spawns[b];bool commit=false;
                _lastPairBefore=new[]{ResidualSpawn(a),ResidualSpawn(b)};
                _placed[a]=_placed[b]=false;RebuildPlacementIndex();
                try
                {
                    for(int trial=0;trial<64&&_attempts+2<=Math.Min(phaseLimit,start+256);trial++)
                    {
                        _placed[a]=_placed[b]=false;SelectVariant(a,trial<32?originalA.SelectedProposal:trial/8%_proposals[a].Length);SelectVariant(b,trial<32?originalB.SelectedProposal:trial/16%_proposals[b].Length);RebuildPlacementIndex();
                        Charge(2);var da=Domain(a);var db=Domain(b);
                        var push=_shapes[a].Separation(_shapes[b],originalA.Position,originalB.Position,Clearance(a,b)+.003f);
                        float share=(trial%4)/3f,step=Mathf.Max(.001f,edge.deficit+4*HiddenObjectGeometry.EPSILON);float angle=(trial/4%8)*Mathf.PI*.25f;
                        var tangent=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*step*(trial<32?.5f:1);
                        var pa=originalA.Position+push*share+tangent;pa=new Vector2(Mathf.Clamp(pa.x,da.xMin,da.xMax),Mathf.Clamp(pa.y,da.yMin,da.yMax));
                        var pb=originalB.Position-push*(1-share)+tangent;pb=new Vector2(Mathf.Clamp(pb.x,db.xMin,db.xMax),Mathf.Clamp(pb.y,db.yMin,db.yMax));
                        if(!Safe(a,pa)){RecordPairReject(a,b,trial,a,pa,pb);yield return false;continue;}
                        Move(a,pa,da);_placed[a]=true;RebuildPlacementIndex();
                        if(!Safe(b,pb)){RecordPairReject(a,b,trial,b,pa,pb);yield return false;continue;}
                        Move(b,pb,db);_placed[b]=true;RebuildPlacementIndex();
                        foreach(var stepResult in MeasureConflicts(fixedItems))yield return stepResult;
                        if(_conflictGraph.edges.Count<before.edges.Count&&_conflictGraph.total<before.total-1e-5f)
                        {commit=true;_pairReplaySucceeded=true;_relocatedItems+=2;yield break;}
                        yield return false;
                    }
                }
                finally
                {
                    if(!commit){_placed[a]=_placed[b]=false;SelectVariant(a,originalA.SelectedProposal);SelectVariant(b,originalB.SelectedProposal);Move(a,originalA.Position,Domain(a));Move(b,originalB.Position,Domain(b));_placed[a]=_placed[b]=true;}
                    RebuildPlacementIndex();
                    _lastPairAfter=new[]{ResidualSpawn(a),ResidualSpawn(b)};
                }
            }
            _conflictGraph=before;
        }
        private IEnumerable<bool> Relax(int round)
        {
            _relaxationSucceeded=false;
            // The already-valid representative neighbourhood is an immovable foundation.
            for(int i=0;i<_spawns.Length;i++)if((Array.IndexOf(_uniqueRepresentatives,i)>=0||_neighbourOf[i]>=0)&&!_placed[i])yield break;
            int n=_spawns.Length;var domains=new Rect[n];var fixedItems=new bool[n];var order=Enumerable.Range(0,n).ToArray();var random=new HiddenObjectRandom(_plan.Seed,0xa641c53d^(uint)round);
            for(int i=0;i<n;i++)
            {
                domains[i]=Domain(i);fixedItems[i]=Array.IndexOf(_uniqueRepresentatives,i)>=0||_neighbourOf[i]>=0;
                if(!_placed[i])Move(i,new Vector2(random.Between(domains[i].xMin,domains[i].xMax),random.Between(domains[i].yMin,domains[i].yMax)),domains[i]);
                _placed[i]=true;
            }
            _placedIds.Clear();_placedIds.AddRange(order);int work=0;
            int roundLimit=Math.Min(_candidateBudget,_attempts+(_candidateBudget-_attempts)/(3-round));
            int translationLimit=Math.Min(16384,Math.Max(0,roundLimit-_attempts-4096));int translationUsed=0;
            for(int sweep=0;sweep<=64;sweep++)
            {
                _relaxationSweeps++;int conflicts=0;
                if(sweep%4==0)for(int i=n-1;i>0;i--){int k=random.Range(i+1);(order[i],order[k])=(order[k],order[i]);}
                for(int a=0;a<n;a++)for(int b=a+1;b<n;b++)
                {
                    int i=order[a],j=order[b];
                    if(HiddenObjectGeometry.BoundsNear(_bounds[i],_bounds[j],Clearance(i,j)+.002f))
                    {
                        var separation=_shapes[i].Separation(_shapes[j],_spawns[i].Position,_spawns[j].Position,Clearance(i,j)+.003f);
                        float distance=separation.sqrMagnitude<1e-12f?Clearance(i,j)+.002f:_shapes[i].Distance(_shapes[j],_spawns[i].Position,_spawns[j].Position,Clearance(i,j)+.002f,ref _edgePairs,_edgeBudget);
                        _plan.Require(distance>=0,"GeometryBudgetExhausted","edgeBudget","全局平移修复达到精确边对预算");
                        if(distance<Clearance(i,j)+.001f)
                        {
                            conflicts++;if(fixedItems[i]&&fixedItems[j]||translationUsed+2>translationLimit||_attempts+2>roundLimit)continue;
                            var delta=separation;translationUsed+=2;
                            var beforeI=_spawns[i].Position;var beforeJ=_spawns[j].Position;
                            float share=fixedItems[i]?0:fixedItems[j]?1:_areas[j]/(_areas[i]+_areas[j]);
                            _plan.Require(Charge(2)<=_candidateBudget,"LayoutBudgetExhausted","candidateBudget","全局平移修复达到同一总候选预算");
                            if(!fixedItems[i])Move(i,beforeI+delta*share,domains[i]);
                            if(!fixedItems[j])Move(j,beforeJ-(delta-(_spawns[i].Position-beforeI)),domains[j]);
                            if(!fixedItems[i])Move(i,_spawns[i].Position+delta-((_spawns[i].Position-beforeI)-(_spawns[j].Position-beforeJ)),domains[i]);
                        }
                    }
                    if((++work&63)==0)yield return false;
                }
                bool neighbourMoved=false;
                foreach(int rep in _uniqueRepresentatives)
                {
                    int excess=Neighbours(rep)-(int)_plan.Settings[HiddenObjectSetting.NeighbourMax];
                    for(int change=0;change<excess;change++)
                    {
                        if(translationUsed>=translationLimit||_attempts>=roundLimit)break;
                        float radius=NeighbourRadius(rep),distance=float.PositiveInfinity;int selected=-1;Vector2 point=default;
                        var counts=_uniqueRepresentatives.Select(r=>Neighbours(r)).ToArray();int[] nextCounts=null;
                        for(int i=0;i<n;i++)if(!_target[i]&&!fixedItems[i]&&Vector2.Distance(_spawns[i].Position,_spawns[rep].Position)<=radius)
                        {
                            if(!HiddenObjectNeighbourRepair.TryExit(domains[i],_spawns[rep].Position,radius+.02f,_spawns[i].Position,out var exit))continue;
                            var predicted=new int[counts.Length];bool allowed=true;int beforeExcess=0,afterExcess=0;
                            for(int r=0;r<counts.Length;r++)
                            {
                                int representative=_uniqueRepresentatives[r];float rr=NeighbourRadius(representative);
                                int delta=(Vector2.Distance(exit,_spawns[representative].Position)<=rr?1:0)-(Vector2.Distance(_spawns[i].Position,_spawns[representative].Position)<=rr?1:0);
                                predicted[r]=counts[r]+delta;int previous=Math.Max(0,counts[r]-(int)_plan.Settings[HiddenObjectSetting.NeighbourMax]),next=Math.Max(0,predicted[r]-(int)_plan.Settings[HiddenObjectSetting.NeighbourMax]);
                                if(predicted[r]<_plan.Settings[HiddenObjectSetting.NeighbourMin]||next>previous)allowed=false;
                                beforeExcess+=previous;afterExcess+=next;
                            }
                            float moveDistance=(exit-_spawns[i].Position).sqrMagnitude;
                            if(allowed&&afterExcess<beforeExcess&&moveDistance<distance){selected=i;point=exit;distance=moveDistance;nextCounts=predicted;}
                        }
                        if(selected<0){if(_neighbourMoves.Count<256)_neighbourMoves.Add(new NeighbourMoveTrace{round=round,sweep=sweep,representative=rep,instance=-1,before=counts,after=counts});break;}
                        translationUsed++;Charge();var previousPosition=_spawns[selected].Position;
                        Move(selected,point,domains[selected]);neighbourMoved=true;
                        if(_neighbourMoves.Count<256)_neighbourMoves.Add(new NeighbourMoveTrace{round=round,sweep=sweep,representative=rep,instance=selected,x=previousPosition.x,y=previousPosition.y,nextX=point.x,nextY=point.y,before=counts,after=nextCounts,moved=true});
                    }
                }
                if(conflicts==0&&!neighbourMoved&&_uniqueRepresentatives.All(rep=>Neighbours(rep)>=_plan.Settings[HiddenObjectSetting.NeighbourMin]&&Neighbours(rep)<=_plan.Settings[HiddenObjectSetting.NeighbourMax]))
                {
                    _relaxationSucceeded=true;Array.Clear(_actual,0,_actual.Length);Array.Clear(_actualArea,0,_actualArea.Length);_grid.Clear();
                    foreach(var s in _spawns){_actual[s.OwnerLeaf]++;_actualArea[s.OwnerLeaf]+=_areas[s.InstanceId];AddGrid(s.InstanceId);}yield break;
                }
                if(sweep%8==7||translationUsed>=translationLimit)
                {
                    foreach(var step in RelocateResidual(fixedItems,round,sweep,roundLimit,translationUsed,translationLimit))yield return step;
                    // An accepted proposal changes its exact footprint and therefore its legal domain.
                    for(int i=0;i<n;i++)domains[i]=Domain(i);
                    if(_conflictGraph!=null&&_conflictGraph.edges.Count==0&&_uniqueRepresentatives.All(rep=>Neighbours(rep)<=_plan.Settings[HiddenObjectSetting.NeighbourMax]))
                    {_relaxationSucceeded=true;RebuildPlacementIndex();yield break;}
                    Stage("relaxation");
                }
                if(translationUsed>=translationLimit||_attempts>=roundLimit)break;
                yield return false;
            }
            // A final accepted local replay must get a bounded chance to finish its remaining component.
            // This uses the same round/global ledger and stops immediately on no strict progress.
            for(int tail=0;tail<4&&_attempts+2048<=roundLimit;tail++)
            {
                foreach(var step in MeasureConflicts(fixedItems))yield return step;var before=_conflictGraph;
                if(before.edges.Count==0){if(_uniqueRepresentatives.All(rep=>Neighbours(rep)<=_plan.Settings[HiddenObjectSetting.NeighbourMax])){_relaxationSucceeded=true;RebuildPlacementIndex();}yield break;}
                foreach(var step in RelocateResidual(fixedItems,round,65+tail,roundLimit,translationUsed,translationLimit))yield return step;
                for(int i=0;i<n;i++)domains[i]=Domain(i);
                if(_conflictGraph==null||_conflictGraph.edges.Count>=before.edges.Count||_conflictGraph.total>=before.total-1e-5f)break;
                if(_conflictGraph.edges.Count==0&&_uniqueRepresentatives.All(rep=>Neighbours(rep)<=_plan.Settings[HiddenObjectSetting.NeighbourMax])){_relaxationSucceeded=true;RebuildPlacementIndex();yield break;}
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        private IEnumerator<bool> RunLegacy()
        {
            var watch=Stopwatch.StartNew();foreach(var step in Initialize())yield return step;bool success=false;
            HiddenObjectSpawn[] bestBaseline=null;HiddenObjectContinuity bestOccupancy=null;int selectedRound=-1;
            bool compareBaselines=_plan.ScrollMode!=HiddenObjectScrollMode.Horizontal&&_plan.Settings[HiddenObjectSetting.ContinuityEnabled]>0;
            for(int round=0;round<3&&!success;round++)
            {
                // Retain the original three-round limit and a finite reserve for repair.
                if(bestBaseline!=null&&_attempts+(long)_spawns.Length*256+24*64>_candidateBudget)break;
                _placementGuide?.Invalidate();_rounds=round+1;_repairs=0;Array.Clear(_repairCounts,0,_repairCounts.Length);Array.Clear(_placed,0,_placed.Length);Array.Clear(_actual,0,_actual.Length);Array.Clear(_actualArea,0,_actualArea.Length);_grid.Clear();_placedIds.Clear();_repairHints.Clear();success=true;
                var random=new HiddenObjectRandom(_plan.Seed,0x367a04bd^(uint)round*0x9e3779b9);
                var pending=new LinkedList<int>(_order);
                while(pending.Count>0)
                {
                    int i=pending.First.Value;pending.RemoveFirst();
                    Stage("initialPlacement");
                    if(_placementGuide!=null)foreach(var guidedStep in _placementGuide.Refresh(_spawns,_bounds,_placed))yield return guidedStep;
                    Rect domain=default;bool found=false;Vector2 best=default;float bestScore=float.MinValue;
                    bool refineInitial=_placementGuide!=null&&_band[i]<0&&_neighbourOf[i]<0&&Array.IndexOf(_uniqueRepresentatives,i)<0;
                    var initialFinalists=refineInitial?new List<InitialSafeCandidate>():null;
                    _geometryRejects=_neighbourRejects=_acceptedCandidates=0;_lastConflict=-1;_lastDistance=-1;Array.Clear(_neighbourRejectsByRepresentative,0,_neighbourRejectsByRepresentative.Length);
                    int kCount=_proposals[i].Length,positions=256/kCount;
                    for(int proposal=0;proposal<kCount&&!found;proposal++)
                    {
                        SelectVariant(i,proposal);yield return false;bool validDomain=true;
                        try{domain=Domain(i);}catch(HiddenObjectDiagnostic error)when(error.Code=="LayoutCapacity"){validDomain=false;}
                        if(!validDomain)
                        {_plan.Require(Charge()<=_candidateBudget,"LayoutBudgetExhausted","candidateBudget","空角度域切换达到候选预算");_angleAttempts.Add(new AngleAttempt{instance=i,round=round,proposal=proposal,angle=_proposals[i][proposal].Rotation,result="AngleDomainEmpty"});yield return false;continue;}
                        var placement=new HiddenObjectRandom(_plan.Seed,HiddenObjectRandom.Mix(0x367a04bd^(uint)i*0x9e3779b9^(uint)round*0x7f4a7c15^(uint)proposal*0x521aa321));
                        _candidateAnchors.Clear();foreach(int anchor in _placedIds)if(_spawns[anchor].Position.x>=domain.xMin-_radii[i]*2&&_spawns[anchor].Position.x<=domain.xMax+_radii[i]*2)_candidateAnchors.Add(anchor);
                        int beforeGeometry=_geometryRejects,beforeNeighbour=_neighbourRejects;
                        for(int candidate=0;candidate<positions;candidate++)
                        {
                            _plan.Require(Charge()<=_candidateBudget,"LayoutBudgetExhausted","candidateBudget","候选="+_attempts+"，轮次="+_rounds+"，实例="+i+"，角度提案="+proposal+"；未证明数学不可装");
                            var point=Candidate(i,domain,candidate,ref placement);
                            if(Safe(i,point))
                            {
                                int leaf=Leaf(point);float basic=(_areaQuota[leaf]-_actualArea[leaf])/Mathf.Max(.01f,_areaQuota[leaf])*.4f+(candidate%2==1?(_plan.ScrollMode==HiddenObjectScrollMode.Horizontal?.3f:.08f):0)+CompositionScore(i,point);
                                float split=_placementGuide==null?0:_placementGuide.SplitScore(_spawns[i].WithPosition(point,-1),_bounds[i]);float noise=placement.Unit()*.1f;float score=basic+1.2f*split+noise;
                                if(initialFinalists!=null){initialFinalists.Add(new InitialSafeCandidate{spawn=_spawns[i].WithPosition(point,-1),bounds=_bounds[i],basic=basic,noise=noise,split=split,score=score,candidate=candidate});initialFinalists=initialFinalists.OrderByDescending(v=>v.score).Take(2).ToList();}
                                if(score>bestScore){best=point;bestScore=score;found=true;}
                            }
                            yield return false;if(candidate%16==15&&found)break;
                        }
                        _angleAttempts.Add(new AngleAttempt{instance=i,round=round,proposal=proposal,angle=_proposals[i][proposal].Rotation,result=found?"Accepted":"Rejected",geometryRejects=_geometryRejects-beforeGeometry,neighbourRejects=_neighbourRejects-beforeNeighbour});
                    }
                    if(!found)
                    {
                        RecordFailure(i,domain);
                        Stage("atomicRepair");foreach(var step in AtomicRepair(i,domain,round))yield return step;
                        if(_atomicSucceeded){_placementGuide?.Invalidate();continue;}
                        Stage("localRepair");var victims=_repairCounts[i]<2?Repair(i,domain,ref random):null;
                        if(victims!=null){_placementGuide?.Invalidate();for(int v=victims.Length-1;v>=0;v--)pending.AddFirst(victims[v]);pending.AddFirst(i);yield return false;continue;}
                        success=false;break;
                    }
                    if(initialFinalists!=null&&initialFinalists.Count>0){Stage("initialGuideRefinement");foreach(var step in RefineInitialSelection(i,round,initialFinalists,v=>best=v))yield return step;Stage("initialPlacement");}
                    _plan.Require(Safe(i,best),"LayoutStateChanged","initialPlacement","只读软评分后原Safe候选发生变化");var original=_spawns[i];int owner=Leaf(best);_spawns[i]=original.WithPosition(best,owner);_placed[i]=true;_actual[owner]++;_actualArea[owner]+=_areas[i];AddGrid(i);_placedIds.Add(i);_placementGuide?.Invalidate();
                }
                if(!success){Stage("relaxation");foreach(var step in Relax(round))yield return step;success=_relaxationSucceeded;}
                if(success&&compareBaselines)
                {
                    foreach(var step in MeasureContinuityBaseline(round))yield return step;
                    if(bestOccupancy==null||ContinuityImproves(_continuity.Report,bestOccupancy.Report))
                    {bestBaseline=(HiddenObjectSpawn[])_spawns.Clone();bestOccupancy=_continuity;selectedRound=round;}
                    if(!_continuity.Report.Passed&&round<2)success=false;
                }
            }
            if(bestBaseline!=null){RestoreContinuityBaseline(bestBaseline,bestOccupancy,selectedRound);success=true;}
            if(!success)
            {
                var details=FailureDetails();
                var last=_failures.Last();throw new HiddenObjectDiagnostic("LayoutBudgetExhausted",_plan.LevelId,"layout","同一完整清单3轮有界布局失败；实例="+last.instance+" "+last.item+"，已放="+last.placed+"，几何拒绝="+last.geometryRejects+"，邻域拒绝="+last.neighbourRejects+"；未提交部分世界或扩图"){Details=details};
            }
            foreach(var step in EnsureContinuity())yield return step;
            foreach(var step in FinalizeLayout(watch))yield return step;
        }
        private IEnumerable<bool> FinalizeLayout(Stopwatch watch)
        {
            Stage("finalValidation");var validation=Stopwatch.StartNew();float minDistance=float.MaxValue;
            // Reconstruct final geometry from the published transforms, independent of placement caches.
            var shapes=new Vector2[_spawns.Length][][];var boxes=new Rect[_spawns.Length];var finalShapes=new HiddenObjectShape[_spawns.Length];
            var leafAreas=new float[_leaves.Count];var scratchA=new List<Vector2>(520);var scratchB=new List<Vector2>(520);
            for(int i=0;i<_spawns.Length;i++)
            {
                var s=_spawns[i];shapes[i]=HiddenObjectGeometry.Transform(_plan.Items[s.ItemIndex],s.Position,s.Rotation,s.Scale);boxes[i]=HiddenObjectGeometry.Bounds(shapes[i]);finalShapes[i]=new HiddenObjectShape(shapes[i]);
                _globalLedger?.Visit(shapes[i].Sum(p=>p.Length)*2L,"final/geometry-metadata");
                for(int leaf=0;leaf<_leaves.Count;leaf++)if(HiddenObjectGeometry.BoundsNear(boxes[i],_leaves[leaf].rect,0))leafAreas[leaf]+=HiddenObjectGeometry.ClippedArea(shapes[i],_leaves[leaf].rect,scratchA,scratchB,_globalLedger);
                yield return false;
            }
            for(int i=0;i<_spawns.Length;i++)
            {
                _plan.Require(boxes[i].xMin>=_plan.Region.xMin+_padding[i]+_spacing*.5f-1e-5f&&boxes[i].xMax<=_plan.Region.xMax-_padding[i]-_spacing*.5f+1e-5f&&boxes[i].yMin>=_plan.Region.yMin+_padding[i]+_spacing*.5f-1e-5f&&boxes[i].yMax<=_plan.Region.yMax-_padding[i]-_spacing*.5f+1e-5f,"LayoutFinalInvalid","instance/"+i,"完整轮廓超地图边界");
                for(int j=0;j<i;j++)if(HiddenObjectGeometry.BoundsNear(boxes[i],boxes[j],_spacing*2+2*_maxPadding))
                {float d=finalShapes[i].Distance(finalShapes[j],Vector2.zero,Vector2.zero,Clearance(i,j)+.002f,ref _edgePairs,_edgeBudget);_plan.Require(d>=Clearance(i,j),"LayoutFinalInvalid","instances/"+j+"/"+i,"几何间距不足或预算耗尽："+d);minDistance=Mathf.Min(minDistance,d-_padding[i]-_padding[j]);}
                yield return false;
            }
            var bands=new int[_plan.Tasks.Count];var first=new int[bands.Length];var neighbours=new int[bands.Length];
            for(int t=0;t<bands.Length;t++)
            {
                var task=_plan.Tasks[t];var matches=_spawns.Where(s=>task.MatchesItem(s.ItemIndex)).ToArray();bands[t]=matches.Select(s=>_zones.Index(s.Position)).Distinct().Count();
                var initial=_zones.FirstView;first[t]=matches.Count(s=>{var b=boxes[s.InstanceId];float p=_padding[s.InstanceId];return b.xMin-p>=initial.xMin-1e-5f&&b.xMax+p<=initial.xMax+1e-5f&&b.yMin-p>=initial.yMin-1e-5f&&b.yMax+p<=initial.yMax+1e-5f;});
                neighbours[t]=Neighbours(_representatives[t]);int requiredBands=Math.Min(task.Supply,Math.Min(_bandCount,(int)_plan.Settings[HiddenObjectSetting.TargetBands]));
                int requiredFirst=FirstTask(t)&&!_plan.Settings.Legacy?Math.Min(task.Supply,Math.Max(1,Mathf.CeilToInt(task.Required*_plan.Settings[HiddenObjectSetting.FirstScreenFraction]))):0;
                _plan.Require(bands[t]>=requiredBands&&first[t]>=requiredFirst&&neighbours[t]>=_plan.Settings[HiddenObjectSetting.NeighbourMin]&&neighbours[t]<=_plan.Settings[HiddenObjectSetting.NeighbourMax],"TargetDistributionUnreachable","tasks/"+task.Id,"带="+bands[t]+"/"+requiredBands+" 首屏="+first[t]+"/"+requiredFirst+" 邻域="+neighbours[t]);
            }
            int cross=0;foreach(var s in _spawns){var b=boxes[s.InstanceId];var l=_leaves[s.OwnerLeaf].rect;if(b.xMin<l.xMin||b.xMax>l.xMax||b.yMin<l.yMin||b.yMax>l.yMax)cross++;}
            var coverage=new float[_bandCount];foreach(var s in _spawns){int zone=_zones.Index(s.Position);var r=_zones[zone];coverage[zone]+=_areas[s.InstanceId]/(r.width*r.height);}
            float mean=coverage.Average(),cv=Mathf.Sqrt(coverage.Sum(c=>(c-mean)*(c-mean))/coverage.Length)/Mathf.Max(mean,1e-6f);
            var leafCoverage=leafAreas.Select((a,i)=>a/(_leaves[i].rect.width*_leaves[i].rect.height)).ToArray();float leafMean=leafCoverage.Average();float leafCv=Mathf.Sqrt(leafCoverage.Sum(c=>(c-leafMean)*(c-leafMean))/leafCoverage.Length)/Mathf.Max(leafMean,1e-6f);
            var nonempty=coverage.Where(c=>c>0).ToArray();float nonemptyMean=nonempty.Average();float nonemptyCv=Mathf.Sqrt(nonempty.Sum(c=>(c-nonemptyMean)*(c-nonemptyMean))/nonempty.Length)/Mathf.Max(nonemptyMean,1e-6f);
            int rows=12,cols=Mathf.Clamp(Mathf.CeilToInt(_plan.Region.width/_plan.Region.height*rows),12,300);var occupied=new bool[rows*cols];int occupiedCount=0,whiteCells=0,whiteOccupied=0;
            for(int y=0;y<rows;y++)
            {
                for(int x=0;x<cols;x++)
                {
                    _globalLedger?.Visit(_spawns.Length+1,"final/diagnostic-cell");var point=new Vector2(_plan.Region.xMin+(x+.5f)*_plan.Region.width/cols,_plan.Region.yMin+(y+.5f)*_plan.Region.height/rows);bool hit=false;
                    for(int i=0;i<_spawns.Length;i++)if(boxes[i].Contains(point))
                    {var sp=_spawns[i];if(_plan.Items[sp.ItemIndex].HitShape.ContainsForLayout(HiddenObjectGeometry.Transform(point-sp.Position,Vector2.zero,-sp.Rotation,1/sp.Scale),_globalLedger,false)){hit=true;break;}}
                    occupied[y*cols+x]=hit;if(hit)occupiedCount++;
                    bool white=false;foreach(var w in _whiteSpaces){var d=point-w.center;if(d.x*d.x/(w.axes.x*w.axes.x)+d.y*d.y/(w.axes.y*w.axes.y)<1){white=true;break;}}
                    if(white){whiteCells++;if(hit)whiteOccupied++;}
                }
                yield return false;
            }
            _globalLedger?.Visit(3L*occupied.Length,"final/diagnostic-arrays");var visited=new bool[occupied.Length];var queue=new int[occupied.Length];int largest=0;
            for(int cell=0;cell<occupied.Length;cell++)if(!occupied[cell]&&!visited[cell])
            {
                int read=0,write=1;queue[0]=cell;visited[cell]=true;
                while(read<write){_globalLedger?.Visit(5,"final/diagnostic-flood");int c=queue[read++],x=c%cols,y=c/cols;Visit(c-1,x>0);Visit(c+1,x+1<cols);Visit(c-cols,y>0);Visit(c+cols,y+1<rows);}
                largest=Math.Max(largest,write);
                void Visit(int next,bool allowed){if(allowed&&!occupied[next]&&!visited[next]){visited[next]=true;queue[write++]=next;}}
            }
            // Native mesh-clipped alpha support measures physical size; placement fill and SizeClass are not visible area.
            var nativeAreas=new float[_plan.Items.Count];
            for(int itemIndex=0;itemIndex<_plan.Items.Count;itemIndex++)
            {
                var hit=_plan.Items[itemIndex].HitShape;int visible=0;
                for(int y=0;y<hit.Height;y++){for(int x=0;x<hit.Width;x++){_globalLedger?.Visit(1,"final/visible-pixel");if(hit.NativeVisible(x,y))visible++;}if((y&7)==7)yield return false;}
                nativeAreas[itemIndex]=visible*hit.Step.x*hit.Step.y;
            }
            var visibleAreas=_spawns.Select(sp=>Mathf.Max(1e-6f,nativeAreas[sp.ItemIndex]*sp.Scale*sp.Scale)).OrderBy(a=>a).ToArray();
            var aspect=_spawns.Select(sp=>{var b=_plan.Items[sp.ItemIndex].HitShape.VisibleBounds;return Mathf.Max(b.width/b.height,b.height/b.width);}).OrderBy(a=>a).ToArray();
            var paddingSorted=_padding.OrderBy(a=>a).ToArray();
            _plan.AngleDiagnostics=JsonUtility.ToJson(new AngleAttempts{attempts=_angleAttempts.ToArray()},true);
            _plan.Report=new HiddenObjectDistributionReport{SearchZones=Array.AsReadOnly(Enumerable.Range(0,_zones.Count).Select(i=>_zones[i]).ToArray()),SearchZoneCoverage=Array.AsReadOnly(coverage),BuiltAngleVariants=_builtVariants,ShapeConstructionMilliseconds=_shapeMilliseconds,ContinuityRepairs=_continuityRepairs,ContinuityValidations=_continuityValidations,FirstAngleAcceptanceFraction=(float)_spawns.Count(s=>s.SelectedProposal==0)/_spawns.Length,Leaves=Array.AsReadOnly(_leaves.Select((l,i)=>new HiddenObjectBspLeaf(l.rect,l.weight,_quota[i],_actual[i],l.depth,leafAreas[i])).ToArray()),BspNodes=_leaves.Count*2-1,CrossLeafCount=cross,LayoutRounds=_rounds,LocalRepairs=_totalRepairs,RelaxationSweeps=_relaxationSweeps,RelocatedItems=_relocatedItems,EdgePairs=_edgePairs,VisibleAreaP10=visibleAreas[Mathf.FloorToInt((visibleAreas.Length-1)*.1f)],VisibleAreaP90=visibleAreas[Math.Min(visibleAreas.Length-1,Mathf.CeilToInt(visibleAreas.Length*.9f)-1)],VisibleAreaMaximum=visibleAreas[visibleAreas.Length-1],VisibleAreaP90P10=visibleAreas[Math.Min(visibleAreas.Length-1,Mathf.CeilToInt(visibleAreas.Length*.9f)-1)]/visibleAreas[Mathf.FloorToInt((visibleAreas.Length-1)*.1f)],AspectP90=aspect[Math.Min(aspect.Length-1,Mathf.CeilToInt(aspect.Length*.9f)-1)],EmptyCellFraction=1-(float)occupiedCount/occupied.Length,LargestEmptyBlockFraction=(float)largest/occupied.Length,SoftWhiteSpaceOccupiedFraction=whiteCells==0?0:(float)whiteOccupied/whiteCells,PaddingP50=paddingSorted[paddingSorted.Length/2],PaddingP95=paddingSorted[Math.Min(paddingSorted.Length-1,Mathf.CeilToInt(paddingSorted.Length*.95f)-1)],MinimumDistance=minDistance,LocalCoverageCV=cv,LeafCoverageCV=leafCv,NonEmptyBandCoverageCV=nonemptyCv,TargetBands=Array.AsReadOnly(bands),FirstScreen=Array.AsReadOnly(first),Neighbours=Array.AsReadOnly(neighbours),FinalValidationMilliseconds=validation.Elapsed.TotalMilliseconds,SafeOccupancyEstimate=_spawns.Sum(s=>_areas[s.InstanceId]+(_spacing+2*_padding[s.InstanceId])*4*_radii[s.InstanceId]+Mathf.PI*Mathf.Pow(_spacing+2*_padding[s.InstanceId],2)*.25f)/(_plan.Region.width*_plan.Region.height)};
            for(int i=0;i<boxes.Length;i++){var b=boxes[i];float p=_padding[i];boxes[i]=Rect.MinMaxRect(b.xMin-p,b.yMin-p,b.xMax+p,b.yMax+p);_plan.Require(_plan.ScrollFrame.TryNearestCenter(boxes[i],_plan.ScrollFrame.InitialCenter,out _),"ItemUnreachable","instance/"+i,"完整运动包络不能在声明的可玩视窗内显示");yield return false;}
            _plan.SafetyBounds=Array.AsReadOnly(boxes);
            _continuity.Freeze();_plan.Attempts=_attempts;_plan.Spawns=Array.AsReadOnly(_spawns);_plan.LayoutMilliseconds=watch.Elapsed.TotalMilliseconds;
            yield break;
        }
        #endregion
    }
}
