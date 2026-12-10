#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Ember.Core;
namespace Game.UI
{
    public partial class EUISoftGlassGMTimeItem
    {
        public override void OnInit()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            base.OnInit(); Enable.SetIsOnWithoutNotify(false); Slider.SetValueWithoutNotify(UnityEngine.Time.timeScale);
            Enable.onValueChanged.AddListener(SetControlEnabled); Slider.onValueChanged.AddListener(OnValueChanged); Reset.onClick.AddListener(ResetTime);
            Slider.interactable = false; Refresh(UnityEngine.Time.timeScale);
            Value.gameObject.SetActive(true);
            var nestedValue = Slider.transform.Find("Value"); if(nestedValue&&nestedValue!=Value.transform) nestedValue.gameObject.SetActive(false);
        }
        public override void OnDispose()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            Enable.onValueChanged.RemoveListener(SetControlEnabled); Slider.onValueChanged.RemoveListener(OnValueChanged); Reset.onClick.RemoveListener(ResetTime); base.OnDispose();
        }
        private void SetControlEnabled(bool enabled)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            Slider.interactable = enabled;
            var glyph=Enable.GetComponentInChildren<Ember.UIExtension.EUIControlGlyph>();if(glyph)glyph.color=enabled?new UnityEngine.Color(.035f,.12f,.2f):UnityEngine.Color.white;
        }
        private void ResetTime() { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  Slider.SetValueWithoutNotify(1); Apply(1); }
        private void OnValueChanged(float value) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  if(Enable.isOn) Apply(value); }
        private void Apply(float value) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  UnityEngine.Time.timeScale = value; EmberTimeManager.Instance.TimeScale = value; Refresh(value); }
        // 两个时钟一起设：Time.timeScale 管世界时间（演出、粒子、动画、顿帧），
        // EmberTimeManager.TimeScale 管逻辑时间（UI/引导计时），两者都基于各自基准，不会互相相乘。
        private void Refresh(float value) => Value.text = value.ToString("0.00") + "×";
        public void RefreshValue() { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  Slider.SetValueWithoutNotify(UnityEngine.Time.timeScale); Refresh(UnityEngine.Time.timeScale); }
    }
}

#else
namespace Game.UI { public partial class EUISoftGlassGMTimeItem {
public override bool NeedUpdate => false;
public override void OnInit() { GMReleaseView.Suppress(this, false); }
public override void OnOpen(object param) { GMReleaseView.Suppress(this, false); }
public override void OnShow() { GMReleaseView.Suppress(this, false); }
public void RefreshValue() {}
} }
#endif
