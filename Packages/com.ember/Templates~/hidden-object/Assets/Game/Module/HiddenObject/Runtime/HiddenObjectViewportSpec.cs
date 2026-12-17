using System;
using System.Text;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    [Serializable]
    public sealed class HiddenObjectViewportSettings
    {
        #region 编辑器面板参数
        [SerializeField] private float _referenceAspect=1050f/470;
        [SerializeField] private Vector2 _logicalPlayableSize=new(525,235);
        [SerializeField] private float _visibleHeightFraction=1;
        [SerializeField] private string _source="author.reference.1050x470.v1";
        [SerializeField] private float _fixedWorldHeight=6.875f;
        #endregion
        #region 外部方法
        public void Configure(float aspect,Vector2 logical,float heightFraction,string source)
        {_referenceAspect=aspect;_logicalPlayableSize=logical;_visibleHeightFraction=heightFraction;_source=source;}
        public void ConfigureFixedWorldHeight(float height)=>_fixedWorldHeight=height;
        public HiddenObjectViewportSpec Freeze(Rect region)=>Freeze(region,HiddenObjectScrollMode.Horizontal);
        public HiddenObjectViewportSpec Freeze(Rect region,HiddenObjectScrollMode mode)
        {
            if(mode!=HiddenObjectScrollMode.Both&&(!float.IsFinite(_visibleHeightFraction)||Mathf.Abs(_visibleHeightFraction-1)>1e-5f))
                throw new HiddenObjectDiagnostic("ViewportUnreachable","?","viewport/crossFit","H/V须完整覆盖地图横截；请显式修正旧高度比例");
            float height=mode==HiddenObjectScrollMode.Both?_fixedWorldHeight:mode==HiddenObjectScrollMode.Vertical?region.width/_referenceAspect:region.height;
            return new(_referenceAspect,_logicalPlayableSize,height,_source,2,mode);
        }
        #endregion
    }
    /// <summary>明确的可玩区规格；PNG输出像素数不参与生成。</summary>
    public sealed class HiddenObjectViewportSpec
    {
        #region 内部参数
        public float ReferenceAspect {get;}
        public Vector2 LogicalPlayableSize {get;}
        public float VisibleWorldHeight {get;}
        public float VisibleWorldWidth=>VisibleWorldHeight*ReferenceAspect;
        public float LogicalPixelsPerWorld=>LogicalPlayableSize.y/VisibleWorldHeight;
        public string Source {get;}
        public int Version {get;}
        public HiddenObjectScrollMode Mode {get;}
        public float SafePixelHeight {get;}
        public float ActualPixelHeight {get;}
        public float ActualPixelsPerWorld=>ActualPixelHeight/VisibleWorldHeight;
        public Vector2 VisibleWorldSize=>new(VisibleWorldWidth,VisibleWorldHeight);
        public HiddenObjectScrollFrame Frame(Rect region)=>new(Mode,region,VisibleWorldSize);
        #endregion
        #region 外部方法
        public HiddenObjectViewportSpec(float aspect,Vector2 logical,float worldHeight,string source,int version=1,HiddenObjectScrollMode mode=HiddenObjectScrollMode.Horizontal,float actualPixelHeight=0,float safePixelHeight=0)
        {
            if(!float.IsFinite(aspect)||aspect<=0||aspect>20||!float.IsFinite(logical.x)||!float.IsFinite(logical.y)||logical.x<=0||logical.y<=0||!float.IsFinite(worldHeight)||worldHeight<=0||string.IsNullOrWhiteSpace(source)||version<1||Mathf.Abs(logical.x/logical.y-aspect)>.002f)
                throw new HiddenObjectDiagnostic("ViewportSpecInvalid","?","viewport","可玩区比例/逻辑尺寸/world高度/来源须一致且有限正值");
            if((int)mode<0||(int)mode>2)throw new HiddenObjectDiagnostic("ScrollModeInvalid","?","viewport/mode","请选择H/V/Both");
            if(!float.IsFinite(actualPixelHeight)||actualPixelHeight<0||!float.IsFinite(safePixelHeight)||safePixelHeight<0)
                throw new HiddenObjectDiagnostic("ViewportSpecInvalid","?","viewport/pixels","实际高度须有限且非负");
            SafePixelHeight=safePixelHeight;
            ReferenceAspect=aspect;LogicalPlayableSize=logical;VisibleWorldHeight=worldHeight;Source=source;Version=version;Mode=mode;ActualPixelHeight=actualPixelHeight;
        }
        [HasGC] public static HiddenObjectViewportSpec FromScreenRect(Rect playable,float safeHeight,float worldHeight,string source)
        {float factor=360/Mathf.Max(1,safeHeight);return new HiddenObjectViewportSpec(playable.width/playable.height,playable.size*factor,worldHeight,source,actualPixelHeight:playable.height,safePixelHeight:safeHeight);}
        [HasGC] public static HiddenObjectViewportSpec FromScreenRect(Rect playable,float safeHeight,Rect region,HiddenObjectScrollMode mode,float fixedWorldHeight,string source)
        {
            float aspect=playable.width/playable.height,height=mode==HiddenObjectScrollMode.Both?fixedWorldHeight:mode==HiddenObjectScrollMode.Vertical?region.width/aspect:region.height;
            return new(aspect,playable.size*(360/Mathf.Max(1,safeHeight)),height,source,2,mode,playable.height,safeHeight);
        }
        internal void AppendCanonical(StringBuilder builder)
        {builder.Append(Source).Append('|').Append(Version).Append('|').Append((int)Mode).Append('|');HiddenObjectGeometry.Append(builder,ReferenceAspect);HiddenObjectGeometry.Append(builder,LogicalPlayableSize);HiddenObjectGeometry.Append(builder,VisibleWorldHeight);}
        public override string ToString()=>Source+" / "+Mode+" / aspect="+ReferenceAspect+" / logical="+LogicalPlayableSize+" / worldH="+VisibleWorldHeight;
        #endregion
    }
}
