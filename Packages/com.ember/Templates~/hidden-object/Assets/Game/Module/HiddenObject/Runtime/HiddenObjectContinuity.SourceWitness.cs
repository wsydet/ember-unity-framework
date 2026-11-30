using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectContinuity
    {
        private long _sourceWitnessWork;private int _sourceWitnessStops;
        internal long SourceWitnessWork=>_sourceWitnessWork;
        internal int SourceWitnessStops=>_sourceWitnessStops;
        #region 内部方法
        private bool SourceWitnessVisit()
        {
            // A bounded exact ranking hint still preserves the fine reserve.
            if(_sourceWitnessWork>=Math.Min(1000000,_budget/32)||_work>=_budget-Math.Min(8000000,_budget/3)){_sourceWitnessStops++;return false;}
            _sourceWitnessWork++;Visit();return true;
        }
        internal IEnumerable<bool> EmptyWithout(int id,Rect rectangle,Action<bool> complete)
        {
            complete(false);if(_instanceCells[id]==null)yield break;
            var own=new HashSet<int>();int work=0;
            foreach(int cell in _instanceCells[id]){if(!SourceWitnessVisit())yield break;own.Add(cell);if((++work&511)==0)yield return false;}
            int x0=Mathf.Clamp(Mathf.FloorToInt((rectangle.xMin-_plan.Region.xMin)/_dx),0,_columns-1),x1=Mathf.Clamp(Mathf.CeilToInt((rectangle.xMax-_plan.Region.xMin)/_dx)-1,0,_columns-1);
            int y0=Mathf.Clamp(Mathf.FloorToInt((rectangle.yMin-_plan.Region.yMin)/_dy),0,_rows-1),y1=Mathf.Clamp(Mathf.CeilToInt((rectangle.yMax-_plan.Region.yMin)/_dy)-1,0,_rows-1);
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
            {
                if(!SourceWitnessVisit())yield break;int cell=y*_columns+x;if(_counts[cell]>(own.Contains(cell)?1:0))yield break;
                if((++work&511)==0)yield return false;
            }
            complete(true);
        }
        #endregion
    }
}
