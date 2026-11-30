using System;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    /// <summary>正uniform刚体表现；位移始终使用地图world单位。</summary>
    public readonly struct HiddenObjectVisualPose
    {
        #region 内部参数
        public readonly Vector2 WorldOffset;
        public readonly float DeltaAngleDegrees, UniformScaleRatio;
        public readonly Color Tint;
        public static HiddenObjectVisualPose Identity => new(Vector2.zero, 0, 1, Color.white);
        public bool Finite => float.IsFinite(WorldOffset.x) && float.IsFinite(WorldOffset.y) && float.IsFinite(DeltaAngleDegrees)
            && float.IsFinite(UniformScaleRatio) && UniformScaleRatio > 0 && float.IsFinite(Tint.r) && float.IsFinite(Tint.g)
            && float.IsFinite(Tint.b) && float.IsFinite(Tint.a);
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public HiddenObjectVisualPose(Vector2 worldOffset, float angle, float scale, Color tint)
        { WorldOffset = worldOffset; DeltaAngleDegrees = angle; UniformScaleRatio = scale; Tint = tint; }
        [NoGC] public static HiddenObjectVisualPose Lerp(in HiddenObjectVisualPose a, in HiddenObjectVisualPose b, float t)
            => new(Vector2.Lerp(a.WorldOffset,b.WorldOffset,t),Mathf.Lerp(a.DeltaAngleDegrees,b.DeltaAngleDegrees,t),Mathf.Lerp(a.UniformScaleRatio,b.UniformScaleRatio,t),Color.Lerp(a.Tint,b.Tint,t));
        #endregion
    }

    public readonly struct HiddenObjectPoseLimits
    {
        #region 内部参数
        public readonly float TranslationMax, RotationMax, ScaleMin, ScaleMax;
        public static HiddenObjectPoseLimits Identity => new(0,0,1,1);
        public bool Valid => float.IsFinite(TranslationMax) && TranslationMax >= 0 && TranslationMax <= 2
            && float.IsFinite(RotationMax) && RotationMax >= 0 && RotationMax <= 180
            && float.IsFinite(ScaleMin) && float.IsFinite(ScaleMax) && ScaleMin > 0 && ScaleMin <= 1 && ScaleMax >= 1 && ScaleMax <= 3;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public HiddenObjectPoseLimits(float translation, float rotation, float scaleMin=1, float scaleMax=1)
        { TranslationMax=translation;RotationMax=rotation;ScaleMin=scaleMin;ScaleMax=scaleMax; }
        [NoGC] public bool Contains(in HiddenObjectVisualPose pose, bool tail=false)
            => pose.Finite && pose.WorldOffset.magnitude <= TranslationMax+1e-5f && Mathf.Abs(pose.DeltaAngleDegrees) <= RotationMax+1e-4f
                && pose.UniformScaleRatio >= ScaleMin-1e-5f && pose.UniformScaleRatio <= ScaleMax+1e-5f
                && pose.Tint.a >= 0 && pose.Tint.a <= 1 && (tail || Mathf.Abs(pose.Tint.a-1) <= 1e-5f);
        #endregion
    }

    /// <summary>TailExtra相对于捕获的完整world矩阵；Press倍率相对于M_down。</summary>
    public readonly struct HiddenObjectEffectLimits
    {
        #region 内部参数
        public readonly HiddenObjectPoseLimits Capture, TailExtra;
        public readonly float PressScaleMin, PressScaleMax;
        public bool Valid => Capture.Valid && TailExtra.Valid && float.IsFinite(PressScaleMin) && float.IsFinite(PressScaleMax)
            && PressScaleMin > 0 && PressScaleMin <= 1 && PressScaleMax >= 1 && PressScaleMax <= 1.5f;
        public static HiddenObjectEffectLimits Identity => new(HiddenObjectPoseLimits.Identity,1,1);
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public HiddenObjectEffectLimits(HiddenObjectPoseLimits capture, float pressMin, float pressMax, HiddenObjectPoseLimits? tailExtra=null)
        { Capture=capture;PressScaleMin=pressMin;PressScaleMax=pressMax;TailExtra=tailExtra??HiddenObjectPoseLimits.Identity; }
        #endregion
    }

    public static class HiddenObjectMotionEnvelope
    {
        #region 外部方法
        [NoGC] public static Matrix4x4 Base(Vector2 position,float angle,float scale)
            => Matrix4x4.TRS(new Vector3(position.x,position.y,0),Quaternion.Euler(0,0,angle),Vector3.one*scale);
        [NoGC] public static Matrix4x4 Compose(in Matrix4x4 basis, Vector2 localPivot, in HiddenObjectVisualPose pose)
        {
            Vector3 q=basis.MultiplyPoint3x4(localPivot);
            return Matrix4x4.Translate(new Vector3(pose.WorldOffset.x,pose.WorldOffset.y,0)+q)
                * Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(0,0,pose.DeltaAngleDegrees),Vector3.one*pose.UniformScaleRatio)
                * Matrix4x4.Translate(-q)*basis;
        }
        [NoGC] public static Matrix4x4 Press(in Matrix4x4 capturedWorld,Vector2 worldPin,float ratio)
            => Matrix4x4.Translate(worldPin)*Matrix4x4.Scale(Vector3.one*ratio)*Matrix4x4.Translate(-worldPin)*capturedWorld;
        [NoGC] public static void ApplyLocal(Transform visualRoot,in Matrix4x4 basis,in Matrix4x4 currentWorld)
        {
            Matrix4x4 local=basis.inverse*currentWorld;
            visualRoot.localPosition=new Vector3(local.m03,local.m13,0);
            visualRoot.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(local.m10,local.m00)*Mathf.Rad2Deg);
            float scale=new Vector2(local.m00,local.m10).magnitude;
            visualRoot.localScale=Vector3.one*scale;
        }
        [NoGC] public static bool Contains(HiddenObjectHitShape shape,in Matrix4x4 inverseWorld,Vector2 worldPoint)
            => shape!=null && shape.Contains(inverseWorld.MultiplyPoint3x4(worldPoint));
        [NoGC] public static Vector2 Pivot(HiddenObjectItem item)
        {
            Vector2 min=new(float.MaxValue,float.MaxValue),max=new(float.MinValue,float.MinValue);
            for(int c=0;c<item.Contours.Count;c++)for(int v=0;v<item.Contours[c].Points.Count;v++)
            { var p=item.Contours[c].Points[v];min=Vector2.Min(min,p);max=Vector2.Max(max,p); }
            return (min+max)*.5f;
        }
        [NoGC] public static float Radius(HiddenObjectItem item,Vector2 pivot,float baseScale)
        {
            float radius=0;for(int c=0;c<item.Contours.Count;c++)for(int v=0;v<item.Contours[c].Points.Count;v++)
                radius=Mathf.Max(radius,(item.Contours[c].Points[v]-pivot).magnitude*baseScale);
            return radius;
        }
        [NoGC] public static float RegularDisplacement(float worldRadius,in HiddenObjectPoseLimits limits)
            => limits.TranslationMax+worldRadius*(Mathf.Max(Mathf.Abs(limits.ScaleMin-1),Mathf.Abs(limits.ScaleMax-1))
                +2*limits.ScaleMax*Mathf.Sin(Mathf.Min(limits.RotationMax,180)*Mathf.Deg2Rad*.5f));
        [NoGC] public static float CoreDenominator(float baseAngle,float deltaMax)
        {
            float lo=baseAngle-deltaMax,hi=baseAngle+deltaMax;
            if(Mathf.Ceil((lo-45)/90)<=Mathf.Floor((hi-45)/90))return Mathf.Sqrt(2);
            float Den(float a)=>Mathf.Abs(Mathf.Cos(a*Mathf.Deg2Rad))+Mathf.Abs(Mathf.Sin(a*Mathf.Deg2Rad));
            return Mathf.Max(Den(lo),Den(hi));
        }
        [NoGC] public static float Padding(float worldRadius,in HiddenObjectEffectLimits limits)
        {
            float captured=RegularDisplacement(worldRadius,limits.Capture);
            float press=captured+Mathf.Max(Mathf.Abs(limits.PressScaleMin-1),Mathf.Abs(limits.PressScaleMax-1))*limits.Capture.ScaleMax*2*worldRadius;
            // TailExtra is additional to captured/pinned geometry, so its radius includes both capture and press ratios.
            float tail=press+RegularDisplacement(2*worldRadius*limits.Capture.ScaleMax*limits.PressScaleMax,limits.TailExtra);
            return Mathf.Max(captured,Mathf.Max(press,tail))+((captured>0||press>0||tail>0)?1e-4f:0);
        }
        /// <summary>2D正uniform算子范数，不依赖物品base角或重复计算base scale。</summary>
        [NoGC] public static float OperatorNorm(float ratio,float angle)
            => Mathf.Sqrt((ratio-1)*(ratio-1)+4*ratio*Mathf.Pow(Mathf.Sin(angle*Mathf.Deg2Rad*.5f),2));
        /// <summary>仅内置sealed状态机使用；所有应用矩阵同时验证中心漂移和绝对倍率不变量。</summary>
        [NoGC] public static float PaddingForRecipe(float worldRadius,HiddenObjectItemEffectRecipe recipe)
        {
            if(recipe.IsIdentity)return 0;
            if(recipe is HiddenObjectDefaultEffectRecipe)
            {
                var limits=recipe.Limits;float scale=limits.PressScaleMax;
                return limits.Capture.TranslationMax+worldRadius*(OperatorNorm(scale,limits.Capture.RotationMax)+(scale-1))+1e-4f;
            }
            return Padding(worldRadius,recipe.Limits);
        }
        #endregion
    }
}
