#if UNITY_EDITOR || DEVELOPMENT_BUILD
// Copyright (c) 2026 Ember Unity Framework. All rights reserved.

namespace Game.UI
{
    public partial class EUIGMEnhancedToggleItem
    {
        public event System.Action<bool> Changed;
        public override void OnInit()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  base.OnInit(); Toggle.onValueChanged.AddListener(OnChanged); ((Ember.UIExtension.TMPEx)Toggle.Label).SetSource("增强开关"); }
        public override void OnDispose()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  Toggle.onValueChanged.RemoveListener(OnChanged); Changed = null; base.OnDispose(); }
        private void OnChanged(bool value)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  ((Ember.UIExtension.TMPEx)Toggle.Label).SetSource(value ? "已开启" : "已关闭"); Changed?.Invoke(value); }
    }
}


#else
namespace Game.UI { public partial class EUIGMEnhancedToggleItem {
public override bool NeedUpdate => false;
public override void OnInit() { GMReleaseView.Suppress(this, false); }
public override void OnOpen(object param) { GMReleaseView.Suppress(this, false); }
public override void OnShow() { GMReleaseView.Suppress(this, false); }
public event System.Action<bool> Changed { add {} remove {} }
} }
#endif
