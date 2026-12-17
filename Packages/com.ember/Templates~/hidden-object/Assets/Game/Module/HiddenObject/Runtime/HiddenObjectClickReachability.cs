using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    public sealed partial class HiddenObjectPlan
    {
        private readonly Dictionary<string,float> _originalCore=new();
        internal long AssistWork {get;private set;}
        internal long GeometryOwnedBytes {get;private set;}
        public long HitDataBytes {get;private set;}
        internal long ProofUpper(IReadOnlyList<HiddenObjectSpawn> spawns)
        {
            if(AssistWork==0)return 0;
            long upper=64L*spawns.Count;
            foreach(var s in spawns)
            {
                var item=Items[s.ItemIndex];
                if(item.HasAssist&&item.EffectiveCoreSide>item.HitShape.CoreSide&&
                    ClickLimits.Evaluate(LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy,
                        ClickWorldSizes[item.Id].side,_originalCore[item.Id],Viewport)!=null)
                    upper+=16L*spawns.Count+Tasks.Count;
            }
            return upper;
        }

        internal static bool FitsHitBudget(long bytes)=>bytes>=0&&bytes<=32L*1024*1024;

        private void VerifySourceItems(HiddenObjectLevel source)
        {
            if(Items==null)return;
            foreach(var frozen in Items)
            {
                var current=source.Catalog?.Items.FirstOrDefault(x=>x!=null&&x.Id==frozen.Id);
                Require(current!=null&&current.Sprite==frozen.Sprite&&current.Sprite!=null&&
                    current.ResourceSignature==frozen.ResourceSignature&&current.GeometryToken==frozen.GeometryToken&&
                    current.AssistSeal==frozen.AssistSeal&&current.VerifyAssist()&&
                    (!current.HasAssist||current.VerifyGeometry())&&(ResourceValidator==null||ResourceValidator(current)),
                    "ClickSourceChanged","item/"+frozen.Id,"原始资源或辅助配置已变化，请重新认证并生成");
            }
        }

        private static Rect MotionBox(HiddenObjectSpawn s,Rect local)
        {
            var basis=HiddenObjectMotionEnvelope.Base(s.Position,s.Rotation,s.Scale);
            Vector2 center=basis.MultiplyPoint3x4(local.center);
            var extent=new Vector2(Mathf.Abs(basis.m00)*local.width+Mathf.Abs(basis.m01)*local.height,
                Mathf.Abs(basis.m10)*local.width+Mathf.Abs(basis.m11)*local.height)*.5f+
                Vector2.one*(s.MotionPadding+HiddenObjectGeometry.EPSILON);
            return new Rect(center-extent,extent*2);
        }

        private static bool Within(Rect a,Rect b)=>a.xMin>=b.xMin-1e-5f&&a.yMin>=b.yMin-1e-5f&&
            a.xMax<=b.xMax+1e-5f&&a.yMax<=b.yMax+1e-5f;

        // 不参与视觉指标，只在实际窗口下原核不足时证明整块有效核。
        internal IEnumerable<bool> ProveClicks(HiddenObjectViewportSpec view,HiddenObjectLayoutLedger ledger)
        {
            if(AssistWork==0)yield break;
            var frame=view.Frame(Region);
            var initial=frame.View(frame.InitialCenter);
            for(int i=0;i<Spawns.Count;i++)
            {
                ledger?.Visit(64,"final/click-core");
                yield return false;
                var s=Spawns[i];
                var item=Items[s.ItemIndex];
                if(!item.HasAssist||item.EffectiveCoreSide<=item.HitShape.CoreSide)continue;
                var failure=ClickLimits.Evaluate(LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy,
                    ClickWorldSizes[item.Id].side,_originalCore[item.Id],view);
                if(failure==null)continue;
                ledger?.Visit(Tasks.Count,"final/click-tasks");
                var extent=Vector2.one*item.EffectiveCoreSide;
                var box=MotionBox(s,new Rect(item.EffectiveCore-extent*.5f,extent));
                var safety=SafetyBounds[i];
                var low=Vector2.Min(safety.min,box.min);
                var combined=new Rect(low,Vector2.Max(safety.max,box.max)-low);
                string field=$"item/{item.Id}/instance/{s.InstanceId}";
                if(!frame.TryNearestCenter(combined,frame.InitialCenter,out _)||
                    Within(safety,initial)&&!Within(box,initial)&&Tasks.Select((task,t)=>(task,t)).Any(p=>
                        (Mode==HiddenObjectQueueMode.Grouped?p.task.Group==0:p.t<Slots)&&p.task.MatchesItem(s.ItemIndex)))
                    Require(false,"AssistUnreachable",field,$"窗口={view} 运动核={box} 包络={safety} 原核不足={failure}");
                for(int j=0;j<Spawns.Count;j++)
                {
                    if(i==j)continue;
                    ledger?.Visit(16,"final/click-pair");
                    var other=Spawns[j];
                    var obstacle=SafetyBounds[j];
                    if(!box.Overlaps(obstacle))
                    {
                        var candidate=Items[other.ItemIndex];
                        if(other.InstanceId>s.InstanceId&&candidate.HasAssist)obstacle=MotionBox(other,candidate.AssistBounds);
                    }
                    if(box.Overlaps(obstacle))
                    {
                        var min=Vector2.Max(box.min,obstacle.min);
                        var overlap=new Rect(min,Vector2.Min(box.max,obstacle.max)-min);
                        Require(false,"AssistOccluded",field,$"被 {Items[other.ItemIndex].Id} instance={other.InstanceId} 遮挡，窗口={view} 重叠={overlap} 原核不足={failure}");
                    }
                    if((j&31)==31)yield return false;
                }
            }
        }
    }
}
