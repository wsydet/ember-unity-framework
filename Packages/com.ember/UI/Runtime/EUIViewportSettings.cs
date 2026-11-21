using System;
using Ember.Basic;
using UnityEngine;

namespace Ember.UI
{
    public enum EUIViewportFillMode { Inherit = 0, Transparent, Solid, Image, Backdrop, Custom }
    public enum EUIViewportCoverage { Inherit = 0, AllowScene, RequireOpaque }
    public enum EUIViewportOwnership { Inherit = 0, TakeOver }
    public enum EUIViewportImageFit { Cover = 0, Contain, Stretch }

    /// <summary>一个字段的完整值；Inherit 与透明是不同终值。资源引用均为借入。</summary>
    [Serializable]
    public struct EUIViewportFill
    {
        public EUIViewportFillMode Mode;
        public Color Color;
        public Sprite Sprite;
        public Texture Texture;
        public string ImagePath;
        public EUIViewportImageFit Fit;
        public EUIBackdropSettings Backdrop;
        public string CustomId;
    }

    /// <summary>可按字段继承的序列化快照。schema 0 保持旧页面 opt-out。</summary>
    [Serializable]
    public struct EUIViewportSettings
    {
        public int Schema;
        public EUIViewportOwnership Ownership;
        public EUIViewportCoverage Coverage;
        public bool OverrideOpaqueColor;
        public Color OpaqueColor;
        public EUIViewportFill Fullscreen;
        public EUIViewportFill DeviceOutside;
        public EUIViewportFill AspectOutside;
        public bool OverrideAspect;
        public float DesignAspect;
        /// <summary>投影等专用宿主保留自身坐标，不把安全区/宽高比施加到世界投影根。</summary>
        public bool PreserveContentGeometry;

        [NoGC]
        public static EUIViewportSettings Scene() => new EUIViewportSettings
        {
            Schema = 1, Coverage = EUIViewportCoverage.AllowScene,
            Fullscreen = new EUIViewportFill { Mode = EUIViewportFillMode.Transparent },
        };

        [NoGC]
        public static EUIViewportSettings Opaque(Color color) => new EUIViewportSettings
        {
            Schema = 1, Coverage = EUIViewportCoverage.RequireOpaque,
            OverrideOpaqueColor = true, OpaqueColor = color,
            Fullscreen = new EUIViewportFill { Mode = EUIViewportFillMode.Solid, Color = color },
        };

        [NoGC]
        public static EUIViewportSettings Resolve(EUIViewportSettings project, EUIViewportSettings context,
            EUIViewportSettings page, EUIViewportSettings request)
        {
            var result = Scene();
            result.DeviceOutside.Mode = EUIViewportFillMode.Transparent;
            result.AspectOutside.Mode = EUIViewportFillMode.Transparent;
            result.OpaqueColor = Color.black;
            Merge(ref result, project); Merge(ref result, context); Merge(ref result, page); Merge(ref result, request);
            result.OpaqueColor.a = 1;
            // A resolved snapshot is self-contained and may be used as the next context.
            result.OverrideOpaqueColor = true;
            result.OverrideAspect = true;
            if (float.IsNaN(result.DesignAspect) || float.IsInfinity(result.DesignAspect) || result.DesignAspect < 0)
                result.DesignAspect = 0;
            return result;
        }

        private static void Merge(ref EUIViewportSettings target, EUIViewportSettings source)
        {
            if (source.Schema == 0) return;
            if (source.Ownership != EUIViewportOwnership.Inherit) target.Ownership = source.Ownership;
            if (source.Coverage != EUIViewportCoverage.Inherit) target.Coverage = source.Coverage;
            if (source.OverrideOpaqueColor) target.OpaqueColor = source.OpaqueColor;
            if (source.Fullscreen.Mode != EUIViewportFillMode.Inherit) target.Fullscreen = source.Fullscreen;
            if (source.DeviceOutside.Mode != EUIViewportFillMode.Inherit) target.DeviceOutside = source.DeviceOutside;
            if (source.AspectOutside.Mode != EUIViewportFillMode.Inherit) target.AspectOutside = source.AspectOutside;
            if (source.OverrideAspect) target.DesignAspect = source.DesignAspect;
        }
    }
}
