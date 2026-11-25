#if UNITY_EDITOR || DEVELOPMENT_BUILD
// Copyright (c) 2026 Ember Unity Framework. All rights reserved.

namespace Game.UI
{
    public partial class EUIGMTimeScaleItem
    {
        public event System.Action<float> Changed;
        public float CurrentValue => Slider.value;
        public override void OnInit()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            base.OnInit(); Slider.onValueChanged.AddListener(OnValueChanged);
            Slider.SetValueWithoutNotify(1f); RefreshLabel(1f);
        }
        public override void OnDispose()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  Slider.onValueChanged.RemoveListener(OnValueChanged); Changed = null; base.OnDispose(); }
        public void SetControlEnabled(bool enabled)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            if (!enabled) { Slider.SetValueWithoutNotify(1f); RefreshLabel(1f); Changed?.Invoke(1f); }
            Slider.gameObject.SetActive(enabled);
        }
        private void OnValueChanged(float value) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  RefreshLabel(value); Changed?.Invoke(value); }
        private void RefreshLabel(float value) => Label.SetSource($"TimeScale: {value:F2}x");
    }
}

#else
namespace Game.UI { public partial class EUIGMTimeScaleItem {
public override bool NeedUpdate => false;
public override void OnInit() { GMReleaseView.Suppress(this, false); }
public override void OnOpen(object param) { GMReleaseView.Suppress(this, false); }
public override void OnShow() { GMReleaseView.Suppress(this, false); }
public event System.Action<float> Changed { add {} remove {} } public float CurrentValue => 1f; public void SetControlEnabled(bool enabled) {}
} }
#endif
