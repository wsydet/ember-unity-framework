#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
namespace Game.UI
{
    public partial class EUISoftGlassGMEntryItem
    {
        public event Action Activated;
        public override void OnInit() { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  base.OnInit(); Floating.Activated += OnActivated; }
        public override void OnDispose() { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  Floating.Activated -= OnActivated; Activated = null; base.OnDispose(); }
        private void OnActivated() => Activated?.Invoke();
        public void SetVisible(bool visible) => Floating.gameObject.SetActive(visible);
    }
}
#else
namespace Game.UI { public partial class EUISoftGlassGMEntryItem {
public override bool NeedUpdate => false;
public override void OnInit() { GMReleaseView.Suppress(this, false); }
public override void OnOpen(object param) { GMReleaseView.Suppress(this, false); }
public override void OnShow() { GMReleaseView.Suppress(this, false); }
public event System.Action Activated { add {} remove {} } public void SetVisible(bool visible) {}
} }
#endif
