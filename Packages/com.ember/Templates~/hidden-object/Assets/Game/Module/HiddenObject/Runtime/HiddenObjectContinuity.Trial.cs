using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectContinuity
    {
        #region 内部方法
        // A writable generation trial owns every mutable occupancy/cache array.
        // Lists of committed cells and native polygons are immutable values: SetItem
        // replaces the trial's list reference and never edits a published list.
        private HiddenObjectContinuity(HiddenObjectContinuity source,bool writable)
        {
            _plan=source._plan;_columns=source._columns;_rows=source._rows;_dx=source._dx;_dy=source._dy;_budget=source._budget;
            _counts=new ushort[source._counts.Length];_stamps=new int[_counts.Length];_prefix=new int[source._prefix.Length];
            _instanceCells=(List<int>[])source._instanceCells.Clone();
            foreach(var value in source._native)_native.Add(value.Key,value.Value);
            foreach(var value in source._nativeBySignature)_nativeBySignature.Add(value.Key,value.Value);
            _nativePixels=source._nativePixels;_projectedPolygons=source._projectedPolygons;_work=source._work;
            _nativeSourceQueries=source._nativeSourceQueries;_nativeSourceCacheHits=source._nativeSourceCacheHits;_nativeSourceWork=source._nativeSourceWork;_nativeSourceStops=source._nativeSourceStops;_sourceWitnessWork=source._sourceWitnessWork;_sourceWitnessStops=source._sourceWitnessStops;_sourceRankingWork=source._sourceRankingWork;_sourceRankingStops=source._sourceRankingStops;Report=source.Report;
            _changedBounds.AddRange(source._changedBounds);
        }
        internal IEnumerable<bool> CreateWritableTrial(Action<HiddenObjectContinuity> complete)
        {
            var trial=new HiddenObjectContinuity(this,true);
            for(int start=0;start<_counts.Length;start+=1024)
            {
                int count=Math.Min(1024,_counts.Length-start);
                for(int i=0;i<count;i++){Visit();trial._counts[start+i]=_counts[start+i];}
                yield return false;
            }
            trial._work=_work;complete(trial);
        }
        internal void AbsorbTrialCosts(HiddenObjectContinuity trial)
        {
            if(!ReferenceEquals(_plan,trial._plan)||_budget!=trial._budget)throw new InvalidOperationException("Trial ledger belongs to another Plan");
            _work=Math.Max(_work,trial._work);_nativePixels=Math.Max(_nativePixels,trial._nativePixels);
            _projectedPolygons=Math.Max(_projectedPolygons,trial._projectedPolygons);
            _nativeSourceQueries=Math.Max(_nativeSourceQueries,trial._nativeSourceQueries);_nativeSourceCacheHits=Math.Max(_nativeSourceCacheHits,trial._nativeSourceCacheHits);_nativeSourceWork=Math.Max(_nativeSourceWork,trial._nativeSourceWork);_nativeSourceStops=Math.Max(_nativeSourceStops,trial._nativeSourceStops);_sourceWitnessWork=Math.Max(_sourceWitnessWork,trial._sourceWitnessWork);_sourceWitnessStops=Math.Max(_sourceWitnessStops,trial._sourceWitnessStops);_sourceRankingWork=Math.Max(_sourceRankingWork,trial._sourceRankingWork);_sourceRankingStops=Math.Max(_sourceRankingStops,trial._sourceRankingStops);
        }
        internal bool CanStartTrial=>_budget-_work>Math.Max(2000000,(long)_counts.Length*8);
        // The ranking histogram is rebuilt from this trial's joint occupancy.
        // Unknown estimates stay unknown, and never certify a final window.
        internal IEnumerable<bool> RankCurrentObjective(Action<float,float> complete)
        {
            _sourceRanking=null;
            foreach(var step in PrepareSourceRanking())yield return step;
            if(_sourceRanking==null){complete(-1,-1);yield break;}
            float maximum=0,sum=0;
            foreach(var window in Report.Windows)
            {
                float empty=-1;foreach(var step in RankWindow(_sourceRanking,window.View,null,null,v=>empty=v))yield return step;
                if(empty<0){complete(-1,-1);yield break;}maximum=Mathf.Max(maximum,empty);sum+=empty;
            }
            complete(maximum,sum);
        }
        #endregion
    }
}
