using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    public sealed class HiddenObjectClickResult
    {
        public string ItemId { get; }
        public HiddenObjectItem Draft { get; }
        public bool Success => Draft != null;
        public bool Changed { get; }
        public string Field { get; }
        public string Diagnostic { get; }

        internal HiddenObjectClickResult(string id, HiddenObjectItem draft, bool changed, string field, string diagnostic)
        {
            ItemId=id;
            Draft=draft;
            Changed=changed;
            Field=field;
            Diagnostic=diagnostic;
        }
    }

    /// <summary>主线程。只返回工作副本，调用方负责冲突检查、Undo 和保存。</summary>
    public static class HiddenObjectClickAuthoring
    {
        private static string Key(HiddenObjectAssistSettings settings)
        {
            var builder=new StringBuilder();
            settings.Copy().Append(builder);
            return builder.ToString();
        }

        private static bool Current(HiddenObjectItem item,float density) =>
            item.VerifyGeometry() && item.BakeMaxScale.Equals(item.Size*item.ScaleRange.y) &&
            item.BakeLogicalPixelsPerWorld>=density && HiddenObjectPlan.ResourceValidator(item);

        public static HiddenObjectClickResult TryBuildDraft(HiddenObjectItem item, HiddenObjectAssistSettings settings, float density=0)
        {
            string field="item";
            try
            {
                if(!HiddenObjectAuthoringWindow.Allowed) throw new InvalidOperationException("模板、模块或编辑器状态不允许制作");
                if(item==null) throw new ArgumentNullException(nameof(item));
                field="density";
                if(!float.IsFinite(density)||density<0) throw new ArgumentOutOfRangeException(nameof(density));
                field="sprite";
                if(!item.Sprite) throw new ArgumentException("缺少 Sprite");
                var draft=item.CreateBakeDraft();
                draft.ConfigureOrientation(item.Orientation);
                bool current=Current(item,density);
                if(!settings.Empty && (!string.IsNullOrEmpty(item.ResourceSignature)||!item.AssistData.Empty) &&
                    (!HiddenObjectPlan.ResourceValidator(item)||!item.AssistData.Empty&&item.AssistData.sprite!=item.Sprite))
                    throw new ArgumentException("AssistSourceChanged 请清除辅助，确认新图坐标后重新配置");
                field="assist";
                if(current && item.VerifyAssist() && Key(settings)==Key(item.AssistSettings))
                    return new(item.Id,draft,false,"","认证有效，未变化");
                if(!current)
                {
                    field="geometry";
                    draft.SetAssist(default,default);
                    HiddenObjectOutlineBaker.Bake(draft,item.GeometryCertified?Mathf.Max(density,item.BakeLogicalPixelsPerWorld):density);
                }
                field="assist";
                HiddenObjectAssistBaker.Build(draft,settings);
                if(!draft.VerifyGeometry()||!draft.VerifyAssist()) throw new InvalidOperationException("认证失败");
                return new(item.Id,draft,true,"","已重建草稿");
            }
            catch(Exception ex)
            {
                return new(item?.Id,null,false,(ex as HiddenObjectDiagnostic)?.Field??field,ex.Message);
            }
        }

        public static HiddenObjectClickResult ClearDraft(HiddenObjectItem item,float density=0) =>
            TryBuildDraft(item,default,density);

        public static IReadOnlyList<HiddenObjectClickResult> BuildBatch(
            IEnumerable<(HiddenObjectItem item, HiddenObjectAssistSettings settings)> requests,float density=0)
        {
            var results=new List<HiddenObjectClickResult>();
            foreach(var request in requests) results.Add(TryBuildDraft(request.item,request.settings,density));
            return results.AsReadOnly();
        }

        /// <summary>只提交派生数据和辅助设置。调用者须先核对源版本并登记 Undo。</summary>
        public static bool CommitDraft(HiddenObjectItem target,HiddenObjectClickResult result)
        {
            if(!HiddenObjectAuthoringWindow.Allowed) throw new InvalidOperationException("当前不可制作");
            if(target==null||result==null||!result.Success) throw new ArgumentException("请选择有效物品和成功草稿");
            var draft=result.Draft;
            RequireCurrent(draft);
            if(target.Id!=draft.Id||target.Sprite!=draft.Sprite||target.Size!=draft.Size||
                target.ScaleRange.y!=draft.ScaleRange.y)
                throw new ArgumentException("物品、图片或尺度变化，请重新制作");
            if(!result.Changed||target.GeometryToken==draft.GeometryToken&&target.AssistSeal==draft.AssistSeal&&
                target.VerifyGeometry()&&target.VerifyAssist()) return false;
            target.CommitBake(draft);
            return true;
        }

        private static void RequireCurrent(HiddenObjectItem item)
        {
            if(item==null||!item.Sprite||!Current(item,0)) throw new ArgumentException("原图、缩放或几何认证过期，请重建");
            if(!item.VerifyAssist()) throw new ArgumentException("辅助签名过期，请重建或清除");
        }

        /// <summary>单物品最坏姿态。布局遮挡与供给仍需生成验证。</summary>
        public static string Analyze(HiddenObjectItem item,HiddenObjectLevel level,HiddenObjectViewportSpec view=null)
        {
            RequireCurrent(item);
            bool adaptive=level.LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy;
            view??=adaptive?HiddenObjectWindowSnapshot.Resolve(level,null,
                new HiddenObjectWindowContext(new Vector2(Screen.width,Screen.height),Screen.safeArea,0,0)).Viewport(level.ScrollMode):level.Viewport;
            var settings=HiddenObjectEffectiveSettings.Resolve(level);
            var range=item.Orientation.Resolve(item.Rotation,settings[HiddenObjectSetting.Rotation],level.RotationDifficultyPolicy);
            float lo=Mathf.Max(item.ScaleRange.x,settings[HiddenObjectSetting.ScaleMin]);
            float hi=Mathf.Min(item.ScaleRange.y,settings[HiddenObjectSetting.ScaleMax]);
            if(item.ScaleRange.x==item.ScaleRange.y) lo=hi=item.ScaleRange.x;
            if(hi<lo) throw new ArgumentException("TransformRangeConflict 作者尺度与难度范围无交集");
            var effects=level.EffectOverrides;
            var limits=HiddenObjectEffects.Freeze(effects.Resolve(level.Catalog.Effects),
                effects.OverrideDefinition?effects.Definition:level.Catalog.EffectDefinition).Limits;
            float min=limits.Capture.ScaleMin*Mathf.Min(1,limits.PressScaleMin);
            float divisor=range.WorstCoreDenominator(limits.Capture.RotationMax);
            var bounds=item.HitShape.VisibleBounds;
            float World(float n)=>adaptive?n*item.Size*lo*min:n*(item.Size*lo)*min;
            float side=World(Mathf.Min(bounds.width,bounds.height));
            float original=World(item.HitShape.CoreSide)/divisor;
            float core=World(item.EffectiveCoreSide)/divisor;
            var c=level.ClickLimits;
            string required=adaptive?$"{c.adaptiveLogicalShort}/{c.adaptiveLogicalCore} dp360，{c.adaptiveActualShort}/{c.adaptiveActualCore} px":$"{c.fixedLogicalShort}/{c.fixedLogicalCore} dp360";
            string Values(float scale)=>$"{side*scale:G5}/{original*scale:G5}/{core*scale:G5}";
            return $"{level.Id}/{item.Id} {level.LayoutMode} {(level.UsesLegacyClickLimits?"旧版默认":"关卡覆盖")} 最坏角度范围 {range.EffectiveRange} 缩放下限 {lo*min:G5}\n"+
                $"可见短边/原核/有效核 {Values(1)} U，{Values(view.LogicalPixelsPerWorld)} dp360，"+
                (view.ActualPixelHeight>0?Values(view.ActualPixelsPerWorld)+" px":"实际像素未提供")+
                $"\n要求短边/有效核 {required}，{view}，Alpha {item.HitShape.ByteCount} B，辅助 {item.AssistBytes} B，裁切 {item.AssistClipped} 格\n"+
                (c.Evaluate(adaptive,side,core,view)??"单件达标，需另验布局");
        }

        public enum Cell : byte { Empty, Visible, Assist, Protected, Clipped }

        /// <summary>左下原点，含外扩边界。输出按行排列，只读快照。</summary>
        public static IReadOnlyList<Cell> GetPreview(HiddenObjectItem item,out RectInt area)
        {
            RequireCurrent(item);
            var hit=item.HitShape;
            var baker=HiddenObjectAssistBaker.Build(item.CreateBakeDraft(),item.AssistSettings);
            int b=baker==null?0:Math.Min(64,(Math.Min(hit.Width,hit.Height)+3)/4);
            area=new RectInt(-b,-b,hit.Width+2*b,hit.Height+2*b);
            var cells=new Cell[area.width*area.height];
            int index=0;
            for(int y=area.yMin;y<area.yMax;y++)
                for(int x=area.xMin;x<area.xMax;x++)
                {
                    var p=hit.Origin+Vector2.Scale(new Vector2(x+.5f,y+.5f),hit.Step);
                    var kind=item.ClassifyLocal(p);
                    cells[index++]=kind==HiddenObjectHitKind.Visible?Cell.Visible:
                        kind==HiddenObjectHitKind.Assist?Cell.Assist:
                        baker?.Protected(x,y)==true?Cell.Protected:baker?.Clipped(x,y)==true?Cell.Clipped:Cell.Empty;
                }
            return Array.AsReadOnly(cells);
        }
    }
}
