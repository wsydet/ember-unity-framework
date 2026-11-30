using System;
using System.Text;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    public sealed class HiddenObjectDefaultEffectRecipe : HiddenObjectItemEffectRecipe
    {
        #region 内部参数
        private readonly HiddenObjectItemEffectSettings _settings;
        private readonly HiddenObjectEffectLimits _limits;
        private readonly string _hash;
        public override string Id => IsIdentity?"builtin.identity":"builtin.default";
        public override int Revision => 3;
        public override string EnvelopeCertificate => IsIdentity?"identity.v1":"default.uniform-pin.v1";
        public override string ContentHash => _hash;
        public override HiddenObjectEffectLimits Limits => _limits;
        public override bool IsIdentity => !_settings.Enabled;
        public override float CorrectDuration => !IsIdentity&&_settings.On(HiddenObjectEffectSetting.CorrectEnabled)?_settings[HiddenObjectEffectSetting.CorrectSeconds]:0;
        public override float WrongDuration => !IsIdentity&&_settings.On(HiddenObjectEffectSetting.WrongEnabled)?_settings[HiddenObjectEffectSetting.WrongSeconds]:0;
        #endregion
        #region 外部方法
        public HiddenObjectDefaultEffectRecipe(HiddenObjectItemEffectSettings settings)
        {
            settings.Validate();_settings=settings.Copy();
            float move=0,angle=0,press=1;
            if(settings.Enabled)
            {
                if(settings.On(HiddenObjectEffectSetting.DragEnabled)){move=settings[HiddenObjectEffectSetting.MaxDragOffset];angle=settings[HiddenObjectEffectSetting.MaxDragAngle];}
                if(settings.On(HiddenObjectEffectSetting.WrongEnabled)){move=Mathf.Max(move,settings[HiddenObjectEffectSetting.WrongShake]);angle=Mathf.Max(angle,settings[HiddenObjectEffectSetting.WrongAngle]);}
                if(settings.On(HiddenObjectEffectSetting.PressEnabled))press=settings[HiddenObjectEffectSetting.PressScale];
            }
            _limits=new HiddenObjectEffectLimits(new HiddenObjectPoseLimits(move,angle,1,press),1,press);
            var b=new StringBuilder(Id).Append('|').Append(Revision);_settings.AppendCanonical(b);_hash=CryptographyUtils.GetMD5(b.ToString());
        }
        public override IHiddenObjectItemEffect Create(HiddenObjectEffectContext context) => new HiddenObjectDefaultItemEffect(context,_settings);
        #endregion
    }

    /// <summary>仅返回数值，不持有Transform/Session，不读全局时间或Random。</summary>
    public sealed class HiddenObjectDefaultItemEffect : IHiddenObjectItemEffect
    {
        #region 内部参数
        private readonly HiddenObjectEffectContext _context;
        private readonly HiddenObjectItemEffectSettings _settings;
        private HiddenObjectVisualPose _pose=HiddenObjectVisualPose.Identity;
        private HiddenObjectVisualPose _wrongStart=HiddenObjectVisualPose.Identity;
        private float _tailScale=1;
        private bool _disposed;
        private Vector2 _lastDirection=Vector2.right;
        #endregion
        #region 外部方法
        public HiddenObjectDefaultItemEffect(HiddenObjectEffectContext context,HiddenObjectItemEffectSettings settings)
        {_context=context;_settings=settings;}
        public void Reset(){_pose=_wrongStart=HiddenObjectVisualPose.Identity;_tailScale=1;_lastDirection=_context.ScrollMode==HiddenObjectScrollMode.Vertical?Vector2.down:Vector2.right;}
        public void Notify(in HiddenObjectEffectEvent e)
        {
            if(_disposed)return;
            if(e.Kind==HiddenObjectEffectEventKind.Correct)_tailScale=e.ScaleAtEvent;
            if(e.Kind==HiddenObjectEffectEventKind.Wrong)_wrongStart=new HiddenObjectVisualPose(_pose.WorldOffset,_pose.DeltaAngleDegrees,1,Color.white);
        }
        [NoGC] public HiddenObjectVisualPose Step(in HiddenObjectEffectFrame f)
        {
            if(_disposed||!_settings.Enabled)return HiddenObjectVisualPose.Identity;
            if(f.Paused)return _pose;
            float dt=Mathf.Clamp(f.DeltaTime,0,.05f);
            if(f.NormalizedCameraVelocity2D.sqrMagnitude>1e-8f)_lastDirection=f.NormalizedCameraVelocity2D.normalized;
            if(f.Phase==HiddenObjectEffectPhase.Pressed)
            {
                float t=Mathf.Clamp01(f.StateElapsed/_settings[HiddenObjectEffectSetting.PressSeconds]);
                float scale=_settings.On(HiddenObjectEffectSetting.PressEnabled)?Mathf.Lerp(1,Mathf.Min(f.MaxPressRatio,_settings[HiddenObjectEffectSetting.PressScale]),t):1;
                float bright=_settings.On(HiddenObjectEffectSetting.PressEnabled)?_settings[HiddenObjectEffectSetting.PressBrightness]*t:0;
                return _pose=new HiddenObjectVisualPose(Vector2.zero,0,scale,new Color(1+bright,1+bright,1+bright,1));
            }
            if(f.Phase==HiddenObjectEffectPhase.CorrectTail)
            {
                float t=_settings.On(HiddenObjectEffectSetting.CorrectEnabled)?Mathf.Clamp01(f.StateElapsed/_settings[HiddenObjectEffectSetting.CorrectSeconds]):1;
                return _pose=new HiddenObjectVisualPose(Vector2.zero,0,Mathf.Lerp(_tailScale,1,t),new Color(1,1,1,1-t));
            }
            if(f.Phase==HiddenObjectEffectPhase.Wrong && _settings.On(HiddenObjectEffectSetting.WrongEnabled))
            {
                float t=Mathf.Clamp01(f.StateElapsed/_settings[HiddenObjectEffectSetting.WrongSeconds]);float decay=1-t;
                float wave=Mathf.Sin(t*Mathf.PI*4)*decay;
                var target=new HiddenObjectVisualPose((_context.ScrollMode==HiddenObjectScrollMode.Both?_lastDirection:_context.AxisDirectionWorld)*(wave*_settings[HiddenObjectEffectSetting.WrongShake]),wave*_settings[HiddenObjectEffectSetting.WrongAngle],1,
                    Color.Lerp(Color.white,new Color(1,.12f,.12f),_settings[HiddenObjectEffectSetting.WrongStrength]*decay));
                return _pose=HiddenObjectVisualPose.Lerp(_wrongStart,target,Mathf.Clamp01(f.StateElapsed/.035f));
            }
            var velocity=_settings.On(HiddenObjectEffectSetting.DragEnabled)?f.NormalizedCameraVelocity2D:Vector2.zero;
            float speed=_context.ScrollMode==HiddenObjectScrollMode.Both?Vector2.Dot(velocity,new Vector2(.70710678f,-.70710678f)):f.NormalizedCameraSpeed;
            float response=_context.MotionMultiplier*(.85f+.15f*_context.Phase);
            var drag=new HiddenObjectVisualPose(-velocity*_settings[HiddenObjectEffectSetting.MaxDragOffset]*response,-speed*_settings[HiddenObjectEffectSetting.MaxDragAngle]*response,1,Color.white);
            // Pressed matrices are captured by the host; release interpolation also belongs to the host.
            if(_pose.UniformScaleRatio!=1)_pose=HiddenObjectVisualPose.Identity;
            float tau=velocity.sqrMagnitude>.000001f?_settings[HiddenObjectEffectSetting.FollowTau]:_settings[HiddenObjectEffectSetting.ReturnTau];
            _pose=HiddenObjectVisualPose.Lerp(_pose,drag,1-Mathf.Exp(-dt/tau));
            if(velocity==Vector2.zero&&_pose.WorldOffset.magnitude<.001f&&Mathf.Abs(_pose.DeltaAngleDegrees)<.05f&&Mathf.Abs(_pose.UniformScaleRatio-1)<.001f)_pose=HiddenObjectVisualPose.Identity;
            return _pose;
        }
        public void Dispose(){_disposed=true;Reset();}
        #endregion
    }
}
