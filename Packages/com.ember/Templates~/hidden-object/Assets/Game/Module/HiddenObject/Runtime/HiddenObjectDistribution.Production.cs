using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectDistribution
    {
        #region 内部参数
        private HiddenObjectLayoutLedger.Reservation[] _roundTokens;
        private HiddenObjectLayoutLedger.Reservation _finalToken,_stopToken,_diagnosticToken;
        private HiddenObjectLayoutLedger.Scope _finalScope;
        private bool _awaitingFinish;
        private long _activationUpper,_nativeReportUpper,_roundUpper,_finishUpper;
        private readonly List<HiddenObjectWindowDemand.RasterDelta> _productionDeltas=new();
        private int _peakDeltas;
        [Serializable] private sealed class LedgerPoint {public string stage;public int round,depth;public long used,soft,reserved,debt,free,ceiling;}
        [Serializable] private sealed class StopPoint {public string reason,stage;public int round,depth,id,proposal,slot;public uint parent;public long upper,used,soft,reserved,debt,free;}
        [Serializable] private sealed class PreselectDifference {public int round,depth,instance;public uint parent;public BuildPoseTrace[] oldChoices,newChoices;}
        private readonly List<LedgerPoint> _ledgerPoints=new(24);
        private readonly List<StopPoint> _stopPoints=new(4);
        private PreselectDifference _firstPreselect;
        #endregion
        #region 内部方法
        private void Point(string stage,int round=-1,int depth=-1)
        {
            if(_ledgerPoints.Count>=24)return;using(_globalLedger.Enter(_diagnosticToken)){_globalLedger.Visit(32,"diagnostic/ledger-point");_ledgerPoints.Add(new LedgerPoint{stage=stage,round=round,depth=depth,used=_globalLedger.Used,soft=_globalLedger.SoftUsed,reserved=_globalLedger.MandatoryRemaining,debt=_globalLedger.CleanupDebt,free=_globalLedger.Free,ceiling=_globalLedger.SoftCeiling});}
        }
        private void StopRound(string reason,int round,int depth,int id,int k=-1,int slot=-1,uint parent=0,long upper=0)
        {
            if(_stopPoints.Count>=4)return;using(_globalLedger.Enter(_stopToken)){_globalLedger.Visit(112,"diagnostic/stop-record");_stopPoints.Add(new StopPoint{reason=reason,stage=_stage,round=round,depth=depth,id=id,proposal=k,slot=slot,parent=parent,upper=upper,used=_globalLedger.Used,soft=_globalLedger.SoftUsed,reserved=_globalLedger.MandatoryRemaining,debt=_globalLedger.CleanupDebt,free=_globalLedger.Free});}_globalTrace.stop=reason;
        }
        private bool Payable(long upper,int round,int depth,int id,int k=-1,int slot=-1,uint parent=0)
        {if(_globalLedger.CanSoft(upper))return true;StopRound("BudgetUnknown",round,depth,id,k,slot,parent,upper);return false;}
        private IEnumerable<bool> CertifyHandoff()
        {
            _activationUpper=4L*_spawns.Length+2L*_leaves.Count;
            for(int i=0;i<_spawns.Length;i++)
            {
                long maxBins=0;int vertices=_plan.Items[_inventory[i]].Contours.Sum(c=>c.Points.Count);
                for(int k=0;k<_proposals[i].Length;k++)
                {
                    _globalLedger.Visit(vertices,"certificate/handoff-vertices");var b=HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(_plan.Items[_inventory[i]],Vector2.zero,_proposals[i][k].Rotation,_spawns[i].Scale));
                    maxBins=Math.Max(maxBins,(long)(Mathf.CeilToInt(b.width/2)+2)*(Mathf.CeilToInt(b.height/2)+2));yield return false;
                }
                _activationUpper+=vertices+maxBins;_globalLedger.Visit(1,"certificate/handoff-item");
            }
            _nativeReportUpper=48L*_spawns.Length+40L*_windowDemand.Windows.Length+32;
            _finishUpper=128+_inventory.Sum(i=>1056L+3*_plan.Items[i].Id.Length);
        }
        private static bool SamePose(BuildChoice a,BuildChoice b)=>a.spawn.Position.x==b.spawn.Position.x&&a.spawn.Position.y==b.spawn.Position.y&&a.spawn.Rotation==b.spawn.Rotation;
        private int CompareOld(BuildChoice a,BuildChoice b)
        {
            _globalLedger.Visit(24,"coarse/old-preselect-compare",true);int c=b.quick.CompareTo(a.quick);if(c!=0)return c;c=b.home.CompareTo(a.home);if(c!=0)return c;c=b.target.CompareTo(a.target);if(c!=0)return c;c=b.natural.CompareTo(a.natural);if(c!=0)return c;c=a.spawn.SelectedProposal.CompareTo(b.spawn.SelectedProposal);if(c!=0)return c;c=a.spawn.Position.x.CompareTo(b.spawn.Position.x);return c!=0?c:a.spawn.Position.y.CompareTo(b.spawn.Position.y);
        }
        private int CompareProduction(BuildChoice a,BuildChoice b)
        {
            _globalLedger.Visit(24,"coarse/preselect-compare",true);int c=HiddenObjectWindowDemand.CompareService(a.vector,b.vector);if(c!=0)return c;
            c=b.quick.CompareTo(a.quick);if(c!=0)return c;c=b.home.CompareTo(a.home);if(c!=0)return c;c=b.target.CompareTo(a.target);if(c!=0)return c;c=b.natural.CompareTo(a.natural);if(c!=0)return c;c=a.spawn.SelectedProposal.CompareTo(b.spawn.SelectedProposal);if(c!=0)return c;c=a.slot.CompareTo(b.slot);if(c!=0)return c;c=a.spawn.Position.x.CompareTo(b.spawn.Position.x);return c!=0?c:a.spawn.Position.y.CompareTo(b.spawn.Position.y);
        }
        private void KeepTwo(List<BuildChoice> list,BuildChoice choice,Comparison<BuildChoice> compare)
        {
            foreach(var value in list){_globalLedger.Visit(8,"coarse/preselect-pose-test",true);if(SamePose(value,choice))return;}
            list.Add(choice);for(int at=list.Count-1;at>0&&compare(list[at],list[at-1])<0;at--)(list[at],list[at-1])=(list[at-1],list[at]);if(list.Count>2)list.RemoveAt(2);
        }
        private void ReleaseProductionDelta(BuildChoice choice)
        {if(choice.delta==null)return;choice.delta.Dispose();_productionDeltas.Remove(choice.delta);choice.delta=null;}
        private BuildPoseTrace PoseTrace(BuildChoice p)=>new BuildPoseTrace{parent=(int)p.parent.key,proposal=p.spawn.SelectedProposal,slot=p.slot,x=p.spawn.Position.x,y=p.spawn.Position.y,angle=p.spawn.Rotation,quick=p.quick,home=p.home,target=p.target,natural=p.natural,maximum=p.patch?.summary.maximum??-1,sum=p.patch?.summary.sum??-1,debt=p.vector.known?p.vector.debt:-1,serviceMaximum=p.vector.known?p.vector.maximum:-1,serviceSum=p.vector.known?p.vector.sum:-1,reason=p.vector.known?"known":"unknown"};
        private void RecordDifference(int round,int depth,int id,Prefix parent,List<BuildChoice> old,List<BuildChoice> current)
        {
            if(_firstPreselect!=null)return;bool same=old.Count==current.Count&&old.All(a=>current.Any(b=>SamePose(a,b)&&a.spawn.SelectedProposal==b.spawn.SelectedProposal));
            if(same)return;using(_globalLedger.Enter(_diagnosticToken)){_globalLedger.Visit(256,"diagnostic/first-preselect");_firstPreselect=new PreselectDifference{round=round,depth=depth,instance=id,parent=parent.key,oldChoices=old.Select(PoseTrace).ToArray(),newChoices=current.Select(PoseTrace).ToArray()};}
        }
        private int CompareChild(BuildChoice a,BuildChoice b)
        {
            _globalLedger.Visit(18,"coarse/child-compare",true);int c=a.serviceMaximum.CompareTo(b.serviceMaximum);if(c!=0)return c;c=a.serviceSum.CompareTo(b.serviceSum);if(c!=0)return c;c=a.patch.summary.maximum.CompareTo(b.patch.summary.maximum);if(c!=0)return c;c=a.patch.summary.sum.CompareTo(b.patch.summary.sum);if(c!=0)return c;c=a.patch.summary.debt.CompareTo(b.patch.summary.debt);if(c!=0)return c;c=b.natural.CompareTo(a.natural);if(c!=0)return c;c=a.parent.key.CompareTo(b.parent.key);if(c!=0)return c;c=a.spawn.Position.x.CompareTo(b.spawn.Position.x);return c!=0?c:a.spawn.Position.y.CompareTo(b.spawn.Position.y);
        }
        private IEnumerable<bool> BuildProductionLayer(int round,int depth,List<Prefix> beam,List<Prefix> live,Action<List<Prefix>> complete)
        {
            int id=_buildSchedule[depth];var layer=new BuildLayerTrace{round=round,depth=depth,instance=id,item=_plan.Items[_inventory[id]].Id,parents=beam.Select(p=>p.key).ToArray()};var proposals=new List<BuildChoice>(4);var next=new List<Prefix>(2);var rejected=new List<BuildPoseTrace>(2);bool committed=false;
            try
            {
                if(!Payable(96,round,depth,id)){layer.unknown++;complete(null);yield break;}_globalLedger.Visit(96,"coarse/layer-init-record",true);
                foreach(var parent in beam)
                {
                    if(!Payable(_activationUpper+_windowDemand.Windows.Length,round,depth,id,parent:parent.key)){layer.unknown++;complete(null);yield break;}
                    foreach(var step in ActivatePrefix(parent))yield return step;
                    parent.cachedTarget=_windowDemand.Target(parent.summary,out parent.cachedTargetIndex);
                    BuildPoseTrace firstReject=null;var shortlist=new List<BuildChoice>(2);var old=new List<BuildChoice>(2);int slots=Math.Min(16,256/(beam.Count*_proposals[id].Length));
                    for(int k=0;k<_proposals[id].Length;k++)
                    {
                        SelectVariant(id,k);var domain=_frozenLayout.domains[id][k];var random=new HiddenObjectRandom(_plan.Seed,HiddenObjectRandom.Mix(0x367a04bd^(uint)POSITION_STRATEGY_REVISION^(uint)(id*719+round*1877+k*311)^parent.key));_candidateAnchors.Clear();_candidateAnchors.AddRange(_placedIds);
                        for(int slot=0;slot<slots;slot++)
                        {
                            if(!Payable(8,round,depth,id,k,slot,parent.key)){layer.unknown++;complete(null);yield break;}Charge();layer.trials++;if(domain.width<=0||domain.height<=0){_globalLedger.Visit(4,"coarse/reject-fields",true);layer.domainRejected++;if(firstReject==null)firstReject=new BuildPoseTrace{parent=(int)parent.key,proposal=k,slot=slot,reason="empty-domain",blocker=-1};yield return false;continue;}
                            var point=BuildPoint(id,k,slot,parent,ref random);if(!BuildSafe(id,point,domain)){_globalLedger.Visit(4,"coarse/reject-fields",true);if(_safeRejectKind=="geometry")layer.geometryRejected++;else layer.neighbourRejected++;if(firstReject==null)firstReject=new BuildPoseTrace{parent=(int)parent.key,proposal=k,slot=slot,x=point.x,y=point.y,angle=_spawns[id].Rotation,reason=_safeRejectKind,blocker=_safeBlocker,selfInIndex=_near.Contains(id)};yield return false;continue;}layer.safe++;
                            long upper=_windowDemand.DeltaUpper(_bounds[id],_plan.Items[_inventory[id]])+_windowDemand.Windows.Length+_frozenLayout.supports[id].Length+384;
                            if(!Payable(upper,round,depth,id,k,slot,parent.key)){layer.unknown++;complete(null);yield break;}long start=_globalLedger.Used;
                            float natural=CompositionScore(id,point)+random.Unit()*.1f,home,target;int targetWindow;float quick=QuickBuildScore(id,point,parent,out home,out target,out targetWindow);
                            _globalLedger.Visit(32,"coarse/candidate-fields",true);var choice=new BuildChoice{parent=parent,spawn=_spawns[id].WithPosition(point,Leaf(point)),bounds=_bounds[id],quick=quick,home=home,target=target,natural=natural,targetWindow=targetWindow,slot=slot};
                            HiddenObjectWindowDemand.RasterDelta delta=null;foreach(var step in _windowDemand.RasterizeDelta(parent.mask,parent.summary,_plan.Items[_inventory[id]],choice.spawn,choice.bounds,d=>delta=d))yield return step;
                            if(delta==null)throw new HiddenObjectDiagnostic("CostCertificateViolation",_plan.LevelId,"candidate/delta","Guarded candidate became unknown");choice.delta=delta;_productionDeltas.Add(delta);_peakDeltas=Math.Max(_peakDeltas,_productionDeltas.Count);
                            foreach(var step in _windowDemand.EvaluateService(delta,_homeWindowTargets,_windowSupplyAfter[depth],depth+1==_spawns.Length,v=>choice.vector=v))yield return step;
                            choice.serviceMaximum=choice.vector.maximum;choice.serviceSum=choice.vector.sum;
                            _globalLedger.Visit(2L*shortlist.Count,"coarse/previous-selection-copy",true);var previous=shortlist.ToArray();KeepTwo(shortlist,choice,CompareProduction);if(_firstPreselect==null)KeepTwo(old,choice,CompareOld);
                            foreach(var item in previous)if(!shortlist.Contains(item))ReleaseProductionDelta(item);if(!shortlist.Contains(choice))ReleaseProductionDelta(choice);
                            if(_globalLedger.Used-start+1>upper)throw new HiddenObjectDiagnostic("CostCertificateViolation",_plan.LevelId,"candidate/upper","Candidate exceeded certified upper");yield return false;
                        }
                    }
                    if(firstReject!=null)rejected.Add(firstReject);RecordDifference(round,depth,id,parent,old,shortlist);proposals.AddRange(shortlist);
                }
                Stage("global/coarse-children");
                foreach(var proposal in proposals)
                {
                    if(!Payable(_windowDemand.Windows.Length,round,depth,id)){layer.unknown++;complete(null);yield break;}
                    HiddenObjectWindowDemand.Patch patch=null;foreach(var step in _windowDemand.CompletePatchFromDelta(proposal.parent.mask,proposal.parent.summary,proposal.spawn,proposal.bounds,proposal.delta,p=>patch=p))yield return step;
                    if(patch==null){layer.unknown++;StopRound("BudgetUnknown",round,depth,id,parent:proposal.parent.key);complete(null);yield break;}proposal.patch=patch;
                }
                if(!Payable(512+64L*_spawns.Length,round,depth,id)){layer.unknown++;complete(null);yield break;}
                proposals.Sort(CompareChild);var chosen=new List<BuildChoice>(2);
                foreach(var choice in proposals)
                {
                    var node=new Prefix{parent=choice.parent,spawn=choice.spawn,depth=depth+1,key=PrefixKey(choice.parent,choice.spawn),summary=choice.patch.summary,natural=choice.natural,serviceMaximum=choice.serviceMaximum,serviceSum=choice.serviceSum,targetWindow=choice.targetWindow};bool duplicate=false;
                    foreach(var previous in next){_globalLedger.Visit(16L*node.depth,"coarse/prefix-geometry-dedup",true);if(SamePrefix(previous,node)){duplicate=true;break;}}if(duplicate)continue;next.Add(node);chosen.Add(choice);if(next.Count==2)break;
                }
                long forks=0;foreach(var choice in chosen)
                {
                    if(!Payable(choice.patch.cells.Length,round,depth,id)){layer.unknown++;complete(null);yield break;}_globalLedger.Visit(choice.patch.cells.Length,"coarse/cow-distinct-scan",true);
                    forks+=choice.patch.cells.Length+2L*((_windowDemand.Columns*_windowDemand.Rows+63)/64)+choice.patch.cells.Select(c=>c>>6).Distinct().Count();
                }
                if(!Payable(forks+48L*proposals.Count+16,round,depth,id)){layer.unknown++;complete(null);yield break;}
                for(int n=0;n<next.Count;n++)next[n].mask=chosen[n].parent.mask.Fork(chosen[n].patch.cells);
                _globalLedger.Visit(48L*proposals.Count+16,"coarse/layer-final-record",true);layer.shortlist=proposals.Select(PoseTrace).ToArray();layer.selected=next.Select(n=>n.key).ToArray();
                if(next.Count==0){layer.firstNoChildren=rejected.ToArray();StopRound("NoExactSafeChild",round,depth,id);}
                live.AddRange(next);committed=true;complete(next);
            }
            finally
            {
                foreach(var delta in _productionDeltas)delta.Dispose();_productionDeltas.Clear();if(!committed)foreach(var node in next)node.mask?.Dispose();_buildLayers.Add(layer);
            }
        }
        internal void CompletePlanFinish()
        {
            if(!_awaitingFinish)throw new InvalidOperationException("No certified final handoff");try{_plan.FinishWithLedger(count=>_globalLedger.Visit(count,"final/canonical-transfer"));_plan.Continuity.GridVisits=_globalLedger.Used;_globalTrace.stop="Accepted";}
            finally{_awaitingFinish=false;ReleaseProductionReservations();SnapshotGlobalTrace();}
        }
        internal void ReleaseProductionReservations(){_finalScope?.Dispose();_finalScope=null;_globalLedger?.ReleaseAll();}
        #endregion
    }
}
