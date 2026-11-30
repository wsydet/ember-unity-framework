using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectDistribution
    {
        #region 内部参数
        private sealed class ContinuitySourceWitness
        {internal HiddenObjectSpawn source;internal Rect rectangle,view;}
        [Serializable] private sealed class ContinuitySourceRisk
        {public int donor,epoch,pass,slot;public float[] rectangle,target;public float lowerBound,beforeMaximum,width,height;public long visits;}
        private readonly Dictionary<int,ContinuitySourceWitness> _continuitySourceWitnesses=new();
        private readonly List<ContinuitySourceRisk> _continuitySourceRisks=new();
        private readonly Dictionary<(int id,Rect rectangle,Rect view),bool> _continuitySourceEmptyCache=new();
        private int _continuitySourceEmptyEpoch=-1;
        #endregion
        #region 内部方法
        private void RememberContinuitySourceWitness(int id,HiddenObjectSpawn source,HiddenObjectContinuityReport failed,HiddenObjectContinuityReport before)
        {
            float bound=failed.MaxThickEmptyRectFraction/Mathf.Max(1e-6f,_plan.Settings[HiddenObjectSetting.MaxThickEmptyRectFraction])-1;
            if(bound>before.MaximumDeficit+1e-5f)
                _continuitySourceWitnesses[id]=new ContinuitySourceWitness{source=source,rectangle=failed.WorstEmptyRect,view=failed.WorstWindow};
        }
        private IEnumerable<bool> MeasureContinuitySourceRisk(int id,Rect target,int epoch,int pass,int slot,Action<bool> complete)
        {
            complete(false);if(!_continuitySourceWitnesses.TryGetValue(id,out var witness))yield break;
            var source=_spawns[id];
            if(source.Position!=witness.source.Position||source.Rotation!=witness.source.Rotation||source.Scale!=witness.source.Scale||source.SelectedProposal!=witness.source.SelectedProposal)
            {_continuitySourceWitnesses.Remove(id);yield break;}
            var rectangle=witness.rectangle;float lower=rectangle.width*rectangle.height/(witness.view.width*witness.view.height*Mathf.Max(1e-6f,_plan.Settings[HiddenObjectSetting.MaxThickEmptyRectFraction]))-1;
            if(lower<=_continuity.Report.MaximumDeficit+1e-5f)yield break;
            float width=0,height=0;
            for(int proposal=0;proposal<_proposals[id].Length;proposal++)
            {
                if(!_continuityProposalBounds.TryGetValue((id,proposal),out var bounds))
                    _continuityProposalBounds[(id,proposal)]=bounds=HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(_plan.Items[_inventory[id]],Vector2.zero,_proposals[id][proposal].Rotation,source.Scale));
                width=Mathf.Max(width,bounds.width);height=Mathf.Max(height,bounds.height);
            }
            var hit=_plan.Items[source.ItemIndex].HitShape;var report=_continuity.Report;
            float halo=(hit.Step.x+hit.Step.y)*source.Scale+2*Mathf.Max(report.QuantizationLogicalPixels.x,report.QuantizationLogicalPixels.y)/_plan.Viewport.LogicalPixelsPerWorld;
            width+=2*(halo+HiddenObjectGeometry.EPSILON);height+=2*(halo+HiddenObjectGeometry.EPSILON);
            float gapX=Mathf.Max(target.xMin-rectangle.xMax,rectangle.xMin-target.xMax),gapY=Mathf.Max(target.yMin-rectangle.yMax,rectangle.yMin-target.yMax);
            // Every admitted finalist has sampled alpha or conservative bounds at
            // the current target. No single frozen footprint can touch both distant rects.
            // A second member may refill the source, so this only ranks donors;
            // it never removes a donor or excludes its possible joint replay.
            if(gapX<=width&&gapY<=height)yield break;
            if(_continuitySourceEmptyEpoch!=epoch){_continuitySourceEmptyCache.Clear();_continuitySourceEmptyEpoch=epoch;}
            var key=(id,rectangle,witness.view);bool known=_continuitySourceEmptyCache.TryGetValue(key,out bool empty);long start=_continuity.Work;
            // Re-read the current epoch's exact counts. A historical rejection is
            // never a certificate after another item's commit without this query.
            if(!known){foreach(var step in _continuity.EmptyWithout(id,rectangle,v=>empty=v))yield return step;_continuitySourceEmptyCache[key]=empty;}
            if(!empty)yield break;
            _continuitySourceRisks.Add(new ContinuitySourceRisk{donor=id,epoch=epoch,pass=pass,slot=slot,rectangle=new[]{rectangle.x,rectangle.y,rectangle.width,rectangle.height},target=new[]{target.x,target.y,target.width,target.height},lowerBound=lower,beforeMaximum=report.MaximumDeficit,width=width,height=height,visits=_continuity.Work-start});complete(true);
        }
        #endregion
    }
}
