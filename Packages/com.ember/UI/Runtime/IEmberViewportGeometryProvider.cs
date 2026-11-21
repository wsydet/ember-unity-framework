using System;
using Ember.Basic;
using UnityEngine;

namespace Ember.UI
{
    public interface IEmberViewportGeometryProvider
    {
        EUIViewportGeometry Geometry { get; }
        event Action ViewportGeometryChanged;
        void SetViewportAspect(float aspect);
        void RefreshViewportGeometry();
    }

    /// <summary>根 Canvas 局部单位。S 为物理安全区，A 为旧规则应用结果，C 为内容交集。</summary>
    public readonly struct EUIViewportGeometry
    {
        public readonly Rect Full, Safe, Applied, Design, Content;
        public EUIViewportGeometry(Rect full, Rect safe, Rect applied, float aspect)
        {
            Full = full; Safe = Intersect(full, safe); Applied = Intersect(full, applied);
            Design = Contain(full, aspect); Content = Intersect(Applied, Design);
        }

        [NoGC]
        public static Rect Intersect(Rect a, Rect b)
        {
            float x = Mathf.Max(a.xMin, b.xMin), y = Mathf.Max(a.yMin, b.yMin);
            return Rect.MinMaxRect(x, y, Mathf.Max(x, Mathf.Min(a.xMax, b.xMax)), Mathf.Max(y, Mathf.Min(a.yMax, b.yMax)));
        }

        [NoGC]
        public static Rect Contain(Rect full, float aspect)
        {
            if (aspect <= 0 || float.IsNaN(aspect) || float.IsInfinity(aspect) || full.height <= 0) return full;
            var size = full.size;
            if (size.x / size.y > aspect) size.x = size.y * aspect; else size.y = size.x / aspect;
            return new Rect(full.center - size * .5f, size);
        }

        /// <summary>F\S 与 S\D 由同一矩形差集算法产生，无角落重叠。</summary>
        [NoGC]
        public static Rect OutsideBand(Rect outer, Rect inner, int index)
        {
            inner = Intersect(outer, inner);
            switch (index)
            {
                case 0: return new Rect(outer.xMin, outer.yMin, Mathf.Max(0, inner.xMin - outer.xMin), outer.height);
                case 1: return new Rect(inner.xMax, outer.yMin, Mathf.Max(0, outer.xMax - inner.xMax), outer.height);
                case 2: return new Rect(inner.xMin, outer.yMin, inner.width, Mathf.Max(0, inner.yMin - outer.yMin));
                default: return new Rect(inner.xMin, inner.yMax, inner.width, Mathf.Max(0, outer.yMax - inner.yMax));
            }
        }
    }
}
