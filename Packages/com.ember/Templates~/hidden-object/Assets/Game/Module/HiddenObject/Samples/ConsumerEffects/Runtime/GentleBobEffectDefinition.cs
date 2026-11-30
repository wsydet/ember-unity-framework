using System;
using System.Globalization;
using UnityEngine;

namespace Game.HiddenObject.Samples
{
    /// <summary>消费模块样例：仅依赖公开效果合同，不修改模板核心，不自动装入正式Catalog。</summary>
    public sealed class GentleBobEffectDefinition:HiddenObjectItemEffectDefinition
    {
        #region 编辑器面板参数
        [SerializeField,Range(0,.08f)] private float _verticalAmplitude=.018f;
        [SerializeField,Range(.01f,.5f)] private float _responseSeconds=.09f;
        [SerializeField] private Color _wrongColor=new(1,.25f,.65f,1);
        #endregion
        #region 外部方法
        public override HiddenObjectItemEffectRecipe Freeze(HiddenObjectItemEffectSettings effectiveSettings)
        {
            effectiveSettings.Validate();
            if(!float.IsFinite(_verticalAmplitude)||_verticalAmplitude<0||_verticalAmplitude>.08f||!float.IsFinite(_responseSeconds)||_responseSeconds<=0||_responseSeconds>.5f
                ||!float.IsFinite(_wrongColor.r)||!float.IsFinite(_wrongColor.g)||!float.IsFinite(_wrongColor.b)||_wrongColor.a!=1)
                throw new InvalidOperationException("sample.gentle-bob参数非法：振幅0–.08 / 响应(0,.5] / 不透明有限颜色");
            if(!effectiveSettings.Enabled)return new HiddenObjectDefaultEffectRecipe(effectiveSettings);
            return new Recipe(_verticalAmplitude,_responseSeconds,_wrongColor,effectiveSettings);
        }
        #endregion
        #region 内部类型
        private sealed class Recipe:HiddenObjectItemEffectRecipe
        {
            private readonly float _amplitude,_response;private readonly Color _wrong;private readonly HiddenObjectItemEffectSettings _settings;
            public override string Id=>"sample.gentle-bob";
            public override int Revision=>2;
            public override string ContentHash {get;}
            public override HiddenObjectEffectLimits Limits {get;}
            public override float CorrectDuration=>_settings.On(HiddenObjectEffectSetting.CorrectEnabled)?_settings[HiddenObjectEffectSetting.CorrectSeconds]:0;
            public override float WrongDuration=>_settings.On(HiddenObjectEffectSetting.WrongEnabled)?_settings[HiddenObjectEffectSetting.WrongSeconds]:0;
            public Recipe(float amplitude,float response,Color wrong,HiddenObjectItemEffectSettings settings)
            {
                _amplitude=amplitude;_response=response;_wrong=wrong;_settings=settings.Copy();
                float press=settings.On(HiddenObjectEffectSetting.PressEnabled)?settings[HiddenObjectEffectSetting.PressScale]:1;
                Limits=new HiddenObjectEffectLimits(new HiddenObjectPoseLimits(settings.On(HiddenObjectEffectSetting.DragEnabled)?amplitude:0,0,1,press),1,press);
                ContentHash=Id+"|2|"+amplitude.ToString("R",CultureInfo.InvariantCulture)+"|"+response.ToString("R",CultureInfo.InvariantCulture)+"|"+JsonUtility.ToJson(wrong)+"|"+JsonUtility.ToJson(_settings);
            }
            public override IHiddenObjectItemEffect Create(HiddenObjectEffectContext context)=>new Driver(context,_settings,_amplitude,_response,_wrong);
        }
        private sealed class Driver:IHiddenObjectItemEffect
        {
            private readonly HiddenObjectEffectContext _context;private readonly HiddenObjectItemEffectSettings _settings;
            private readonly float _amplitude,_response;private readonly Color _wrong;private Vector2 _offset;private float _tailScale=1;private bool _disposed;
            public Driver(HiddenObjectEffectContext context,HiddenObjectItemEffectSettings settings,float amplitude,float response,Color wrong)
            {_context=context;_settings=settings;_amplitude=amplitude;_response=response;_wrong=wrong;}
            public void Reset(){_offset=Vector2.zero;_tailScale=1;}
            public void Notify(in HiddenObjectEffectEvent e){if(e.Kind==HiddenObjectEffectEventKind.Correct)_tailScale=e.ScaleAtEvent;}
            public HiddenObjectVisualPose Step(in HiddenObjectEffectFrame f)
            {
                if(_disposed)return HiddenObjectVisualPose.Identity;
                if(f.Phase==HiddenObjectEffectPhase.Pressed)
                {float t=Mathf.Clamp01(f.StateElapsed/_settings[HiddenObjectEffectSetting.PressSeconds]);return new HiddenObjectVisualPose(Vector2.zero,0,Mathf.Lerp(1,Mathf.Min(f.MaxPressRatio,_context.Limits.PressScaleMax),t),Color.Lerp(Color.white,new Color(.8f,1,1),t*.15f));}
                if(f.Phase==HiddenObjectEffectPhase.CorrectTail)
                {float t=Mathf.Clamp01(f.StateElapsed/_settings[HiddenObjectEffectSetting.CorrectSeconds]);return new HiddenObjectVisualPose(Vector2.zero,0,Mathf.Lerp(_tailScale,1,t),new Color(.65f,1,.85f,1-t));}
                var velocity=f.NormalizedCameraVelocity2D;var target=_settings.On(HiddenObjectEffectSetting.DragEnabled)?new Vector2(-velocity.y,velocity.x)*_amplitude*_context.MotionMultiplier*(.6f+.4f*Mathf.Sin(_context.Phase*Mathf.PI)):Vector2.zero;
                _offset=Vector2.Lerp(_offset,target,1-Mathf.Exp(-Mathf.Min(f.DeltaTime,.05f)/_response));
                var tint=f.Phase==HiddenObjectEffectPhase.Wrong&&_settings.On(HiddenObjectEffectSetting.WrongEnabled)?Color.Lerp(_wrong,Color.white,Mathf.Clamp01(f.StateElapsed/_settings[HiddenObjectEffectSetting.WrongSeconds])):Color.white;
                return new HiddenObjectVisualPose(_offset,0,1,tint);
            }
            public void Dispose(){_disposed=true;Reset();}
        }
        #endregion
    }
}
