using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Game.HiddenObject
{
    /// <summary>同一冻结初态的独立、有计数上限的窗口复核。Dispose不会发布部分报告。</summary>
    public sealed class HiddenObjectViewportValidationJob : IDisposable
    {
        private readonly HiddenObjectPlan _plan;
        private readonly HiddenObjectViewportSpec _actual;
        private readonly HiddenObjectContinuity _measurement;
        private IEnumerator<bool> _steps;
        private HiddenObjectContinuityReport _result;
        private bool _done,_disposed;
        public double MaximumSliceMilliseconds {get;private set;}
        public double WorkMilliseconds {get;private set;}
        public HiddenObjectContinuityReport Result=>_done?_result:throw new InvalidOperationException("窗口复核尚未完整成功");
        public HiddenObjectViewportValidationJob(HiddenObjectPlan plan,HiddenObjectViewportSpec actual)
        {
            _plan=plan??throw new ArgumentNullException(nameof(plan));_actual=actual??throw new ArgumentNullException(nameof(actual));
            float ratio=actual.LogicalPixelsPerWorld/plan.Viewport.LogicalPixelsPerWorld;
            bool adaptive=plan.LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy;
            plan.Require(plan.MinimumLogicalPixels*ratio>=(adaptive?18:32)&&plan.MinimumCorePixels*ratio>=(adaptive?8:20),"ViewportClickSize","viewport","冻结="+plan.Viewport+"；实际="+actual+"；点击底线不满足");
            if(adaptive)plan.Require(actual.ActualPixelHeight>0&&plan.MinimumLogicalPixels/plan.Viewport.LogicalPixelsPerWorld*actual.ActualPixelsPerWorld>=24&&plan.MinimumCorePixels/plan.Viewport.LogicalPixelsPerWorld*actual.ActualPixelsPerWorld>=12,"ViewportClickSize","viewport/pixels","实际24/12px双门不满足");
            plan.Require(actual.Mode==plan.ScrollMode,"ViewportSpecMismatch","viewport/mode","运行窗口模式须与冻结Plan相同");
            bool same=Mathf.Abs(actual.ReferenceAspect-plan.Viewport.ReferenceAspect)<1e-6f&&Mathf.Abs(actual.VisibleWorldHeight-plan.Viewport.VisibleWorldHeight)<1e-6f;
            if(!same)_measurement=plan.VisualOccupancy.CreateMeasurement();
            _steps=Validate(same).GetEnumerator();
        }
        private IEnumerable<bool> Validate(bool same)
        {
            var frame=_actual.Frame(_plan.Region);var initial=frame.View(frame.InitialCenter);
            _plan.Require(_plan.SafetyBounds!=null&&_plan.SafetyBounds.Count==_plan.Spawns.Count,"ViewportFootprintMissing","viewport","冻结Plan缺少最终包络");
            for(int i=0;i<_plan.SafetyBounds.Count;i++)
            {_plan.Require(frame.TryNearestCenter(_plan.SafetyBounds[i],frame.InitialCenter,out _),"ViewportUnreachable","instance/"+i,"完整运动包络不能在有限地图中完整显示");yield return false;}
            for(int t=0;t<_plan.Tasks.Count;t++)
            {
                bool first=_plan.Mode==HiddenObjectQueueMode.Grouped?_plan.Tasks[t].Group==0:t<_plan.Slots;
                if(!first||_plan.Settings.Legacy)continue;var task=_plan.Tasks[t];int count=0;
                for(int i=0;i<_plan.Spawns.Count;i++)
                {var b=_plan.SafetyBounds[i];if(task.MatchesItem(_plan.Spawns[i].ItemIndex)&&b.xMin>=initial.xMin-1e-5f&&b.xMax<=initial.xMax+1e-5f&&b.yMin>=initial.yMin-1e-5f&&b.yMax<=initial.yMax+1e-5f)count++;yield return false;}
                int required=Math.Min(task.Supply,Math.Max(1,Mathf.CeilToInt(task.Required*_plan.Settings[HiddenObjectSetting.FirstScreenFraction])));
                _plan.Require(count>=required,"ViewportFirstScreenUnreachable","tasks/"+task.Id,"实际完整首屏="+count+"/"+required);
            }
            if(!same)foreach(var step in _measurement.Measure(_actual))yield return step;
        }
        public bool Step(int maxWork=4096,double maxMilliseconds=4)
        {
            if(_disposed)throw new ObjectDisposedException(nameof(HiddenObjectViewportValidationJob));if(_done)return true;
            var watch=Stopwatch.StartNew();
            try
            {
                for(int i=0;i<Math.Max(1,maxWork);i++)
                {
                    if(!_steps.MoveNext())
                    {
                        var report=_measurement==null?_plan.Continuity:_measurement.Report;
                        _plan.Require(_plan.Settings[HiddenObjectSetting.ContinuityEnabled]==0||report.Passed,"ViewportSpecMismatch","viewport","冻结="+_plan.Viewport+"；实际="+_actual+"；实际最差窗比="+report.WindowCoverageRatio+"，厚空矩形="+report.MaxThickEmptyRectFraction);
                        _result=report;_done=true;_steps.Dispose();_steps=null;return true;
                    }
                    if(watch.Elapsed.TotalMilliseconds>=maxMilliseconds)break;
                }
                return false;
            }
            finally{double elapsed=watch.Elapsed.TotalMilliseconds;WorkMilliseconds+=elapsed;MaximumSliceMilliseconds=Math.Max(MaximumSliceMilliseconds,elapsed);}
        }
        public void Dispose(){if(_disposed)return;_disposed=true;_steps?.Dispose();_steps=null;}
    }
}
