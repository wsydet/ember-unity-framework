using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectDistribution
    {
        private sealed class InitialSafeCandidate
        {internal HiddenObjectSpawn spawn;internal Rect bounds;internal float basic,noise,split,score;internal int candidate;}
        [Serializable] private sealed class InitialGuideRefinementTrace
        {
            public int round,id,epoch,columns,rows,selected;public bool completed;public string reason;
            public float[] roi,points,oldScores,oldSplit,basic,noise,gains,newScores;public int[] alphaHits,proposals,candidates;
            public long ledgerBefore,workBefore,workAfter,refinementBefore,refinementAfter,upperBound;
        }
        private readonly List<InitialGuideRefinementTrace> _initialGuideRefinements=new();
        private IEnumerable<bool> RefineInitialSelection(int id,int round,List<InitialSafeCandidate> candidates,Action<Vector2> complete)
        {
            var first=candidates[0];complete(first.spawn.Position);
            var trace=new InitialGuideRefinementTrace{round=round,id=id,epoch=_placementGuide.Epoch,roi=new[]{_placementGuide.ThickRect.x,_placementGuide.ThickRect.y,_placementGuide.ThickRect.width,_placementGuide.ThickRect.height},points=candidates.SelectMany(v=>new[]{v.spawn.Position.x,v.spawn.Position.y}).ToArray(),oldScores=candidates.Select(v=>v.score).ToArray(),oldSplit=candidates.Select(v=>v.split).ToArray(),basic=candidates.Select(v=>v.basic).ToArray(),noise=candidates.Select(v=>v.noise).ToArray(),proposals=candidates.Select(v=>v.spawn.SelectedProposal).ToArray(),candidates=candidates.Select(v=>v.candidate).ToArray(),workBefore=_placementGuide.Work,refinementBefore=_placementGuide.RefinementWork,gains=Array.Empty<float>(),newScores=Array.Empty<float>(),alphaHits=Array.Empty<int>(),reason="SingleFinalist"};
            if(_initialGuideRefinements.Count<2048)_initialGuideRefinements.Add(trace);
            if(candidates.Count>=2)
            {
                long pending=_placementGuide.Work-_continuityGuideCharged;_plan.Require(pending>=0,"ContinuityLedgerState","initialGuide","粗提示成本不能回退");
                trace.ledgerBefore=(_continuity?.Work??0)+pending;HiddenObjectGuideRefinement result=null;
                foreach(var step in _placementGuide.RefinePair(first.spawn,first.bounds,candidates[1].spawn,candidates[1].bounds,trace.ledgerBefore,v=>result=v))yield return step;
                trace.reason=_placementGuide.RefinementReason;
                if(result!=null)
                {
                    trace.completed=true;trace.epoch=result.epoch;trace.columns=result.columns;trace.rows=result.rows;trace.gains=result.gains;trace.alphaHits=result.alphaHits;trace.upperBound=result.upperBound;
                    trace.newScores=candidates.Select((v,i)=>v.basic+1.2f*result.gains[i]+v.noise).ToArray();trace.selected=trace.newScores[1]>trace.newScores[0]?1:0;
                    complete(candidates[trace.selected].spawn.Position);
                }
            }
            trace.workAfter=_placementGuide.Work;trace.refinementAfter=_placementGuide.RefinementWork;
        }
    }
}
