#if UNITY_EDITOR || DEVELOPMENT_BUILD
// Copyright (c) 2026 Ember Unity Framework. All rights reserved.

namespace Game.UI
{
    public partial class EUIGMStateItem
    {
        public void SetState(string stateName)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            string value = string.IsNullOrEmpty(stateName) ? "—" : stateName;
            if (Label.text != value) Label.SetSource(value);
        }
    }
}

#else
namespace Game.UI { public partial class EUIGMStateItem {
public override bool NeedUpdate => false;
public override void OnInit() { GMReleaseView.Suppress(this, false); }
public override void OnOpen(object param) { GMReleaseView.Suppress(this, false); }
public override void OnShow() { GMReleaseView.Suppress(this, false); }
public void SetState(string stateName) {}
} }
#endif
