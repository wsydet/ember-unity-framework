using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    [Serializable] public sealed class HiddenObjectAdaptiveGrowth
    {public Rect before {get;internal set;} public Rect after {get;internal set;} public int instance {get;internal set;} public int oldProposals {get;internal set;} public int newProposals {get;internal set;} public int oldAccepted {get;internal set;} public int newAccepted {get;internal set;} public int oldSafe {get;internal set;} public int newSafe {get;internal set;} public IReadOnlyList<HiddenObjectSpawn> PlacedBefore {get;internal set;}}
    [Serializable] public sealed class HiddenObjectAdaptiveFill
    {public int pass {get;internal set;} public int beforeCount {get;internal set;} public int afterCount {get;internal set;} public float beforeMaximum {get;internal set;} public float afterMaximum {get;internal set;} public float beforeSum {get;internal set;} public float afterSum {get;internal set;} public bool rolledBack {get;internal set;} public Rect region {get;internal set;}}
    public sealed class HiddenObjectAdaptivePlacement
    {
        public int Build {get;internal set;} public int Sequence {get;internal set;} public int InstanceId {get;internal set;} public int ItemIndex {get;internal set;} public int NeighbourOf {get;internal set;} public int EnablesLargerNeighbour {get;internal set;}
        public string Role {get;internal set;} public float SafetyFootprint {get;internal set;} public float ContourArea {get;internal set;} public int LargerUnplaced {get;internal set;} public Vector2 Position {get;internal set;}
    }
    /// <summary>诊断是构建结果的一部分，不授予失败候选进入World的权限。</summary>
    public sealed class HiddenObjectAdaptiveReport
    {
        public int BaseCount {get;internal set;}
        public int FinalCount {get;internal set;}
        public int Builds {get;internal set;}
        public int FillAttempts {get;internal set;}
        public int FillPasses {get;internal set;}
        public long Visits {get;internal set;}
        public long Edges {get;internal set;}
        public long FinalReserve {get;internal set;}
        public int Candidates {get;internal set;}
        public int FullMeasures {get;internal set;}
        public string Stage {get;internal set;}
        public Rect InitialRegion {get;internal set;}
        public Rect FinalRegion {get;internal set;}
        public IReadOnlyList<HiddenObjectAdaptiveGrowth> Growths {get;internal set;}
        public IReadOnlyList<HiddenObjectAdaptiveFill> Fill {get;internal set;}
        public IReadOnlyList<HiddenObjectSpawn> BaseSpawns {get;internal set;}
        public HiddenObjectContinuityReport BeforeFill {get;internal set;}
        public int MinimumWindowCenters {get;internal set;}
        public long OwnedBytesUpper {get;internal set;}
        public IReadOnlyList<HiddenObjectAdaptivePlacement> PlacementOrder {get;internal set;}
    }

    /// <summary>Adaptive唯一生产构建器。旧beam/donor求解器不参与此路径。</summary>
    internal sealed partial class HiddenObjectAdaptiveBuilder : IDisposable
    {
        internal const int STRATEGY_REVISION=2;
        #region 内部参数
        private sealed class Pose
        {
            internal HiddenObjectSpawn spawn;
            internal HiddenObjectOrientationChoice[] angles;
            internal HiddenObjectShape[] shapes;
            internal Rect[] bounds;
            internal float area;
            internal float footprint;
            internal bool target;
            internal int band=-1,near=-1;
        }
        private readonly HiddenObjectPlan _plan;
        private readonly List<int> _inventory;
        private readonly HiddenObjectLayoutLedger _ledger;
        private readonly List<Pose> _poses=new();
        private readonly List<int> _placed=new();
        private readonly List<HiddenObjectAdaptiveGrowth> _growths=new();
        private readonly List<HiddenObjectAdaptiveFill> _fill=new();
        private readonly List<HiddenObjectAdaptivePlacement> _placementOrder=new();
        private readonly Dictionary<int,int> _dependencyFor=new();
        private readonly List<(Rect rect,float weight,int depth)> _leaves=new();
        private readonly List<int> _representatives=new();
        private readonly int _baseCount,_totalCap,_fillCap;
        private readonly int[] _counts;
        private readonly int[] _itemVertices;
        private readonly HiddenObjectShape.BuildSourceUpperCache _buildCost;
        private readonly bool[] _similar;
        private int _measuredCount;
        private readonly List<Vector2> _touchFirst=new(12),_touchSecond=new(12);
        private readonly Vector2[][] _touchShape=new Vector2[1][];
        private readonly Vector2[][] _touchByLength=new Vector2[16][];
        private HiddenObjectContinuity _nativeCache,_occupancy;
        private HiddenObjectLayoutLedger.Reservation _reserve;
        private long _edges;
        private int _round,_passes,_fillAttempts;
        private int[] _order;
        private bool _found,_disposed;
        private HiddenObjectSpawn _selected;
        private float _selectedScore,_area;
        private HiddenObjectSearchZones _zones;
        internal string Stage {get;private set;}="adaptive/preflight";
        internal HiddenObjectAdaptiveReport Report=>_plan.AdaptiveReport;
        #endregion
        #region 内部方法
        private void Fee(long n,string phase)=>_ledger.Visit(n,phase);
        private void Require(bool value,string code,string field,string reason)=>_plan.Require(value,code,field,reason);
        private void Snapshot()
        {var r=Report;r.Visits=_ledger.Used;r.Edges=_edges;r.FinalReserve=_ledger.MandatoryRemaining;r.Candidates=_ledger.Candidates;r.FullMeasures=_ledger.FullMeasures;r.Stage=Stage;r.Builds=Math.Min(3,_round+1);r.FillAttempts=_fillAttempts;r.FillPasses=_passes;r.FinalCount=_placed.Count;r.FinalRegion=_plan.Region;}
        private Pose MakePose(int itemIndex,int id,bool fill)
        {
            Fee(1,"adaptive/build-upper/item-lookup");var item=_plan.Items[itemIndex];var settings=_plan.Settings;
            float lo=Mathf.Max(item.ScaleRange.x,settings[HiddenObjectSetting.ScaleMin]),hi=Mathf.Min(item.ScaleRange.y,settings[HiddenObjectSetting.ScaleMax]);
            if(item.ScaleRange.x==item.ScaleRange.y)lo=hi=item.ScaleRange.x;
            Require(hi>=lo,"TransformRangeConflict","item/"+item.Id,"作者尺度与难度范围无交集");
            var range=item.Orientation.Resolve(item.Rotation,settings[HiddenObjectSetting.Rotation],_plan.RotationDifficultyPolicy);
            var random=new HiddenObjectRandom(_plan.Seed,fill?HiddenObjectRandom.Mix(0xf117a084^(uint)id):0x4af209b7);
            // Base scale stream consumes one value per base instance, exactly as the old stream.
            if(!fill)for(int i=0;i<id;i++)random.Unit();
            float scale=item.Size*random.Between(lo,hi),radius=HiddenObjectMotionEnvelope.Radius(item,HiddenObjectMotionEnvelope.Pivot(item),scale);
            float padding=HiddenObjectMotionEnvelope.PaddingForRecipe(radius,_plan.EffectRecipe);
            int count=range.Variable?4:1;var angles=new HiddenObjectOrientationChoice[count];
            for(int k=0;k<count;k++)angles[k]=range.Sample(_plan.Seed,item.Id,fill?100000+id:id,k);
            float smallest=_plan.EffectRecipe.Limits.Capture.ScaleMin*Mathf.Min(1,_plan.EffectRecipe.Limits.PressScaleMin);
            float shortWorld=Mathf.Min(item.HitShape.VisibleBounds.width,item.HitShape.VisibleBounds.height)*item.Size*lo*smallest;
            float coreWorld=item.HitShape.CoreSide*item.Size*lo*smallest/range.WorstCoreDenominator(_plan.EffectRecipe.Limits.Capture.RotationMax);
            float dp=shortWorld*_plan.Viewport.LogicalPixelsPerWorld,core=coreWorld*_plan.Viewport.LogicalPixelsPerWorld;
            Require(dp>=18&&core>=8&&shortWorld*_plan.Viewport.ActualPixelsPerWorld>=24&&coreWorld*_plan.Viewport.ActualPixelsPerWorld>=12,"RotationClickSizeConflict","item/"+item.Id,"全许可最坏显示/核心="+dp+"/"+core+"dp360；实际="+shortWorld*_plan.Viewport.ActualPixelsPerWorld+"/"+coreWorld*_plan.Viewport.ActualPixelsPerWorld+"px");
            _plan.MinimumLogicalPixels=Mathf.Min(_plan.MinimumLogicalPixels,dp);_plan.MinimumCorePixels=Mathf.Min(_plan.MinimumCorePixels,core);
            var p=new Pose{angles=angles,shapes=new HiddenObjectShape[count],bounds=new Rect[count],target=_plan.Tasks.Any(t=>t.MatchesItem(itemIndex))};
            foreach(var c in item.Contours)p.area+=Mathf.Abs(HiddenObjectGeometry.Area(c.Points))*scale*scale;
            foreach(var angle in angles)
            {
                var matrix=HiddenObjectMotionEnvelope.Base(Vector2.zero,angle.Rotation,scale);var min=new Vector2(float.MaxValue,float.MaxValue);var max=new Vector2(float.MinValue,float.MinValue);
                foreach(var contour in item.Contours)foreach(var vertex in contour.Points){var point=(Vector2)matrix.MultiplyPoint3x4(vertex);min=Vector2.Min(min,point);max=Vector2.Max(max,point);}
                float margin=settings.Spacing+2*padding;p.footprint=Mathf.Max(p.footprint,(max.x-min.x+margin)*(max.y-min.y+margin));
            }
            var a=angles[0];p.spawn=new HiddenObjectSpawn(id,itemIndex,Vector2.zero,a.Rotation,radius,scale,-1,a.BaseAngle,a.JitterAngle,a.Choice,item.Orientation.VisualRole,padding,0,0,a.Rotation);
            Fee(128+_itemVertices[itemIndex]*(4L+angles.Length),"adaptive/pose-and-range");return p;
        }
        private readonly HiddenObjectShape.BuildWorkspace _shapeWork;
        private readonly HiddenObjectShape.DistanceCursor _distanceWork;
        private readonly Action<long> _shapeFee,_distanceFee,_pairRecord;
        private IEnumerable<bool> Variant(Pose p,int k)
        {
            if(p.shapes[k]!=null)yield break;
            foreach(var step in HiddenObjectShape.CreateSteps(_plan.Items[p.spawn.ItemIndex],p.angles[k].Rotation,p.spawn.Scale,_shapeWork,_shapeFee,(shape,box)=>{p.shapes[k]=shape;p.bounds[k]=box;}))yield return step;
        }
        private IEnumerable<bool> DistanceSteps(HiddenObjectShape a,HiddenObjectShape b,Vector2 position,Vector2 other,float cutoff,Action<float> complete)
        {
            using(var query=_distanceWork.Begin(a,b,position,other,cutoff,_edges,20000000,_distanceFee,_pairRecord))
            {while(!query.Advance(32))yield return false;complete(query.Result);}
        }
        private Rect Box(HiddenObjectSpawn s)
        {var b=_poses[s.InstanceId].bounds[s.SelectedProposal];b.position+=s.Position;return b;}
        private float Clearance(Pose a,Pose b)=>_plan.Settings.Spacing+a.spawn.MotionPadding+b.spawn.MotionPadding;
        private IEnumerable<bool> Neighbours(int rep,Vector2? extra,Action<int> complete)
        {
            float radius=Mathf.Sqrt(_poses[rep].area/Mathf.PI)*4;int count=0,work=0;
            foreach(int i in _placed){Fee(1,"adaptive/neighbour");if(!_poses[i].target&&Vector2.Distance(_poses[i].spawn.Position,_poses[rep].spawn.Position)<=radius)count++;if((++work&31)==0)yield return false;}
            if(extra.HasValue&&Vector2.Distance(extra.Value,_poses[rep].spawn.Position)<=radius)count++;complete(count);
        }
        private IEnumerable<bool> Safe(int id,int k,Vector2 point,Action<bool> complete)
        {
            var p=_poses[id];var b=p.bounds[k];b.position+=point;float margin=p.spawn.MotionPadding+_plan.Settings.Spacing*.5f;
            if(b.xMin<_plan.Region.xMin+margin||b.xMax>_plan.Region.xMax-margin||b.yMin<_plan.Region.yMin+margin||b.yMax>_plan.Region.yMax-margin){complete(false);yield break;}
            foreach(int other in _placed)
            {
                var q=_poses[other];float clearance=Clearance(p,q);Fee(1,"adaptive/safe-bounds");
                if(HiddenObjectGeometry.BoundsNear(b,Box(q.spawn),clearance))
                {
                    float distance=0;foreach(var step in DistanceSteps(p.shapes[k],q.shapes[q.spawn.SelectedProposal],point,q.spawn.Position,clearance+HiddenObjectGeometry.EPSILON,v=>distance=v))yield return step;
                    Require(distance>=0,"AdaptiveWorkBudgetExhausted","edges","精确几何达到20M边对；费用不退款");
                    if(distance<clearance+HiddenObjectGeometry.EPSILON){complete(false);yield break;}
                }
                yield return false;
            }
            if(!p.target)foreach(int rep in _placed)
            {if(!_poses[rep].target)continue;int neighbours=0;foreach(var step in Neighbours(rep,point,v=>neighbours=v))yield return step;if(neighbours>_plan.Settings[HiddenObjectSetting.NeighbourMax]){complete(false);yield break;}yield return false;}
            else
            {
                float r=Mathf.Sqrt(p.area/Mathf.PI)*4;int n=0;
                foreach(int other in _placed){Fee(1,"adaptive/target-neighbour");if(!_poses[other].target&&Vector2.Distance(point,_poses[other].spawn.Position)<=r)n++;yield return false;}
                if(n>_plan.Settings[HiddenObjectSetting.NeighbourMax]){complete(false);yield break;}
            }
            complete(true);
        }
        private void MakeBsp()
        {
            _leaves.Clear();var pending=new Queue<(Rect rect,int depth)>();pending.Enqueue((_plan.Region,0));var random=new HiddenObjectRandom(_plan.Seed,0x881e30ab);
            while(pending.Count>0)
            {
                var n=pending.Dequeue();Fee(8,"adaptive/bsp");float expected=_baseCount*n.rect.width*n.rect.height/(_plan.Region.width*_plan.Region.height);bool x=n.rect.width/n.rect.height>1.35f||(n.rect.width/n.rect.height>.75f&&random.Unit()<.5f);
                float side=x?n.rect.width:n.rect.height;
                if(n.depth>=6||expected<=14||side<5.8f){float variation=_plan.Settings[HiddenObjectSetting.DensityVariation];_leaves.Add((n.rect,random.Between(1-variation,1+variation),n.depth));continue;}
                float split=side*random.Between(.35f,.65f);var a=n.rect;var b=a;if(x){a.width=split;b.xMin=a.xMax;}else{a.height=split;b.yMin=a.yMax;}pending.Enqueue((a,n.depth+1));pending.Enqueue((b,n.depth+1));
            }
            _zones=new HiddenObjectSearchZones(_plan.ScrollFrame);
        }
        private int Leaf(Vector2 p){for(int i=0;i<_leaves.Count;i++)if(_leaves[i].rect.Contains(p))return i;return _leaves.Count-1;}
        private bool First(int t)=>_plan.Mode==HiddenObjectQueueMode.Grouped?_plan.Tasks[t].Group==0:t<_plan.Slots;
        private IEnumerable<bool> AllocateTargets()
        {
            // Pay the entire prefix before reset, matching, scratch zeroing or sorting.
            Fee(TargetPrefixUpper(_poses.Count,_plan.Tasks.Count,_zones.Count),"adaptive/target-prefix-upper");
            Fee(ScheduleUpper(_baseCount),"adaptive/largest-first-schedule");
            Require(_plan.CaptureOwnedBytesUpper+(_plan.Properties?.CaptureBytesUpper??0)+8L*1024*1024+ScheduleBytes(_baseCount)+TargetPrefixBytes(_poses.Count,_plan.Tasks.Count,_zones.Count)<=64L*1024*1024,"AdaptiveMemoryBudget","schedule","Stable schedule scratch exceeds owned capacity");
            foreach(var step in AllocateTargetPrefix())yield return step;
            var keys=new ScheduleKey[_baseCount];var parents=new int[_baseCount];
            for(int i=0;i<_baseCount;i++){keys[i]=new ScheduleKey(i,_poses[i].footprint,_poses[i].target,HiddenObjectRandom.Mix((uint)i^(uint)_plan.Seed));parents[i]=_poses[i].near;if((i&31)==31)yield return false;}
            _dependencyFor.Clear();
            foreach(var step in StableSchedule(keys,parents,order=>_order=order,(parent,largest)=>_dependencyFor[parent]=largest))yield return step;
        }
        private Rect Domain(int id,int k)
        {
            var p=_poses[id];return _zones.LegalCenters(p.band,p.bounds[k],p.spawn.MotionPadding+_plan.Settings.Spacing*.5f);
        }
        private IEnumerable<bool> Score(int id,Vector2 point,Action<float> complete)
        {
            float nearest=10;int leaf=Leaf(point);float area=0;int work=0;
            foreach(int other in _placed){Fee(2,"adaptive/score");nearest=Mathf.Min(nearest,Vector2.Distance(point,_poses[other].spawn.Position));if(Leaf(_poses[other].spawn.Position)==leaf)area+=_poses[other].area;if((++work&31)==0)yield return false;}
            var l=_leaves[leaf];complete(Mathf.Min(4,nearest)*.25f-area/(l.rect.width*l.rect.height*l.weight)*4);
        }
        private IEnumerable<bool> TryPlace(int id,int batches,Rect? oldRegion=null,Rect? fillRect=null)
        {
            _found=false;_selectedScore=float.MinValue;var p=_poses[id];
            for(int batch=0;batch<batches&&!_found;batch++)for(int k=0;k<p.angles.Length;k++)
            {
                foreach(var step in Variant(p,k))yield return step;yield return false;var domain=Domain(id,k);var random=new HiddenObjectRandom(_plan.Seed,HiddenObjectRandom.Mix((uint)(id*719+_round*1877+k*311+batch*5147+_growths.Count*7919+_passes*19001)));
                int positions=24/p.angles.Length;
                for(int slot=0;slot<positions;slot++)
                {
                    _ledger.Candidate(1);if(fillRect.HasValue){_fillAttempts++;Require(_fillAttempts<=_fillCap*96,"AdaptiveFillBudgetExhausted","fill/attempts","全job补空尝试已用尽");}
                    if(domain.width<=0||domain.height<=0){yield return false;continue;}
                    Rect area=domain;bool newArea=false;
                    if(fillRect.HasValue)
                    {var f=fillRect.Value;area=Rect.MinMaxRect(Mathf.Max(domain.xMin,f.xMin),Mathf.Max(domain.yMin,f.yMin),Mathf.Min(domain.xMax,f.xMax),Mathf.Min(domain.yMax,f.yMax));if(area.width<=0||area.height<=0){yield return false;continue;}}
                    else if(oldRegion.HasValue)
                    {
                        var old=oldRegion.Value;var trace=_growths[_growths.Count-1];
                        if(slot<positions/2){area=Intersection(domain,old);trace.oldProposals++;}
                        else{newArea=true;var added=_plan.Region.width>old.width?new Rect(old.xMax,_plan.Region.yMin,_plan.Region.xMax-old.xMax,_plan.Region.height):new Rect(_plan.Region.xMin,_plan.Region.yMin,_plan.Region.width,old.yMin-_plan.Region.yMin);area=Intersection(domain,added);trace.newProposals++;}
                        if(area.width<=0||area.height<=0){yield return false;continue;}
                    }
                    else if(p.band<0&&p.near<0&&slot%3!=0)
                    {int leaf=random.Range(_leaves.Count);area=Intersection(domain,_leaves[leaf].rect);if(area.width<=0||area.height<=0)area=domain;}
                    var point=new Vector2(random.Between(area.xMin,area.xMax),random.Between(area.yMin,area.yMax));
                    int nearCount=0;if(p.near>=0)foreach(var step in Neighbours(p.near,null,v=>nearCount=v))yield return step;
                    if(p.near>=0&&nearCount<_plan.Settings[HiddenObjectSetting.NeighbourMin])
                    {
                        float radius=Mathf.Sqrt(_poses[p.near].area/Mathf.PI)*4;
                        float a=random.Between(0,Mathf.PI*2),r=random.Between(1.3f,radius*.95f);point=_poses[p.near].spawn.Position+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r;point=new Vector2(Mathf.Clamp(point.x,area.xMin,area.xMax),Mathf.Clamp(point.y,area.yMin,area.yMax));
                        if(Vector2.Distance(point,_poses[p.near].spawn.Position)>radius){yield return false;continue;}
                    }
                    bool safe=false;foreach(var step in Safe(id,k,point,v=>safe=v))yield return step;
                    if(safe)
                    {
                        var spawn=p.spawn.WithOrientation(p.angles[k],k,p.angles[0].Rotation).WithPosition(point,Leaf(point));
                        if(fillRect.HasValue&&!NativeTouches(spawn,fillRect.Value)){yield return false;continue;}
                        float score=0;foreach(var step in Score(id,point,v=>score=v))yield return step;score+=random.Unit()*.02f;
                        if(score>_selectedScore){_selected=spawn;_selectedScore=score;_found=true;}
                        if(oldRegion.HasValue){var trace=_growths[_growths.Count-1];if(newArea)trace.newSafe++;else trace.oldSafe++;}
                    }
                    yield return false;
                }
            }
        }
        private static Rect Intersection(Rect a,Rect b)=>Rect.MinMaxRect(Mathf.Max(a.xMin,b.xMin),Mathf.Max(a.yMin,b.yMin),Mathf.Min(a.xMax,b.xMax),Mathf.Min(a.yMax,b.yMax));
        private bool NativeTouches(HiddenObjectSpawn spawn,Rect patch)
        {
            var m=HiddenObjectMotionEnvelope.Base(spawn.Position,spawn.Rotation,spawn.Scale);var polygons=_nativeCache.FrozenNative(spawn.ItemIndex);
            for(int n=0;n<polygons.Count;n++)
            {
                var polygon=polygons[n];Fee(polygon.Length,"adaptive/fill/native-touch");
                Require(polygon.Length<_touchByLength.Length,"NativePolygonInvalid","fill/native","native clipped triangle exceeds bounded scratch");
                var transformed=_touchByLength[polygon.Length]??=new Vector2[polygon.Length];
                for(int i=0;i<polygon.Length;i++)transformed[i]=m.MultiplyPoint3x4(polygon[i]);_touchShape[0]=transformed;
                if(HiddenObjectGeometry.Bounds(_touchShape).Overlaps(patch)&&HiddenObjectGeometry.ClippedArea(_touchShape,patch,_touchFirst,_touchSecond,_ledger)>1e-8f)return true;
            }
            return false;
        }
        private IEnumerable<bool> ReserveFinal(bool finalKnown=false)
        {
            _reserve?.Dispose();_reserve=null;
            var all=_poses.Select(p=>p.spawn).ToArray();var angles=_poses.Select(p=>p.angles).ToArray();Fee(all.Length*2L,"adaptive/certificate-input");
            var sizing=new HiddenObjectContinuity(_plan,_totalCap,_ledger,_nativeCache,true);
            Require((long)sizing.FineColumns*sizing.FineRows<=262144&&HiddenObjectContinuity.WindowViews(_plan.ScrollFrame).Count<=64,"AdaptiveResolutionBudget","grid/windows","上限262144格/64窗，不能降精度");
            HiddenObjectContinuity.FullCostBound bound=null;
            foreach(var step in sizing.CertifyFullMeasure(all,angles,v=>bound=v,false))yield return step;
            long finish=20000+all.Length*2048L;
            foreach(var pose in _poses){Fee(1,"adaptive/build-upper/item-lookup");finish+=_buildCost.Get(_itemVertices[pose.spawn.ItemIndex]);}
            if(finalKnown)for(int i=0;i<_placed.Count;i++)for(int j=0;j<i;j++)
            {
                Fee(1,"adaptive/final-source-certificate");float c=Clearance(_poses[i],_poses[j]);
                if(HiddenObjectGeometry.BoundsNear(Box(_poses[i].spawn),Box(_poses[j].spawn),c))
                {long sourceUpper=0;foreach(var step in HiddenObjectShape.CertifyDistanceSource(_poses[i].shapes[_poses[i].spawn.SelectedProposal],_poses[j].shapes[_poses[j].spawn.SelectedProposal],_poses[i].spawn.Position,_poses[j].spawn.Position,c+HiddenObjectGeometry.EPSILON,_distanceWork,n=>Fee(n,"adaptive/final-source-certificate"),v=>sourceUpper=v))yield return step;finish+=sourceUpper;}
                yield return false;
            }
            // Pure capacity bound: initial zones do not exist yet, growth zones may be stale.
            // Legal H/V have at most5 screens; Both SearchZones explicitly caps its count at24.
            Report.OwnedBytesUpper=8L*1024*1024+16384+ScheduleBytes(_baseCount)+TargetPrefixBytes(_poses.Count,_plan.Tasks.Count,24)+HiddenObjectShape.BuildSourceUpperCache.CapacityBytesUpper+_itemVertices.Length*4L+_plan.CaptureOwnedBytesUpper+(_plan.Properties?.CaptureBytesUpper??0)+_poses.Sum(p=>p.angles.Length*_itemVertices[p.spawn.ItemIndex]*320L)+(long)sizing.FineColumns*sizing.FineRows*32;
            Require(Report.OwnedBytesUpper<=64L*1024*1024,"AdaptiveMemoryBudget","ownedBytes","当前自有缓冲/几何/缓存保守容量超过64MiB");
            Require(bound.total+finish+24<=_ledger.Free,"AdaptiveWorkBudgetExhausted","finalReserve","当前完整终验/封口储备不能支付；used="+_ledger.Used+" upper="+(bound.total+finish)+" free="+_ledger.Free);
            _reserve=_ledger.ReserveNamed("adaptive/final-native-and-seal",bound.total+finish);Snapshot();
        }
        private bool CanGrow()
        {
            if(_growths.Count>=_plan.Adaptive.MaximumGrowths)return false;var r=NextRegion();var v=_plan.Viewport.VisibleWorldSize;
            return r.width*r.height<=v.x*v.y*_plan.Adaptive.MaximumScreens+1e-3f&&(_plan.ScrollMode!=HiddenObjectScrollMode.Both||r.width<=v.x*2.5f+1e-4f&&r.height<=v.y*2.5f+1e-4f);
        }
        private Rect NextRegion()
        {
            var r=_plan.Region;var v=_plan.Viewport.VisibleWorldSize;bool x=_plan.ScrollMode==HiddenObjectScrollMode.Horizontal||_plan.ScrollMode==HiddenObjectScrollMode.Both&&r.width/v.x<=r.height/v.y;
            if(x)r.width+=v.x*.25f;else{r.yMin-=v.y*.25f;}return r;
        }
        private IEnumerable<bool> Service(bool throwing,Action<bool> complete)
        {
            bool ok=true;var frame=_plan.ScrollFrame;var first=frame.View(frame.InitialCenter);
            for(int t=0;t<_plan.Tasks.Count;t++)
            {
                var task=_plan.Tasks[t];var matches=_placed.Where(i=>task.MatchesItem(_poses[i].spawn.ItemIndex)).ToArray();
                int bands=matches.Select(i=>_zones.Index(_poses[i].spawn.Position)).Distinct().Count();
                int requiredBands=Math.Min(task.Supply,Math.Min(_zones.Count,(int)_plan.Settings[HiddenObjectSetting.TargetBands]));int firstCount=0;
                foreach(int i in matches){var b=Box(_poses[i].spawn);float p=_poses[i].spawn.MotionPadding;if(b.xMin-p>=first.xMin&&b.xMax+p<=first.xMax&&b.yMin-p>=first.yMin&&b.yMax+p<=first.yMax)firstCount++;Fee(8,"adaptive/service");}
                int requiredFirst=First(t)?Math.Min(task.Supply,Math.Max(1,Mathf.CeilToInt(task.Required*_plan.Settings[HiddenObjectSetting.FirstScreenFraction]))):0;
                bool valid=bands>=requiredBands&&firstCount>=requiredFirst;int neighbours=0;
                if(valid){foreach(var step in Neighbours(_representatives[t],null,v=>neighbours=v))yield return step;valid=neighbours>=_plan.Settings[HiddenObjectSetting.NeighbourMin];}
                if(throwing)Require(valid,"TargetDistributionUnreachable","task/"+task.Id,"最终域 带="+bands+"/"+requiredBands+" 首屏="+firstCount+"/"+requiredFirst);ok&=valid;
            }
            complete(ok);
        }
        private IEnumerable<bool> Measure(bool final=false,bool rebuild=false)
        {
            _ledger.BeginFullMeasure();Stage=final?"adaptive/final-native":"adaptive/native-measure";
            if(final||rebuild||_occupancy==null)
            {
                yield return false;_occupancy=new HiddenObjectContinuity(_plan,_totalCap,_ledger,_nativeCache,false,true);_measuredCount=0;yield return false;
                foreach(var step in _occupancy.InitializeWorkspace()){Stage="adaptive/native-array/"+_occupancy.WorkspaceStage;yield return step;}
                Stage=final?"adaptive/final-native":"adaptive/native-measure";
            }
            for(int id=_placed.Count;id<_measuredCount;id++)foreach(var step in _occupancy.RemoveItem(id))yield return step;
            foreach(int id in _placed){foreach(var step in _occupancy.SetItem(id,_poses[id].spawn))yield return step;}
            _measuredCount=_placed.Count;
            foreach(var step in _occupancy.Measure(_plan.Viewport))yield return step;
            _plan.Continuity=_occupancy.Report;Snapshot();
        }
        private (float max,float sum,int centers) Deficit()
        {
            var r=_occupancy.Report;float max=r.MaximumDeficit,sum=r.SumDeficit;int minimum=int.MaxValue;
            foreach(var w in r.Windows)
            {
                int n=0;foreach(int id in _placed){Fee(1,"adaptive/window-centers");if(w.View.Contains(_poses[id].spawn.Position))n++;}
                minimum=Math.Min(n,minimum);float d=Mathf.Max(0,_plan.Adaptive.MinimumCenters(_plan.Settings.Difficulty)/(float)Math.Max(1,n)-1);max=Mathf.Max(max,d);sum+=d;
            }
            float density=_area/(_plan.Region.width*_plan.Region.height);float dd=Mathf.Max(0,_plan.Settings.Density.x/Mathf.Max(1e-6f,density)-1);max=Mathf.Max(max,dd);sum+=dd;Report.MinimumWindowCenters=minimum;_plan.Density=density;return(max,sum,minimum);
        }
        private int[] FillSpecies()
        {
            int total=_placed.Count+1;var sizes=new int[3];foreach(int i in _placed)sizes[(int)_plan.Items[_poses[i].spawn.ItemIndex].SizeClass]++;
            int distractors=_placed.Count(i=>!_poses[i].target),similar=_placed.Count(i=>!_poses[i].target&&Similar(_poses[i].spawn.ItemIndex));
            bool needSimilar=Mathf.RoundToInt((distractors+1)*_plan.Settings[HiddenObjectSetting.SimilarFraction])>similar;
            return Enumerable.Range(0,_plan.Items.Count).Where(k=>_plan.Tasks.All(t=>!t.MatchesItem(k))&&_counts[k]<24)
                .Where(k=>Similar(k)==needSimilar)
                .Where(k=>sizes[(int)_plan.Items[k].SizeClass]+1<=Mathf.FloorToInt(total*(_plan.Settings[(HiddenObjectSetting)((int)HiddenObjectSetting.SmallRatio+(int)_plan.Items[k].SizeClass)]+_plan.Settings[HiddenObjectSetting.MixTolerance])+.0001f))
                .Where(k=>Enumerable.Range(0,3).All(c=>sizes[c]+((int)_plan.Items[k].SizeClass==c?1:0)>=Mathf.CeilToInt(total*(_plan.Settings[(HiddenObjectSetting)((int)HiddenObjectSetting.SmallRatio+c)]-_plan.Settings[HiddenObjectSetting.MixTolerance])-.0001f)))
                .OrderBy(k=>{var item=_plan.Items[k];var b=item.HitShape.VisibleBounds;float scale=item.Size*item.ScaleRange.x;return b.width*b.height*scale*scale;})
                .ThenBy(k=>_counts[k]).ThenBy(k=>k).Take(4).ToArray();
        }
        private bool Similar(int k)=>_similar[k];
        private Rect FillPatch(int ordinal)
        {
            var r=_occupancy.Report;float best=float.MinValue;HiddenObjectWindowCoverage chosen=null;bool centerPatch=false;
            foreach(var window in r.Windows)
            {
                int centers=0;foreach(int id in _placed){Fee(1,"adaptive/fill/window-center-key");if(window.View.Contains(_poses[id].spawn.Position))centers++;}
                float native=Mathf.Max(0,window.ThickEmptyFraction/_plan.Settings[HiddenObjectSetting.MaxThickEmptyRectFraction]-1)+Mathf.Max(0,_plan.Settings[HiddenObjectSetting.MinWindowCoverageRatio]/Mathf.Max(1e-6f,window.Coverage/Mathf.Max(1e-6f,r.GlobalCoverage))-1);
                float deficit=Mathf.Max(0,_plan.Adaptive.MinimumCenters(_plan.Settings.Difficulty)/(float)Math.Max(1,centers)-1);
                float score=native+deficit;Fee(12,"adaptive/fill/window-deficit");
                if(score>best){best=score;chosen=window;centerPatch=deficit>native;}
            }
            if(best<=1e-6f)
            {
                // Density-only fallback keeps the original deterministic traversal of empty patches.
                var windows=r.Windows.OrderByDescending(w=>w.ThickEmptyFraction/_plan.Settings[HiddenObjectSetting.MaxThickEmptyRectFraction]).ToArray();
                chosen=windows[ordinal%windows.Length];
            }
            return !centerPatch&&chosen.ThickEmptyRect.width>0?chosen.ThickEmptyRect:chosen.View;
        }
        private void Accept(int id)
        {
            var p=_poses[id];p.spawn=_selected;_placed.Add(id);_counts[p.spawn.ItemIndex]++;_area+=p.area;Fee(16,"adaptive/accept");
            int larger=Enumerable.Range(0,_baseCount).Count(i=>!_placed.Contains(i)&&_poses[i].footprint>p.footprint+1e-6f);Fee(64+_baseCount,"adaptive/placement-order-proof");
            _placementOrder.Add(new HiddenObjectAdaptivePlacement{Build=_round+1,Sequence=_placed.Count,InstanceId=id,ItemIndex=p.spawn.ItemIndex,NeighbourOf=p.near,EnablesLargerNeighbour=_dependencyFor.TryGetValue(id,out int enables)?enables:-1,Role=id>=_baseCount?"pure fill":p.target?"target":p.near>=0?"pure near":"pure clutter",SafetyFootprint=p.footprint,ContourArea=p.area,LargerUnplaced=larger,Position=p.spawn.Position});
            if(id<_baseCount&&_growths.Count>0){var g=_growths[_growths.Count-1];if(g.before.Contains(_selected.Position))g.oldAccepted++;else g.newAccepted++;}
        }
        private void Rollback(int count)
        {
            while(_placed.Count>count){int id=_placed[_placed.Count-1];_counts[_poses[id].spawn.ItemIndex]--;_area-=_poses[id].area;_placed.RemoveAt(_placed.Count-1);Fee(16,"adaptive/rollback");}
            if(_poses.Count>_baseCount)_poses.RemoveRange(Math.Max(_baseCount,count),_poses.Count-Math.Max(_baseCount,count));
        }
        private IEnumerable<bool> FinalGeometry()
        {
            Stage="adaptive/final-geometry";var safety=new Rect[_placed.Count];var rebuilt=new HiddenObjectShape[_placed.Count];var boxes=new Rect[_placed.Count];
            for(int i=0;i<_placed.Count;i++)
            {
                var s=_poses[i].spawn;Rect b=default;
                foreach(var step in HiddenObjectShape.CreateSteps(_plan.Items[s.ItemIndex],s.Rotation,s.Scale,_shapeWork,n=>Fee(n,"adaptive/final/geometry"),(shape,box)=>{rebuilt[i]=shape;b=box;}))yield return step;
                b.position+=s.Position;boxes[i]=b;float padding=s.MotionPadding;safety[i]=Rect.MinMaxRect(b.xMin-padding,b.yMin-padding,b.xMax+padding,b.yMax+padding);
                Require(_plan.ScrollFrame.TryNearestCenter(safety[i],_plan.ScrollFrame.InitialCenter,out _),"ItemUnreachable","instance/"+i,"最终完整包络不可达");yield return false;
            }
            for(int i=0;i<_placed.Count;i++)for(int j=0;j<i;j++)
            {
                Fee(1,"adaptive/final/pair");float c=Clearance(_poses[i],_poses[j]);if(HiddenObjectGeometry.BoundsNear(boxes[i],boxes[j],c))
                {float d=0;foreach(var step in DistanceSteps(rebuilt[i],rebuilt[j],_poses[i].spawn.Position,_poses[j].spawn.Position,c+HiddenObjectGeometry.EPSILON,v=>d=v))yield return step;Require(d>=c,"LayoutFinalInvalid","pair/"+i+"/"+j,"最终精确几何不满足包络与间距");}yield return false;
            }
            foreach(var step in Service(true,v=>{}))yield return step;
            foreach(int i in _placed.Where(i=>_poses[i].target)){int neighbours=0;foreach(var step in Neighbours(i,null,v=>neighbours=v))yield return step;Require(neighbours<=_plan.Settings[HiddenObjectSetting.NeighbourMax],"TargetNeighbourConflict","instance/"+i,"最终目标邻域上界");yield return false;}
            foreach(var task in _plan.Tasks){Require(_placed.Count(i=>task.MatchesItem(_poses[i].spawn.ItemIndex))>=task.Guarantee,"AdaptiveSupplyInvalid","task/"+task.Id,"最终供给不足");yield return false;}
            Require(_counts.All(n=>n<=24),"AdaptiveCompositionConflict","repeatCap","全部实例每ID最多24");
            for(int c=0;c<3;c++)
            {int n=_placed.Count(i=>(int)_plan.Items[_poses[i].spawn.ItemIndex].SizeClass==c);float ratio=_plan.Settings[(HiddenObjectSetting)((int)HiddenObjectSetting.SmallRatio+c)],tol=_plan.Settings[HiddenObjectSetting.MixTolerance];Require(n>=Mathf.CeilToInt(_placed.Count*(ratio-tol)-.0001f)&&n<=Mathf.FloorToInt(_placed.Count*(ratio+tol)+.0001f),"AdaptiveCompositionConflict","size/"+c,"追加物后的大小配额冲突");yield return false;}
            var pure=_placed.Where(i=>!_poses[i].target).ToArray();Require(pure.Select(i=>_poses[i].spawn.ItemIndex).Distinct().Count()>=_plan.Settings[HiddenObjectSetting.DistinctDistractors],"AdaptiveCompositionConflict","distinct","纯干扰品种不足");
            Require(pure.Count(i=>Similar(_poses[i].spawn.ItemIndex))==Mathf.RoundToInt(pure.Length*_plan.Settings[HiddenObjectSetting.SimilarFraction]),"AdaptiveCompositionConflict","similar","追加后的相似配额冲突");
            Require(_plan.Density>=_plan.Settings.Density.x&&_plan.Density<=_plan.Settings.Density.y,"DensityOutsideRange","density","最终密度="+_plan.Density);
            _plan.SafetyBounds=Array.AsReadOnly(safety);
        }
        #endregion
        #region 外部方法
        internal HiddenObjectAdaptiveBuilder(HiddenObjectPlan plan,List<int> inventory,HiddenObjectLayoutLedger ledger=null)
        {
            _plan=plan;
            _ledger=ledger??new HiddenObjectLayoutLedger(plan.LevelId,HiddenObjectGenerationJob.AdaptiveWorkBudget,(int)plan.Settings[HiddenObjectSetting.CandidateBudget]);
            _buildCost=new HiddenObjectShape.BuildSourceUpperCache(n=>Fee(n,"adaptive/build-upper/cache"));
            Fee(128+plan.Items.Count*2L,"adaptive/build-upper/item-capacity");_itemVertices=new int[plan.Items.Count];
            for(int i=0;i<_itemVertices.Length;i++){Fee(1,"adaptive/build-upper/item-source");int vertices=0;foreach(var contour in plan.Items[i].Contours){Fee(2,"adaptive/build-upper/item-source");vertices+=contour.Points.Count;}_itemVertices[i]=vertices;Require(vertices>=1&&vertices<=512,"ShapeVertexBudget","item/"+i,"Frozen vertex count exceeds512");}
            _shapeFee=n=>Fee(n,"adaptive/geometry-build");_distanceFee=n=>Fee(n,"adaptive/distance-source");_pairRecord=n=>_edges=n;
            _shapeWork=new HiddenObjectShape.BuildWorkspace(_shapeFee);_distanceWork=new HiddenObjectShape.DistanceCursor(_distanceFee);
            _inventory=inventory;_baseCount=inventory.Count;_totalCap=plan.Adaptive.TotalCap(plan.Settings.Difficulty);_fillCap=plan.Adaptive.FillCap(plan.Settings.Difficulty);_counts=new int[plan.Items.Count];_similar=new bool[plan.Items.Count];
            Fee(1024+plan.Items.Count*2L,"adaptive/builder-buffer-init");
            Require(_baseCount<=_totalCap,"AdaptiveInventoryConflict","inventory","基础清单超过总cap");
            plan.AdaptiveReport=new HiddenObjectAdaptiveReport{BaseCount=_baseCount,InitialRegion=plan.Region,Growths=_growths.AsReadOnly(),Fill=_fill.AsReadOnly(),PlacementOrder=_placementOrder.AsReadOnly()};
        }
        private IEnumerable<bool> PrepareBase()
        {
            _plan.MinimumLogicalPixels=float.MaxValue;_plan.MinimumCorePixels=float.MaxValue;
            Stage="adaptive/frozen-similarity";
            for(int k=0;k<_plan.Items.Count;k++)
            {
                var item=_plan.Items[k];
                for(int t=0;t<_plan.Items.Count&&!_similar[k];t++)
                {
                    Fee(1+_plan.Tasks.Count,"adaptive/similarity-key");if(t==k||!_plan.Tasks.Any(task=>task.MatchesItem(t)))continue;
                    foreach(string a in item.SimilarityGroups)foreach(string b in _plan.Items[t].SimilarityGroups){Fee(1,"adaptive/similarity-group");if(string.Equals(a,b,StringComparison.Ordinal))_similar[k]=true;}
                    yield return false;
                }
                yield return false;
            }
            Stage="adaptive/preflight";
            // Catalog preflight covers even species that have not been sampled into the base list.
            for(int k=0;k<_plan.Items.Count;k++){MakePose(k,0,true);yield return false;}
            for(int i=0;i<_baseCount;i++){_poses.Add(MakePose(_inventory[i],i,false));yield return false;}
            float viewArea=_plan.Viewport.VisibleWorldWidth*_plan.Viewport.VisibleWorldHeight,mid=(_plan.Settings.Density.x+_plan.Settings.Density.y)*.5f;
            float s0=Mathf.Clamp(Mathf.Max(_baseCount/(float)_plan.Adaptive.CentersPerScreen(_plan.Settings.Difficulty),_poses.Sum(p=>p.area)/(mid*viewArea)),_plan.Adaptive.InitialMinimumScreens,_plan.Adaptive.InitialMaximumScreens);
            var initial=_plan.Viewport.VisibleWorldSize;
            if(_plan.ScrollMode==HiddenObjectScrollMode.Horizontal)initial.x*=s0;else if(_plan.ScrollMode==HiddenObjectScrollMode.Vertical)initial.y*=s0;else initial*=Mathf.Sqrt(s0);
            _plan.Region=new Rect(-initial*.5f,initial);Report.InitialRegion=_plan.Region;
            _nativeCache=new HiddenObjectContinuity(_plan,_totalCap,_ledger,null,true);
            foreach(var step in _nativeCache.PrepareFrozenNative(Enumerable.Range(0,_plan.Items.Count)))yield return step;
            foreach(var step in ReserveFinal())yield return step;
            yield return false;
        }
        private IEnumerable<bool> CompleteLockedBase(Action<bool> complete)
        {
    Stage="adaptive/locked";Report.BaseSpawns=Array.AsReadOnly(_poses.Take(_baseCount).Select(p=>p.spawn).ToArray());
    foreach(var step in Measure(rebuild:true))yield return step;
    Report.BeforeFill=_occupancy.Report;yield return false;var deficit=Deficit();yield return false;
    while(deficit.max>1e-5f&&_passes<3)
    {
        Stage="adaptive/fill";int before=_placed.Count;var oldDeficit=deficit;var oldReport=_occupancy.Report;int ordinal=0;_passes++;
        var record=new HiddenObjectAdaptiveFill{pass=_passes,beforeCount=before,beforeMaximum=deficit.max,beforeSum=deficit.sum,region=_plan.Region};
        // One pass makes a finite batch, then remeasures all windows before committing it.
        int batch=Math.Min(32,Math.Min(_fillCap-(_placed.Count-_baseCount),_totalCap-_placed.Count));
        for(int n=0;n<batch&&_fillAttempts<_fillCap*96;n++)
        {
            bool inserted=false;var patch=FillPatch(ordinal++);
            foreach(int species in FillSpecies())
            {
                int id=_poses.Count;var pose=MakePose(species,id,true);_poses.Add(pose);
                float nextDensity=(_area+pose.area)/(_plan.Region.width*_plan.Region.height);
                if(nextDensity>_plan.Settings.Density.y){_poses.RemoveAt(id);continue;}
                foreach(var step in ReserveFinal())yield return step;
                foreach(var step in TryPlace(id,1,null,patch))yield return step;
                if(_found){Accept(id);inserted=true;break;}_poses.RemoveAt(id);
            }
            yield return false;if(!inserted&&n>=8)break;
        }
        foreach(var step in Measure())yield return step;yield return false;deficit=Deficit();yield return false;record.afterCount=_placed.Count;record.afterMaximum=deficit.max;record.afterSum=deficit.sum;
        bool progress=deficit.max<oldDeficit.max-1e-6f||Mathf.Abs(deficit.max-oldDeficit.max)<=1e-6f&&deficit.sum<oldDeficit.sum-1e-6f;
        for(int w=0;w<oldReport.Windows.Count;w++)
        {
            var prior=oldReport.Windows[w];var current=_occupancy.Report.Windows[w];float empty=_plan.Settings[HiddenObjectSetting.MaxThickEmptyRectFraction],coverage=_plan.Settings[HiddenObjectSetting.MinWindowCoverageRatio];
            if(prior.ThickEmptyFraction<=empty+1e-6f&&current.ThickEmptyFraction>empty+1e-6f||prior.Coverage/Mathf.Max(1e-6f,oldReport.GlobalCoverage)>=coverage&&current.Coverage/Mathf.Max(1e-6f,_occupancy.Report.GlobalCoverage)<coverage-1e-6f)progress=false;
            Fee(8,"adaptive/fill/preserve-satisfied");yield return false;
        }
        if(!progress){Rollback(before);record.rolledBack=true;_fill.Add(record);foreach(var step in Measure())yield return step;deficit=Deficit();break;}
        _fill.Add(record);
    }
    if(deficit.max>1e-5f){complete(false);yield break;}
    foreach(var step in ReserveFinal(true))yield return step;
    using(_ledger.Enter(_reserve))
    {
        foreach(var step in FinalGeometry())yield return step;
        foreach(var step in Measure(true))yield return step;
        yield return false;
        var final=Deficit();Require(final.max<=1e-5f,"AdaptiveFinalQuality","quality","独立终验仍有缺口="+final.max);
        yield return false;
        _plan.Spawns=Array.AsReadOnly(_poses.Take(_placed.Count).Select(p=>p.spawn).ToArray());_plan.VisualOccupancy=_occupancy;
        _plan.Report=new HiddenObjectDistributionReport{Leaves=Array.AsReadOnly(_leaves.Select((l,i)=>new HiddenObjectBspLeaf(l.rect,l.weight,0,_placed.Count(id=>Leaf(_poses[id].spawn.Position)==i),l.depth,_placed.Where(id=>Leaf(_poses[id].spawn.Position)==i).Sum(id=>_poses[id].area))).ToArray()),LayoutRounds=_round+1,EdgePairs=_edges,ContinuityValidations=_ledger.FullMeasures,SearchZones=Array.AsReadOnly(Enumerable.Range(0,_zones.Count).Select(i=>_zones[i]).ToArray()),FirstAngleAcceptanceFraction=(float)_plan.Spawns.Count(s=>s.SelectedProposal==0)/_plan.Spawns.Count};
        _plan.Attempts=_ledger.Candidates;yield return false;_plan.FinishWithLedger(n=>Fee(n,"adaptive/final/canonical"));yield return false;_occupancy.Freeze();yield return false;
    }
    _reserve.Dispose();_reserve=null;Stage="adaptive/accepted";Snapshot();complete(true);yield break;
        }
        internal IEnumerator<bool> Run()
        {
            foreach(var step in PrepareBase())yield return step;
            for(_round=0;_round<3;_round++)
            {
                Stage="adaptive/base";Rollback(0);Array.Clear(_counts,0,_counts.Length);_area=0;MakeBsp();yield return false;foreach(var step in AllocateTargets())yield return step;bool placed=true;
                foreach(int id in _order)
                {
                    Rect? old=null;
                    while(true)
                    {
                        foreach(var step in TryPlace(id,2,old))yield return step;
                        if(_found){Accept(id);break;}
                        if(!CanGrow()){placed=false;break;}
                        var before=_plan.Region;var next=NextRegion();_plan.Region=next;
                        foreach(var step in ReserveFinal())yield return step;
                        _growths.Add(new HiddenObjectAdaptiveGrowth{before=before,after=next,instance=id,PlacedBefore=Array.AsReadOnly(_placed.Select(i=>_poses[i].spawn).ToArray())});MakeBsp();old=before;Snapshot();yield return false;
                    }
                    if(!placed)break;yield return false;
                }
                if(!placed)continue;bool service=false;foreach(var step in Service(false,v=>service=v))yield return step;if(!service)continue;
                bool accepted=false;foreach(var step in CompleteLockedBase(v=>accepted=v))yield return step;if(accepted)yield break;
            }
            Snapshot();throw new HiddenObjectDiagnostic("AdaptiveQualityUnmet",_plan.LevelId,Stage,"同库存最多3build/12growth/3fillpass内未获得完整合格布局；不是数学无解证明");
        }
        internal void UpdateEvidence()=>Snapshot();
        internal void ChargeDelivery(long upper)
        {Require(Stage=="adaptive/accepted","AdaptiveDeliveryNotReady","delivery","只允许成功Plan交付；失败诊断另列");_ledger.Visit(upper,"adaptive/delivery-layout-and-rgba-upper");Snapshot();}
        internal IReadOnlyList<HiddenObjectSpawn> CandidateSpawns=>Array.AsReadOnly(_placed.Select(i=>_poses[i].spawn).ToArray());
        public void Dispose(){if(_disposed)return;_disposed=true;_distanceWork.Dispose();_buildCost.Dispose();_reserve?.Dispose();_ledger.ReleaseAll();Snapshot();}
        #endregion
    }
}
