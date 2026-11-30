using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectDistribution
    {
        #region 内部参数
        internal bool ShadowProbeEnabled;
        private bool _shadowTriggered;
        private readonly List<HiddenObjectWindowDemand.RasterDelta> _shadowLive=new();
        [Serializable] private sealed class ShadowRow
        {public uint parent;public long epoch;public int instance,proposal,slot,addedCells;public float x,y,angle,quick,home,target,natural,serviceMaximum,serviceSum,coverageDebt;public int[] addedByWindow;public bool known,retained,samePoseAsRetained;public long upper,visits;}
        [Serializable] private sealed class ShadowTrace
        {public string status;public int round,depth,instance,capacity,count;public long upper,before,after,softBefore,softAfter;public ShadowRow[] rows;public string policy="same original candidates; old selection retained; no extra Safe, positions, histogram or native";}
        private ShadowTrace _shadowTrace;
        [Serializable] private sealed class AncestorRow
        {public int depth,instance,home,targetWindow;public uint key;public float x,y,angle,remainingSupply;public int occupied;public float empty;public Rect witness;}
        [Serializable] private sealed class AncestorTrace
        {public string status;public int window;public long upper,visits;public AncestorRow[] rows;}
        private AncestorTrace _shadowAncestor;
        [Serializable] private sealed class MissingDomain {public int instance,band,mandatory;public bool representative;public Rect[] proposals;}
        [Serializable] private sealed class NoChildParent {public uint key;public FailedSpawn[] spawns;}
        [Serializable] private sealed class NoChildSnapshot {public string status;public int round,depth,instance;public uint[] keys;public NoChildParent[] parents;public MissingDomain[] remaining;public long visits,upper;}
        private NoChildSnapshot _shadowNoChild;
        #endregion
        #region 内部方法
        private bool BeginShadowLayer(int round,int depth,int id,List<Prefix> beam)
        {
            if(!ShadowProbeEnabled||_shadowTriggered||round!=0||_band[id]>=0||Array.IndexOf(_uniqueRepresentatives,id)>=0||_neighbourOf[id]>=0||_neighbourOf.Any(v=>v==id))return false;
            _shadowTriggered=true;int kCount=_proposals[id].Length,slots=Math.Min(16,256/(beam.Count*kCount));
            _shadowTrace=new ShadowTrace{status="probe-budget-unproved",round=round,depth=depth,instance=id,capacity=beam.Count*kCount*slots,before=_globalLedger.Used,softBefore=_globalLedger.SoftUsed};
            var item=_plan.Items[_inventory[id]];long vertices=item.Contours.Sum(c=>(long)c.Points.Count)*kCount;
            if(!_globalLedger.CanSoft(vertices+1))return false;_globalLedger.Visit(vertices+1,"shadow/certificate-bounds",true);
            long prefixUpper=beam.Count*(4L*_spawns.Length+2L*_leaves.Count+_inventory.Sum(i=>(long)_plan.Items[i].Contours.Sum(c=>c.Points.Count))+_spawns.Length*(long)(Mathf.FloorToInt(_plan.Region.xMax/2)-Mathf.FloorToInt(_plan.Region.xMin/2)+1)*(Mathf.FloorToInt(_plan.Region.yMax/2)-Mathf.FloorToInt(_plan.Region.yMin/2)+1));
            long upper=_shadowTrace.capacity*4L+16+prefixUpper;
            for(int k=0;k<kCount;k++)
            {
                var local=HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(item,Vector2.zero,_proposals[id][k].Rotation,_spawns[id].Scale));
                long cells=Math.Min((long)_windowDemand.Columns*_windowDemand.Rows,(long)(Mathf.CeilToInt(local.width/_windowDemand.Dx)+2)*(Mathf.CeilToInt(local.height/_windowDemand.Dy)+2));
                long delta=cells*(item.HitShape.MeshTriangles.Length/3+(item.HitShape.Bilinear?4:1)+_windowDemand.Windows.Length+7L)+2L*_windowDemand.Windows.Length+2;
                // Each slot may be Safe: delta incl fixed list/arrays/freeze/release, service W,
                // retained trace W, record 64 and at most two old-selection comparisons/control 16.
                upper+=(delta+5L*_windowDemand.Windows.Length+_frozenLayout.supports[id].Length+80)*slots*beam.Count;
            }
            _shadowTrace.upper=upper;if(!_globalLedger.CanSoft(upper))return false;
            _globalLedger.Visit(_shadowTrace.capacity,"shadow/trace-array-zero",true);_shadowTrace.rows=new ShadowRow[_shadowTrace.capacity];_shadowTrace.status="collecting";return true;
        }
        private IEnumerable<bool> ObserveShadow(BuildChoice choice,int slot,int depth)
        {
            HiddenObjectWindowDemand.RasterDelta delta=null;long before=_globalLedger.Used;
            foreach(var step in _windowDemand.RasterizeDelta(choice.parent.mask,choice.parent.summary,_plan.Items[choice.spawn.ItemIndex],choice.spawn,choice.bounds,d=>delta=d))yield return step;
            if(delta==null)throw new InvalidOperationException("Complete shadow layer was guarded but a delta is unknown");
            _shadowLive.Add(delta);choice.delta=delta;
            HiddenObjectWindowDemand.ServiceVector vector=default;
            foreach(var step in _windowDemand.EvaluateService(delta,_homeWindowTargets,_windowSupplyAfter[depth],depth+1==_spawns.Length,v=>vector=v))yield return step;
            _globalLedger.Visit(2L*delta.added.Length+64L,"shadow/trace-row-copy",true);
            choice.shadowIndex=_shadowTrace.count;_shadowTrace.rows[_shadowTrace.count++]=new ShadowRow{parent=choice.parent.key,epoch=choice.parent.summary.epoch,instance=choice.spawn.InstanceId,proposal=choice.spawn.SelectedProposal,slot=slot,x=choice.spawn.Position.x,y=choice.spawn.Position.y,angle=choice.spawn.Rotation,quick=choice.quick,home=choice.home,target=choice.target,natural=choice.natural,known=vector.known,serviceMaximum=vector.maximum,serviceSum=vector.sum,coverageDebt=vector.debt,addedCells=delta.cells.Length,addedByWindow=(int[])delta.added.Clone(),upper=_windowDemand.DeltaUpper(choice.bounds,_plan.Items[choice.spawn.ItemIndex])+3L*_windowDemand.Windows.Length+80,visits=_globalLedger.Used-before};
        }
        private void ReleaseShadowDelta(BuildChoice choice)
        {if(choice.delta==null)return;choice.delta.Dispose();_shadowLive.Remove(choice.delta);choice.delta=null;}
        private void FinishShadowParent(Prefix parent,List<BuildChoice> shortlist)
        {
            for(int i=0;i<_shadowTrace.count;i++)
            {
                var row=_shadowTrace.rows[i];_globalLedger.Visit(1,"shadow/parent-row-read",true);if(row.parent!=parent.key||row.epoch!=parent.summary.epoch)continue;
                foreach(var choice in shortlist){_globalLedger.Visit(1,"shadow/retained-compare",true);if(choice.shadowIndex==i)row.retained=true;if(choice.spawn.Position.x==row.x&&choice.spawn.Position.y==row.y&&choice.spawn.Rotation==row.angle)row.samePoseAsRetained=true;}
            }
        }
        private void FinishShadowLayer()
        {
            _globalLedger.Visit(_shadowTrace.count+1,"shadow/layer-complete",true);_shadowTrace.rows=_shadowTrace.rows.Take(_shadowTrace.count).ToArray();_shadowTrace.after=_globalLedger.Used;_shadowTrace.softAfter=_globalLedger.SoftUsed;
            _shadowTrace.status="complete-all-safe";if(_shadowTrace.after-_shadowTrace.before>_shadowTrace.upper+_plan.Items[_inventory[_shadowTrace.instance]].Contours.Sum(c=>(long)c.Points.Count)*_proposals[_shadowTrace.instance].Length+1)throw new InvalidOperationException("Shadow actual work exceeded layer certificate");
        }
        private void CaptureShadowNoChild(int round,int depth,int id,List<Prefix> beam)
        {
            if(!ShadowProbeEnabled||_shadowNoChild!=null)return;long upper=beam.Count*(_spawns.Length*50L+2)+_spawns.Length*(_proposals.Max(k=>k.Length)*8L+16);
            _shadowNoChild=new NoChildSnapshot{status="snapshot-budget-unproved",round=round,depth=depth,instance=id,upper=upper};if(!_globalLedger.CanSoft(upper))return;long before=_globalLedger.Used;
            var parents=new NoChildParent[beam.Count];
            for(int b=0;b<beam.Count;b++)
            {
                var rows=new FailedSpawn[_spawns.Length];_globalLedger.Visit(rows.Length,"shadow/no-child-array-zero",true);
                for(var node=beam[b];node!=null&&node.depth>0;node=node.parent){var p=node.spawn;_globalLedger.Visit(48,"shadow/no-child-pose-copy",true);rows[p.InstanceId]=new FailedSpawn{id=p.InstanceId,item=_plan.Items[p.ItemIndex].Id,x=p.Position.x,y=p.Position.y,angle=p.Rotation,firstAngle=p.FirstProposalAngle,proposal=p.SelectedProposal,scale=p.Scale,padding=p.MotionPadding,band=_band[p.InstanceId],neighbourOf=_neighbourOf[p.InstanceId],representative=Array.IndexOf(_uniqueRepresentatives,p.InstanceId)>=0,placed=true};}parents[b]=new NoChildParent{key=beam[b].key,spawns=rows};
            }
            var remaining=new MissingDomain[_buildSchedule.Length-depth];_globalLedger.Visit(remaining.Length,"shadow/no-child-remaining-zero",true);
            for(int n=depth;n<_buildSchedule.Length;n++){int member=_buildSchedule[n];_globalLedger.Visit(12+8L*_frozenLayout.domains[member].Length,"shadow/no-child-domain-copy",true);remaining[n-depth]=new MissingDomain{instance=member,band=_band[member],mandatory=_neighbourOf[member],representative=Array.IndexOf(_uniqueRepresentatives,member)>=0,proposals=(Rect[])_frozenLayout.domains[member].Clone()};}
            _globalLedger.Visit(2L*beam.Count,"shadow/no-child-key-copy",true);_shadowNoChild.parents=parents;_shadowNoChild.remaining=remaining;_shadowNoChild.keys=beam.Select(b=>b.key).ToArray();_shadowNoChild.visits=_globalLedger.Used-before;_shadowNoChild.status="copied-existing-poses-domains-only";
        }
        private void CaptureShadowAncestor(Prefix complete,HiddenObjectContinuityReport report)
        {
            if(!ShadowProbeEnabled||_shadowAncestor!=null)return;long upper=2L*_spawns.Length+_windowDemand.Windows.Length+48L*(_spawns.Length+1);
            _shadowAncestor=new AncestorTrace{status="ancestor-budget-unproved",upper=upper};if(!_globalLedger.CanSoft(upper))return;long before=_globalLedger.Used;
            int worst=0;for(int w=0;w<report.Windows.Count;w++){_globalLedger.Visit(1,"shadow/ancestor-worst-read",true);if(report.Windows[w].ThickEmptyFraction>report.Windows[worst].ThickEmptyFraction)worst=w;}
            var path=new List<Prefix>(_spawns.Length+1);_globalLedger.Visit(_spawns.Length+1,"shadow/ancestor-list-zero",true);
            for(var p=complete;p!=null;p=p.parent){_globalLedger.Visit(1,"shadow/ancestor-path",true);path.Add(p);}path.Reverse();
            var rows=new AncestorRow[path.Count];_globalLedger.Visit(rows.Length,"shadow/ancestor-array-zero",true);
            for(int i=0;i<path.Count;i++){var p=path[i];var state=p.summary.windows[worst];_globalLedger.Visit(40,"shadow/ancestor-record",true);rows[i]=new AncestorRow{depth=p.depth,instance=p.depth==0?-1:p.spawn.InstanceId,key=p.key,x=p.spawn.Position.x,y=p.spawn.Position.y,angle=p.spawn.Rotation,home=p.depth==0?-1:_softHomes[p.spawn.InstanceId],targetWindow=p.depth==0?-1:p.targetWindow,occupied=state.occupied,empty=state.empty,witness=state.witness,remainingSupply=p.depth==0?_homeWindowTargets[worst]:_windowSupplyAfter[p.depth-1][worst]};}
            _shadowAncestor.window=worst;_shadowAncestor.rows=rows;_shadowAncestor.status="copied-existing-summary-only";_shadowAncestor.visits=_globalLedger.Used-before;
        }
        #endregion
    }
}
