#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Ember.Basic;
namespace Game.UI
{
    public partial class EUISoftGlassGMTestItem
    {
        public bool IsEnhanced => Enhanced.isOn;
        public override void OnInit() { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  base.OnInit(); Enhanced.onValueChanged.AddListener(OnEnhanced); Scroll.verticalNormalizedPosition=1; }
        public override void OnDispose() { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  Enhanced.onValueChanged.RemoveListener(OnEnhanced); base.OnDispose(); }
        private void OnEnhanced(bool value) => EmberDebug.LogEvent(LogTags.Game, "增强开关状态: " + value);
        public void SetEnhanced(bool value) => Enhanced.isOn=value;
    }
}
#else
namespace Game.UI { public partial class EUISoftGlassGMTestItem {
public override bool NeedUpdate => false;
public override void OnInit() { GMReleaseView.Suppress(this, false); }
public override void OnOpen(object param) { GMReleaseView.Suppress(this, false); }
public override void OnShow() { GMReleaseView.Suppress(this, false); }
public bool IsEnhanced => false; public void SetEnhanced(bool value) {}
} }
#endif
