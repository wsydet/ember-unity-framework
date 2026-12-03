using System;
using UnityEngine;

namespace Game.HiddenObject
{
    public enum HiddenObjectScrollMode { Horizontal=0,Vertical=1,Both=2 }

    /// <summary>有限地图与可见窗口的纯world坐标合同；不旋转地图或物品的Z角。</summary>
    public readonly struct HiddenObjectScrollFrame
    {
        #region 内部参数
        public HiddenObjectScrollMode Mode {get;}
        public Rect Region {get;}
        public Vector2 VisibleWorldSize {get;}
        public Vector2 ActiveAxes=>Mode==HiddenObjectScrollMode.Horizontal?Vector2.right:Mode==HiddenObjectScrollMode.Vertical?Vector2.up:Vector2.one;
        public Vector2 AxisDirectionWorld=>Mode==HiddenObjectScrollMode.Both?Vector2.zero:Mode==HiddenObjectScrollMode.Vertical?Vector2.down:Vector2.right;
        public Rect CenterBounds {get;}
        public Vector2 InitialCenter=>new(Mode==HiddenObjectScrollMode.Vertical?Region.center.x:CenterBounds.xMin,Mode==HiddenObjectScrollMode.Horizontal?Region.center.y:CenterBounds.yMax);
        public float VisibleSpanS=>Mode==HiddenObjectScrollMode.Both?throw new InvalidOperationException("Both没有唯一主轴，请使用VisibleWorldSize"):Mode==HiddenObjectScrollMode.Vertical?VisibleWorldSize.y:VisibleWorldSize.x;
        public float MapSpanS=>Mode==HiddenObjectScrollMode.Both?throw new InvalidOperationException("Both没有唯一主轴，请使用Region.size"):Mode==HiddenObjectScrollMode.Vertical?Region.height:Region.width;
        #endregion
        #region 外部方法
        public HiddenObjectScrollFrame(HiddenObjectScrollMode mode,Rect region,Vector2 visibleWorldSize)
        {
            if((int)mode<0||(int)mode>2||!HiddenObjectWindowGeometry.Finite(region)||region.width<=0||region.height<=0
                ||!float.IsFinite(visibleWorldSize.x)||!float.IsFinite(visibleWorldSize.y)||visibleWorldSize.x<=0||visibleWorldSize.y<=0)
                throw new HiddenObjectDiagnostic("ScrollFrameInvalid","?","scroll/frame","需要有限正地图、窗口与有效模式");
            if(mode==HiddenObjectScrollMode.Horizontal&&visibleWorldSize.y+1e-5f<region.height||mode==HiddenObjectScrollMode.Vertical&&visibleWorldSize.x+1e-5f<region.width)
                throw new HiddenObjectDiagnostic("ViewportUnreachable","?","scroll/crossFit","单轴窗口须覆盖完整地图横截，不能留下不可滚到的侧条");
            Mode=mode;Region=region;VisibleWorldSize=visibleWorldSize;
            float minX=region.center.x,maxX=minX,minY=region.center.y,maxY=minY;
            if(mode!=HiddenObjectScrollMode.Vertical&&region.width>visibleWorldSize.x){minX=region.xMin+visibleWorldSize.x*.5f;maxX=region.xMax-visibleWorldSize.x*.5f;}
            if(mode!=HiddenObjectScrollMode.Horizontal&&region.height>visibleWorldSize.y){minY=region.yMin+visibleWorldSize.y*.5f;maxY=region.yMax-visibleWorldSize.y*.5f;}
            CenterBounds=Rect.MinMaxRect(minX,minY,maxX,maxY);
        }
        public Vector2 Clamp(Vector2 center)=>new(Mathf.Clamp(center.x,CenterBounds.xMin,CenterBounds.xMax),Mathf.Clamp(center.y,CenterBounds.yMin,CenterBounds.yMax));
        public Rect View(Vector2 center)=>new(Clamp(center)-VisibleWorldSize*.5f,VisibleWorldSize);
        public Vector2 SearchPosition(Vector2 world)=>Mode==HiddenObjectScrollMode.Vertical?new(Region.yMax-world.y,world.x-Region.xMin):new(world.x-Region.xMin,Region.yMax-world.y);
        public Vector2 FromSearch(Vector2 search)=>Mode==HiddenObjectScrollMode.Vertical?new(Region.xMin+search.y,Region.yMax-search.x):new(Region.xMin+search.x,Region.yMax-search.y);
        public bool TryNearestCenter(Rect footprint,Vector2 current,out Vector2 center)
        {
            if(!HiddenObjectWindowGeometry.Finite(footprint)||footprint.width<0||footprint.height<0||!float.IsFinite(current.x)||!float.IsFinite(current.y)){center=default;return false;}
            if(footprint.xMin<Region.xMin-1e-5f||footprint.yMin<Region.yMin-1e-5f||footprint.xMax>Region.xMax+1e-5f||footprint.yMax>Region.yMax+1e-5f){center=default;return false;}
            float minX=Mathf.Max(CenterBounds.xMin,footprint.xMax-VisibleWorldSize.x*.5f),maxX=Mathf.Min(CenterBounds.xMax,footprint.xMin+VisibleWorldSize.x*.5f);
            float minY=Mathf.Max(CenterBounds.yMin,footprint.yMax-VisibleWorldSize.y*.5f),maxY=Mathf.Min(CenterBounds.yMax,footprint.yMin+VisibleWorldSize.y*.5f);
            if(minX>maxX+1e-5f||minY>maxY+1e-5f){center=default;return false;}
            center=new Vector2(Mathf.Clamp(current.x,minX,Mathf.Max(minX,maxX)),Mathf.Clamp(current.y,minY,Mathf.Max(minY,maxY)));return true;
        }
        /// <summary>Hint/重排/恢复跳变须由调用方排除。Both用等向跨度，保持实际world速度方向及模长≤1。</summary>
        public Vector2 NormalizeEffectVelocity(Vector2 actualWorldVelocity)
        {
            float span=Mode==HiddenObjectScrollMode.Horizontal?VisibleWorldSize.x:Mode==HiddenObjectScrollMode.Vertical?VisibleWorldSize.y:Mathf.Min(VisibleWorldSize.x,VisibleWorldSize.y);
            return Vector2.ClampMagnitude(Vector2.Scale(actualWorldVelocity,ActiveAxes)/span,1.5f)/1.5f;
        }
        public float LegacyNormalizedSpeed(Vector2 normalized)=>Mode==HiddenObjectScrollMode.Vertical?-normalized.y:normalized.x;
        #endregion
    }
}
