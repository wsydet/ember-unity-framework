using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectDistribution
    {
        #region 内部参数
        [Serializable] private sealed class ContinuityBaseline
        {
            public int round,extraFine,selectedRound,candidates;
            public long visits,guideVisits,guideRefinementVisits,nativePixels,projectedRuns;public int guideRefinementPairs,guideRefinementSkips;
            public float maximum,sum,empty;public bool selected,passed;
        }
        private readonly List<ContinuityBaseline> _continuityBaselines=new();
        private long _continuityGuideCharged;
        #endregion
        #region 内部方法
        private IEnumerable<bool> MeasureContinuityBaseline(int round)
        {
            Stage("continuityBaseline");var previous=_continuity;
            _continuity=new HiddenObjectContinuity(_plan,_spawns.Length);
            // A new candidate never starts a new ledger. Discarded candidates,
            // native projection and the coarse initial guide remain fully charged.
            if(previous!=null)_continuity.AbsorbTrialCosts(previous);
            long guide=_placementGuide?.Work??0;_continuity.ChargeExternalWork(guide-_continuityGuideCharged);_continuityGuideCharged=guide;
            if(_continuityBaselines.Count>0)_continuityValidations++;
            for(int i=0;i<_spawns.Length;i++)foreach(var step in _continuity.SetItem(i,_spawns[i]))yield return step;
            foreach(var step in _continuity.Measure(_plan.Viewport))yield return step;
            var report=_continuity.Report;
            _continuityBaselines.Add(new ContinuityBaseline{round=round,guideRefinementVisits=_placementGuide?.RefinementWork??0,guideRefinementPairs=_placementGuide?.RefinementCompleted??0,guideRefinementSkips=_placementGuide?.RefinementBudgetSkips??0,extraFine=_continuityBaselines.Count==0?0:1,candidates=_attempts,visits=_continuity.Work,guideVisits=guide,nativePixels=report.NativePixels,projectedRuns=report.ProjectedRunPolygons,maximum=report.MaximumDeficit,sum=report.SumDeficit,empty=report.MaxThickEmptyRectFraction,passed=report.Passed});
        }
        private static bool ContinuityImproves(HiddenObjectContinuityReport next,HiddenObjectContinuityReport before)
            =>next.MaximumDeficit<before.MaximumDeficit-1e-5f||Math.Abs(next.MaximumDeficit-before.MaximumDeficit)<=1e-5f&&next.SumDeficit<before.SumDeficit-1e-5f;
        private void RestoreContinuityBaseline(HiddenObjectSpawn[] spawns,HiddenObjectContinuity model,int round)
        {
            _placementGuide?.Invalidate();var last=_continuity;for(int id=0;id<spawns.Length;id++)RestoreContinuityPose(id,spawns[id],true);RebuildPlacementIndex();
            _continuity=model;if(last!=null)_continuity.AbsorbTrialCosts(last);
            long guide=_placementGuide?.Work??0;_continuity.ChargeExternalWork(guide-_continuityGuideCharged);_continuityGuideCharged=guide;
            foreach(var entry in _continuityBaselines){entry.selected=entry.round==round;entry.selectedRound=round;}
        }
        #endregion
    }
}
