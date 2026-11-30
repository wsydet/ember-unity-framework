using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectDistribution
    {
        #region 内部参数
        private sealed class ContinuityBlockedPose {internal int proposal,blocker;internal Vector2 point;internal float distance;}
        [Serializable] private sealed class ContinuityPairTrace
        {
            public int pass,epoch,a,b,trial,proposalA,proposalB,blocker,fine;
            public string result;public float ax,ay,bx,by,coarseMaximum,coarseSum,beforeMaximum,beforeSum,afterMaximum,afterSum;
            public long visits;public bool accepted;
        }
        private readonly List<ContinuityPairTrace> _continuityPairs=new();
        private bool ContinuityFree(int id)=>id>=0&&_band[id]<0&&_neighbourOf[id]<0&&Array.IndexOf(_uniqueRepresentatives,id)<0;
        #endregion
        #region 内部方法
        private void RestoreContinuityPose(int id,HiddenObjectSpawn original,bool placed)
        {
            _placed[id]=false;SelectVariant(id,original.SelectedProposal);Move(id,original.Position,Domain(id));_spawns[id]=original;
            // Safe writes the world cache even when rejecting a candidate.
            for(int p=0;p<_local[id].Length;p++)for(int v=0;v<_local[id][p].Length;v++)_world[id][p][v]=_local[id][p][v]+original.Position;
            _placed[id]=placed;
        }
        private bool ContinuityPairSafe(int a,int proposalA,Vector2 pointA,int b,int proposalB,Vector2 pointB)
        {
            _placed[a]=_placed[b]=false;SelectVariant(a,proposalA);SelectVariant(b,proposalB);RebuildPlacementIndex();
            if(!Domain(a).Contains(pointA)||!Domain(b).Contains(pointB)||!Safe(a,pointA))return false;
            Move(a,pointA,Domain(a));_placed[a]=true;RebuildPlacementIndex();
            if(!Safe(b,pointB))return false;Move(b,pointB,Domain(b));_placed[b]=true;RebuildPlacementIndex();
            // A was tested before B entered; certify the final pair and all integer quotas.
            _placed[a]=false;RebuildPlacementIndex();bool safe=Safe(a,pointA);_placed[a]=true;RebuildPlacementIndex();
            return safe&&_uniqueRepresentatives.All(rep=>Neighbours(rep)>=_plan.Settings[HiddenObjectSetting.NeighbourMin]&&Neighbours(rep)<=_plan.Settings[HiddenObjectSetting.NeighbourMax]);
        }
        private IEnumerable<bool> TryContinuityPair(int donor,HiddenObjectSpawn original,List<ContinuityBlockedPose> blocked,int reservedTokens,int pass,int epoch,Action<int> accepted)
        {
            if(reservedTokens<2||!ContinuityFree(donor)||blocked.Count==0||!_continuity.CanStartTrial)yield break;
            var chosen=blocked.OrderBy(p=>p.distance).ThenBy(p=>p.proposal).ThenBy(p=>p.blocker).First();int other=chosen.blocker;
            if(!ContinuityFree(other))yield break;
            var second=_spawns[other];var before=_continuity.Report;var main=_continuity;HiddenObjectContinuity shadow=null;bool committed=false;
            var traces=new List<ContinuityPairTrace>();
            var poses=blocked.Where(p=>p.blocker==other).OrderBy(p=>p.distance).ThenBy(p=>p.proposal).ToArray();
            (int proposalA,Vector2 pointA,int proposalB,Vector2 pointB,float maximum,float sum)? best=null;
            try
            {
                int trials=Math.Min(4,reservedTokens/2);
                for(int trial=0;trial<trials;trial++)
                {
                    // These two tokens were reserved from the existing 4x16 slots.
                    // No additional position or angle samples are drawn here.
                    var pose=poses[Math.Min(trial/2,poses.Length-1)];int proposalB=trial==3?(second.SelectedProposal+1)%_proposals[other].Length:second.SelectedProposal;
                    var direction=(second.Position-pose.point).normalized;if(direction.sqrMagnitude<.1f)direction=(second.Position-original.Position).normalized;
                    float distance=Mathf.Min(_plan.Viewport.VisibleWorldWidth,_plan.Viewport.VisibleWorldHeight)*(trial==0?.0625f:.125f);
                    var pointB=trial<2?second.Position+direction*distance:original.Position;
                    _placed[donor]=_placed[other]=false;SelectVariant(other,proposalB);var domain=Domain(other);pointB=new Vector2(Mathf.Clamp(pointB.x,domain.xMin,domain.xMax),Mathf.Clamp(pointB.y,domain.yMin,domain.yMax));
                    var trace=new ContinuityPairTrace{pass=pass,epoch=epoch,a=donor,b=other,trial=trial,proposalA=pose.proposal,proposalB=proposalB,ax=pose.point.x,ay=pose.point.y,bx=pointB.x,by=pointB.y,beforeMaximum=before.MaximumDeficit,beforeSum=before.SumDeficit};_continuityPairs.Add(trace);traces.Add(trace);
                    bool safe=ContinuityPairSafe(donor,pose.proposal,pose.point,other,proposalB,pointB);trace.blocker=_safeBlocker;
                    if(!safe){trace.result="FinalGeometryOrQuotaRejected";RestoreContinuityPose(donor,original,false);RestoreContinuityPose(other,second,true);RebuildPlacementIndex();yield return false;continue;}
                    if(shadow==null)foreach(var step in main.CreateWritableTrial(v=>shadow=v))yield return step;
                    // Start every joint evaluation from the last committed occupancy,
                    // not by summing two independent source-loss estimates.
                    foreach(var step in shadow.SetItem(donor,_spawns[donor])){main.AbsorbTrialCosts(shadow);yield return step;}
                    foreach(var step in shadow.SetItem(other,_spawns[other])){main.AbsorbTrialCosts(shadow);yield return step;}
                    float maximum=-1,sum=-1;foreach(var step in shadow.RankCurrentObjective((a,b)=>{maximum=a;sum=b;})){main.AbsorbTrialCosts(shadow);yield return step;}
                    main.AbsorbTrialCosts(shadow);trace.coarseMaximum=maximum;trace.coarseSum=sum;trace.result=maximum<0?"CoarseUnknown":"CoarseRanked";trace.visits=main.Work;
                    if(best==null||maximum>=0&&(best.Value.maximum<0||maximum<best.Value.maximum||maximum==best.Value.maximum&&sum<best.Value.sum))best=(pose.proposal,pose.point,proposalB,pointB,maximum,sum);
                    RestoreContinuityPose(donor,original,false);RestoreContinuityPose(other,second,true);RebuildPlacementIndex();yield return false;
                }
                if(best==null||_continuityValidations>=24)yield break;
                var selected=best.Value;if(!ContinuityPairSafe(donor,selected.proposalA,selected.pointA,other,selected.proposalB,selected.pointB))yield break;
                foreach(var step in shadow.SetItem(donor,_spawns[donor])){main.AbsorbTrialCosts(shadow);yield return step;}
                foreach(var step in shadow.SetItem(other,_spawns[other])){main.AbsorbTrialCosts(shadow);yield return step;}
                foreach(var step in shadow.Measure(_plan.Viewport)){main.AbsorbTrialCosts(shadow);yield return step;}
                main.AbsorbTrialCosts(shadow);_continuityValidations++;var after=shadow.Report;
                bool improved=after.MaximumDeficit<before.MaximumDeficit-1e-5f||Mathf.Abs(after.MaximumDeficit-before.MaximumDeficit)<=1e-5f&&after.SumDeficit<before.SumDeficit-1e-5f;
                var final=new ContinuityPairTrace{pass=pass,epoch=epoch,a=donor,b=other,trial=-1,proposalA=selected.proposalA,proposalB=selected.proposalB,ax=selected.pointA.x,ay=selected.pointA.y,bx=selected.pointB.x,by=selected.pointB.y,fine=1,beforeMaximum=before.MaximumDeficit,beforeSum=before.SumDeficit,afterMaximum=after.MaximumDeficit,afterSum=after.SumDeficit,accepted=improved,visits=main.Work,result=improved?"Accepted":"GlobalObjectiveRejected"};_continuityPairs.Add(final);
                if(improved){_continuity=shadow;committed=true;accepted(other);}
            }
            finally
            {
                if(shadow!=null)main.AbsorbTrialCosts(shadow);
                if(!committed){RestoreContinuityPose(donor,original,false);RestoreContinuityPose(other,second,true);RebuildPlacementIndex();}
            }
        }
        #endregion
    }
}
