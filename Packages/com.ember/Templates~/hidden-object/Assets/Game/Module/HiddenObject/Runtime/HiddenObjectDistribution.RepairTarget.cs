using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectDistribution
    {
        #region 内部方法
        internal static Rect SelectRepairRectangle(HiddenObjectContinuityReport report,float threshold,bool alternate)
        {
            var worst=report.WorstEmptyRect;
            if(worst.width<=0||worst.height<=0)return report.Windows.OrderBy(w=>w.Coverage).First().View;
            if(!alternate)return worst;
            foreach(var window in report.Windows.OrderByDescending(w=>w.ThickEmptyFraction))
            {
                var candidate=window.ThickEmptyRect;if(window.ThickEmptyFraction<=threshold||candidate.width<=0||candidate.height<=0)continue;
                float width=Mathf.Max(0,Mathf.Min(worst.xMax,candidate.xMax)-Mathf.Max(worst.xMin,candidate.xMin));
                float height=Mathf.Max(0,Mathf.Min(worst.yMax,candidate.yMax)-Mathf.Max(worst.yMin,candidate.yMin));
                // Adjacent diagnostic windows often report the same hole with a
                // slightly clipped edge. Give one existing slot another bad region.
                if(width*height>=.75f*Mathf.Min(worst.width*worst.height,candidate.width*candidate.height))continue;
                return candidate;
            }
            return worst;
        }
        #endregion
    }
}
