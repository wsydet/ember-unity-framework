using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectDistribution
    {
        #region 内部参数
        internal const int POSITION_STRATEGY_REVISION=6;
        private HiddenObjectLayoutLedger _globalLedger;
        private HiddenObjectWindowDemand _windowDemand;
        private HiddenObjectContinuity _nativeCache;
        private GlobalBuildTrace _globalTrace;
        private sealed class Prefix
        {
            internal Prefix parent;internal HiddenObjectSpawn spawn;internal int depth;internal uint key;
            internal HiddenObjectPrefixMask mask;internal HiddenObjectWindowDemand.Summary summary;
            internal float natural,serviceMaximum,serviceSum;internal int targetWindow,cachedTargetIndex;internal Rect cachedTarget;
        }
        private sealed class BuildChoice
        {internal Prefix parent;internal HiddenObjectSpawn spawn;internal Rect bounds;internal float quick,home,target,natural,serviceMaximum,serviceSum;internal HiddenObjectWindowDemand.Patch patch;internal HiddenObjectWindowDemand.RasterDelta delta;internal int shadowIndex=-1,targetWindow,slot;internal HiddenObjectWindowDemand.ServiceVector vector;}
        [Serializable] private sealed class BuildPoseTrace {public int proposal,parent,slot;public float x,y,angle,quick,home,target,natural,maximum,sum,debt,serviceMaximum,serviceSum;public string reason;public int blocker;public bool selfInIndex;}
        [Serializable] private sealed class BuildLayerTrace
        {public int round,depth,instance,trials,safe,unknown,geometryRejected,neighbourRejected,domainRejected;public string item;public uint[] parents,selected;public BuildPoseTrace[] shortlist,firstNoChildren;}
        [Serializable] private sealed class NativeBuildTrace
        {public int round,branch;public long before,after,upper;public bool passed;public float maximum,sum,empty,ratio;public FailureWindow[] windows;public FailedSpawn[] layout;}
        [Serializable] private sealed class CostCertificate
        {public long cacheAndPreparation,projectionUpper,windowUpper,oneFullUpper,threeFullReserve,finalReserve,softLimit,handoffUpper,nativeReportUpper,roundUpper,finishUpper;public int columns,rows,windows;public string edgePolicy,units;}
        [Serializable] private sealed class GlobalBuildTrace
        {
            public int strategy=POSITION_STRATEGY_REVISION,candidates,fullMeasures;public long visits,softVisits,mandatoryRemaining,cleanupDebt,peakPagePayloadBytes,livePagePayloadBytes;
            public HiddenObjectContinuity.NativeCacheUse[] nativeCache;public HiddenObjectContinuity.ProjectionBound[] projectionBounds;public CostCertificate certificate;public HomeTrace[] homes;public BuildLayerTrace[] layers;public NativeBuildTrace[] native;public HiddenObjectLayoutLedger.Phase[] phases;public string stop;public long free,softCeiling;public int peakDeltas;public HiddenObjectLayoutLedger.TokenTrace[] reservations;public LedgerPoint[] ledgerPoints;public StopPoint[] stops;public PreselectDifference firstPreselect;public ShadowTrace shadow;public AncestorTrace shadowAncestor;public NoChildSnapshot shadowNoChild;
        }
        private readonly List<BuildLayerTrace> _buildLayers=new();
        private readonly List<NativeBuildTrace> _nativeBuilds=new();
        #endregion
        #region 内部方法
        private void SnapshotGlobalTrace()
        {
            if(_globalTrace==null)return;_globalTrace.free=_globalLedger.Free;_globalTrace.softCeiling=_globalLedger.SoftCeiling;_globalTrace.peakDeltas=_peakDeltas;_globalTrace.reservations=_globalLedger.Reservations();_globalTrace.ledgerPoints=_ledgerPoints.ToArray();_globalTrace.stops=_stopPoints.ToArray();_globalTrace.firstPreselect=_firstPreselect;_globalTrace.shadow=_shadowTrace;_globalTrace.shadowAncestor=_shadowAncestor;_globalTrace.shadowNoChild=_shadowNoChild;_globalTrace.nativeCache=_nativeCache?.NativeCacheUses.ToArray();_globalTrace.projectionBounds=_nativeCache?.ProjectionBounds.ToArray();_globalTrace.candidates=_globalLedger.Candidates;_globalTrace.visits=_globalLedger.Used;_globalTrace.softVisits=_globalLedger.SoftUsed;_globalTrace.fullMeasures=_globalLedger.FullMeasures;_globalTrace.mandatoryRemaining=_globalLedger.MandatoryRemaining;_globalTrace.cleanupDebt=_globalLedger.CleanupDebt;_globalTrace.peakPagePayloadBytes=_globalLedger.PeakPageBytes;_globalTrace.livePagePayloadBytes=_globalLedger.LivePageBytes;_globalTrace.homes=_homeTraces.ToArray();_globalTrace.layers=_buildLayers.ToArray();_globalTrace.native=_nativeBuilds.ToArray();_globalTrace.phases=_globalLedger.Snapshot();
        }
        private IEnumerable<bool> ActivatePrefix(Prefix prefix)
        {
            _globalLedger.Visit(3L*_spawns.Length+_actual.Length*2L,"prefix/clear",true);Array.Clear(_placed,0,_placed.Length);_grid.Clear();_placedIds.Clear();Array.Clear(_actual,0,_actual.Length);Array.Clear(_actualArea,0,_actualArea.Length);
            for(int id=0;id<_spawns.Length;id++)_spawns[id]=_frozenLayout.spawns[id];
            var path=new List<Prefix>();for(var node=prefix;node!=null&&node.depth>0;node=node.parent){path.Add(node);_globalLedger.Visit(1,"prefix/path-copy",true);}path.Reverse();
            foreach(var node in path)
            {
                int id=node.spawn.InstanceId;SelectVariant(id,node.spawn.SelectedProposal);_spawns[id]=node.spawn;
                for(int p=0;p<_local[id].Length;p++)for(int v=0;v<_local[id][p].Length;v++){_world[id][p][v]=_local[id][p][v]+node.spawn.Position;_globalLedger.Visit(1,"prefix/world-restore",true);}
                _bounds[id]=HiddenObjectGeometry.Bounds(_world[id]);_placed[id]=true;_actual[node.spawn.OwnerLeaf]++;_actualArea[node.spawn.OwnerLeaf]+=_areas[id];_placedIds.Add(id);AddGrid(id);
                var b=_bounds[id];long entries=(long)(Mathf.FloorToInt(b.xMax/2)-Mathf.FloorToInt(b.xMin/2)+1)*(Mathf.FloorToInt(b.yMax/2)-Mathf.FloorToInt(b.yMin/2)+1);_globalLedger.Visit(entries,"prefix/grid-restore",true);yield return false;
            }
        }
        private bool BuildSafe(int id,Vector2 point,Rect domain)
        {
            _plan.Require(!_placed[id]&&!_grid.Values.Any(v=>v.Contains(id)),"GlobalBuildSelfIndex","instance/"+id,"Every parent/candidate must exclude itself from the exact index");
            if(point.x<domain.xMin||point.x>domain.xMax||point.y<domain.yMin||point.y>domain.yMax){_safeRejectKind="domain";_safeBlocker=-1;return false;}
            int rep=_neighbourOf[id];if(rep>=0&&(!_placed[rep]||Vector2.Distance(point,_spawns[rep].Position)>NeighbourRadius(rep))){_safeRejectKind="mandatory-neighbour-domain";_safeBlocker=rep;return false;}
            if(!Safe(id,point))return false;
            if(!_target[id])foreach(int anchor in _uniqueRepresentatives)
            {
                int remaining=0;for(int other=0;other<_spawns.Length;other++)if(other!=id&&!_placed[other]&&_neighbourOf[other]==anchor)remaining++;
                if(Neighbours(anchor,point)+remaining>_plan.Settings[HiddenObjectSetting.NeighbourMax]){_safeRejectKind="reserved-neighbour-max";_safeBlocker=anchor;return false;}
            }
            return true;
        }
        private Vector2 BuildPoint(int id,int proposal,int slot,Prefix parent,ref HiddenObjectRandom random)
        {
            var domain=_frozenLayout.domains[id][proposal];
            if(_neighbourOf[id]>=0)return Candidate(id,domain,slot,ref random);
            Rect chosen;
            if(slot%4==0)
            {
                chosen=_leaves[_softHomes[id]].rect;float x0=Mathf.Max(chosen.xMin,domain.xMin),x1=Mathf.Min(chosen.xMax,domain.xMax),y0=Mathf.Max(chosen.yMin,domain.yMin),y1=Mathf.Min(chosen.yMax,domain.yMax);
                if(x1>x0&&y1>y0)return new Vector2(random.Between(x0,x1),random.Between(y0,y1));
            }
            if(slot%4==1)
            {
                _globalLedger.Visit(1,"coarse/target-cache-read",true);chosen=parent.cachedTarget;if(chosen.width>0&&chosen.height>0)
                {
                    var support=_frozenLayout.supports[id][random.Range(_frozenLayout.supports[id].Length)];var offset=HiddenObjectGeometry.Transform(support,Vector2.zero,_proposals[id][proposal].Rotation,_spawns[id].Scale);var point=new Vector2(random.Between(chosen.xMin,chosen.xMax),random.Between(chosen.yMin,chosen.yMax))-offset;
                    return new Vector2(Mathf.Clamp(point.x,domain.xMin,domain.xMax),Mathf.Clamp(point.y,domain.yMin,domain.yMax));
                }
            }
            if(slot%4==2)return Candidate(id,domain,slot|1,ref random);
            return new Vector2(random.Between(domain.xMin,domain.xMax),random.Between(domain.yMin,domain.yMax));
        }
        private float QuickBuildScore(int id,Vector2 point,Prefix parent,out float home,out float targetFraction,out int targetWindow)
        {
            int vacant=0,targetHits=0,homeHits=0;_globalLedger.Visit(1,"coarse/target-cache-read",true);targetWindow=parent.cachedTargetIndex;var target=parent.cachedTarget;var spawn=_spawns[id];
            foreach(var support in _frozenLayout.supports[id])
            {
                var world=HiddenObjectGeometry.Transform(support,point,spawn.Rotation,spawn.Scale);if(!_windowDemand.Occupied(parent.mask,world))vacant++;if(target.Contains(world))targetHits++;if(_leaves[_softHomes[id]].rect.Contains(world))homeHits++;
            }
            home=(float)homeHits/_frozenLayout.supports[id].Length;targetFraction=(float)targetHits/_frozenLayout.supports[id].Length;return (float)vacant/_frozenLayout.supports[id].Length;
        }
        private static bool SamePrefix(Prefix a,Prefix b)
        {
            if(a.depth!=b.depth)return false;
            for(;a!=null&&b!=null;a=a.parent,b=b.parent)
                if(a.depth>0&&(a.spawn.InstanceId!=b.spawn.InstanceId||a.spawn.ItemIndex!=b.spawn.ItemIndex||a.spawn.Position.x!=b.spawn.Position.x||a.spawn.Position.y!=b.spawn.Position.y||a.spawn.Scale!=b.spawn.Scale||a.spawn.Rotation!=b.spawn.Rotation))return false;
            return a==null&&b==null;
        }
        private uint PrefixKey(Prefix parent,HiddenObjectSpawn pose)
        {
            uint x=BitConverter.ToUInt32(BitConverter.GetBytes(pose.Position.x),0),y=BitConverter.ToUInt32(BitConverter.GetBytes(pose.Position.y),0);
            return HiddenObjectRandom.Mix(parent.key^x^HiddenObjectRandom.Mix(y)^(uint)(pose.InstanceId*17+pose.SelectedProposal*103));
        }
        private long FinalMetadataReserve()
        {
            long pixels=_plan.Items.Sum(i=>(long)i.HitShape.Width*i.HitShape.Height),vertices=_inventory.Sum(i=>(long)_plan.Items[i].Contours.Sum(c=>c.Points.Count));int cols=Mathf.Clamp(Mathf.CeilToInt(_plan.Region.width/_plan.Region.height*12),12,300);
            return pixels+vertices*(8L*_leaves.Count+8)+_inventory.Sum(i=>(long)_plan.Items[i].Contours.Count)*_leaves.Count*32L+12L*cols*(_spawns.Length+16L+_inventory.Sum(i=>1L+_plan.Items[i].HitShape.MeshTriangles.Length/3+(_plan.Items[i].HitShape.Bilinear?4:1)))+3L*_spawns.Length*_plan.Tasks.Count+_spawns.Length*16L+_plan.Items.Count*2L;
        }
        #endregion
        #region 外部方法
        internal IEnumerator<bool> Run()
        {
            var watch=Stopwatch.StartNew();_globalLedger=new HiddenObjectLayoutLedger(_plan.LevelId,(long)_plan.Settings[HiddenObjectSetting.ContinuityCellBudget],_candidateBudget);if(_plan.AssistWork>0)_globalLedger.Visit(_plan.AssistWork,"capture/assist");
            _globalTrace=new GlobalBuildTrace();var live=new List<Prefix>();
            try
            {
                Stage("global/capture");_globalLedger.Visit(_plan.Items.GroupBy(i=>i.ResourceSignature,StringComparer.Ordinal).Sum(g=>(long)g.First().HitShape.ByteCount),"capture/frozen-alpha-copy");
                foreach(var step in Initialize())yield return step;
                Stage("global/native-cache");_nativeCache=new HiddenObjectContinuity(_plan,_spawns.Length,_globalLedger,null,true);foreach(var step in _nativeCache.PrepareFrozenNative(_inventory.Distinct()))yield return step;
                Stage("global/frozen-input");foreach(var step in FreezeLayoutInput(_nativeCache))yield return step;
                _windowDemand=new HiddenObjectWindowDemand(_plan,_globalLedger);foreach(var step in _windowDemand.BuildAssociations())yield return step;foreach(var step in _windowDemand.CertifyMembership())yield return step;
                Stage("global/certificate");HiddenObjectContinuity.FullCostBound bound=null;foreach(var step in _nativeCache.CertifyFullMeasure(_frozenLayout.spawns,_proposals,v=>bound=v))yield return step;foreach(var step in CertifyHandoff())yield return step;
                long oneFull=bound.total,finalReserve=FinalMetadataReserve()+_finishUpper+_plan.ProofUpper(_spawns);_roundUpper=_activationUpper+oneFull+_nativeReportUpper;
                _globalTrace.certificate=new CostCertificate{cacheAndPreparation=_globalLedger.Used,projectionUpper=bound.projection,windowUpper=bound.windows,oneFullUpper=oneFull,threeFullReserve=3*_roundUpper,finalReserve=finalReserve,handoffUpper=_activationUpper,nativeReportUpper=_nativeReportUpper,roundUpper=_roundUpper,finishUpper=_finishUpper,columns=_nativeCache.FineColumns,rows=_nativeCache.FineRows,windows=_windowDemand.Windows.Length,edgePolicy="Original shared20M; independent final exact geometry cannot borrow another ledger",units="Original visit metric plus explicit native pixels/vertices, cell/array/window/control/report copies and named lifecycle metadata"};
                _roundTokens=new HiddenObjectLayoutLedger.Reservation[3];for(int round=0;round<3;round++)_roundTokens[round]=_globalLedger.ReserveNamed("round"+round+"/handoff-native-report",_roundUpper);
                _finalToken=_globalLedger.ReserveNamed("final/geometry-business-finish",finalReserve);_stopToken=_globalLedger.ReserveNamed("stop/four-fixed-records",512);_diagnosticToken=_globalLedger.ReserveNamed("diagnostic/checkpoints-first-difference",2048);_globalTrace.certificate.softLimit=_globalLedger.SoftCeiling;Point("reserved");yield return false;
                bool accepted=false;
                for(int round=0;round<3&&!accepted;round++)
                {
                    _rounds=round+1;Stage("global/homes");Point("round-start",round);
                    // This original bounded home allocation is search work; reserve a safe metadata upper before it.
                    long n=_spawns.Length,h=_leaves.Count,w=_windowDemand.Windows.Length,kmax=_proposals.Max(k=>k.Length);long homeUpper=16*(n+h+w)+3*h*w+n*h*(kmax*(1+kmax)+w)+3*n*n+4*n*w;
                    if(!Payable(homeUpper,round,-1,-1)){_roundTokens[round].Dispose();Point("round-stop",round);continue;}
                    long homeStart=_globalLedger.Used;foreach(var step in AllocateSoftHomes(round))yield return step;_plan.Require(_globalLedger.Used-homeStart<=homeUpper,"CostCertificateViolation","home/upper","Home metadata exceeded bound");
                    long rootUpper=2L*((_windowDemand.Columns*_windowDemand.Rows+63)/64)+2L*_windowDemand.Windows.Length;
                    if(!Payable(rootUpper,round,0,-1)){_roundTokens[round].Dispose();Point("round-stop",round);continue;}
                    var root=new Prefix{depth=0,key=HiddenObjectRandom.Mix((uint)_plan.Seed^(uint)round),mask=new HiddenObjectPrefixMask(_windowDemand.Columns*_windowDemand.Rows,_globalLedger)};live.Add(root);root.summary=_windowDemand.Empty();var beam=new List<Prefix>{root};bool stopped=false;
                    for(int depth=0;depth<_buildSchedule.Length&&beam.Count>0;depth++)
                    {
                        Stage("global/positions");yield return false;List<Prefix> next=null;foreach(var step in BuildProductionLayer(round,depth,beam,live,v=>next=v))yield return step;
                        if(next==null||next.Count==0){bool previous=ShadowProbeEnabled;ShadowProbeEnabled=true;try{CaptureShadowNoChild(round,depth,_buildSchedule[depth],beam);}finally{ShadowProbeEnabled=previous;}stopped=true;break;}
                        foreach(var parent in beam){parent.mask.Dispose();live.Remove(parent);}beam=next;yield return false;
                    }
                    if(!stopped&&beam.Count>0)
                    {
                        int completeIndex=0;
                        foreach(var complete in beam.OrderBy(p=>p.summary.maximum).ThenBy(p=>p.summary.sum).ThenBy(p=>p.summary.debt).ThenByDescending(p=>p.natural))
                        {
                            HiddenObjectLayoutLedger.Reservation token;
                            if(completeIndex++==0)token=_roundTokens[round];else{if(_globalLedger.Free<_roundUpper+24)break;token=_globalLedger.ReserveNamed("round"+round+"/second-complete",_roundUpper);}
                            HiddenObjectContinuity measure=null;HiddenObjectContinuityReport report=null;long before=_globalLedger.Used;
                            using(_globalLedger.Enter(token))
                            {
                                foreach(var step in ActivatePrefix(complete))yield return step;Stage("global/native-certification");_globalLedger.BeginFullMeasure();_continuityValidations++;
                                measure=new HiddenObjectContinuity(_plan,_spawns.Length,_globalLedger,_nativeCache);long nativeStart=_globalLedger.Used;
                                for(int i=0;i<_spawns.Length;i++)foreach(var step in measure.SetItem(i,_spawns[i]))yield return step;foreach(var step in measure.Measure(_plan.Viewport))yield return step;
                                long used=_globalLedger.Used-nativeStart;_plan.Require(used<=oneFull,"CostCertificateViolation","native/upper","Actual native cost exceeded bound");report=measure.Report;
                                _globalLedger.Visit(_nativeReportUpper,"native/report-fields-and-export-read");
                                _nativeBuilds.Add(new NativeBuildTrace{round=round,branch=(int)complete.key,before=before,after=_globalLedger.Used,upper=_roundUpper,passed=report.Passed,maximum=report.MaximumDeficit,sum=report.SumDeficit,empty=report.MaxThickEmptyRectFraction,ratio=report.WindowCoverageRatio,layout=_spawns.Select(p=>new FailedSpawn{id=p.InstanceId,item=_plan.Items[p.ItemIndex].Id,x=p.Position.x,y=p.Position.y,angle=p.Rotation,firstAngle=p.FirstProposalAngle,proposal=p.SelectedProposal,scale=p.Scale,padding=p.MotionPadding,band=_band[p.InstanceId],neighbourOf=_neighbourOf[p.InstanceId],representative=Array.IndexOf(_uniqueRepresentatives,p.InstanceId)>=0,placed=true}).ToArray(),windows=report.Windows.Select(w=>new FailureWindow{x=w.View.x,y=w.View.y,width=w.View.width,height=w.View.height,coverage=w.Coverage,empty=w.ThickEmptyFraction,emptyX=w.ThickEmptyRect.x,emptyY=w.ThickEmptyRect.y,emptyWidth=w.ThickEmptyRect.width,emptyHeight=w.ThickEmptyRect.height}).ToArray()});
                            }
                            token.Dispose();Point("native-complete",round);
                            if(_continuity==null||report.MaximumDeficit<_continuity.Report.MaximumDeficit||report.MaximumDeficit==_continuity.Report.MaximumDeficit&&report.SumDeficit<_continuity.Report.SumDeficit)_continuity=measure;
                            if(_plan.Settings[HiddenObjectSetting.ContinuityEnabled]==0||report.Passed){_continuity=measure;accepted=true;break;}
                            bool previous=ShadowProbeEnabled;ShadowProbeEnabled=true;try{CaptureShadowAncestor(complete,report);}finally{ShadowProbeEnabled=previous;}
                        }
                    }
                    if(!accepted&&!stopped)StopRound("NativeQualityFailed",round,_spawns.Length,-1);foreach(var node in beam){node.mask.Dispose();live.Remove(node);}_roundTokens[round].Dispose();Point("round-end",round);
                }
                if(!accepted){StopRound("GlobalBuildUnreachable",_rounds-1,-1,-1);throw new HiddenObjectDiagnostic("GlobalBuildUnreachable",_plan.LevelId,"globalBuild","At most original three rounds ended without complete original gates; not proof of mathematical impossibility");}
                foreach(var token in _roundTokens)token.Dispose();_plan.Continuity=_continuity.Report;_plan.VisualOccupancy=_continuity;
                Point("final-start");_finalScope=_globalLedger.Enter(_finalToken);foreach(var step in FinalizeLayout(watch))yield return step;_awaitingFinish=true;
            }
            finally
            {
                foreach(var delta in _productionDeltas)delta.Dispose();_productionDeltas.Clear();foreach(var node in live)node.mask?.Dispose();live.Clear();if(!_awaitingFinish)ReleaseProductionReservations();SnapshotGlobalTrace();
            }
        }

        #endregion
    }
}
