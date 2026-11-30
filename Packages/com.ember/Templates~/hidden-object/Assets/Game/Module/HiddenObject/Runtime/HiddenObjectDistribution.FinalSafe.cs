using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectDistribution
    {
        #region 内部参数
        [Serializable] private sealed class ContinuityFinalSafeTrace
        {
            public int pass,epoch,rank,donor,proposal,blocker;
            public float x,y;
            public bool placedBefore,placedAtSafe,selfInGridBefore,selfInGridAtSafe,selfInNear,enteredFine;
            public string kind;
        }
        private readonly List<ContinuityFinalSafeTrace> _continuityFinalSafe=new();
        #endregion
        #region 内部方法
        private bool PrepareContinuityFinalSafe(int pass,int epoch,int rank,int donor,int proposal,Vector2 point)
        {
            var trace=new ContinuityFinalSafeTrace{pass=pass,epoch=epoch,rank=rank,donor=donor,proposal=proposal,x=point.x,y=point.y,placedBefore=_placed[donor],selfInGridBefore=_grid.Values.Any(ids=>ids.Contains(donor))};
            // A failed previous finalist restores the donor and its index entry.
            // Every new finalist must withdraw both state and index before Safe.
            _placed[donor]=false;RebuildPlacementIndex();SelectVariant(donor,proposal);
            trace.placedAtSafe=_placed[donor];trace.selfInGridAtSafe=_grid.Values.Any(ids=>ids.Contains(donor));
            bool safe=Safe(donor,point);trace.selfInNear=_near.Contains(donor);trace.blocker=_safeBlocker;trace.kind=_safeRejectKind;trace.enteredFine=safe;
            _continuityFinalSafe.Add(trace);return safe;
        }
        #endregion
    }
}
