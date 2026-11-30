#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Ember.Core;
namespace Game.UI
{
    public partial class EUISoftGlassGMStateItem
    {
        public void Refresh()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            var launcher = GameLauncher.Instance;
            var state = launcher != null && launcher.Fsm != null && launcher.Fsm.Current != null ? launcher.Fsm.Current.Name : "—";
            if(State.text != state) State.text = state;
            UnityTime.text = "Unity  " + UnityEngine.Time.timeScale.ToString("0.00") + "×";
            EmberTime.text = "Ember  " + EmberTimeManager.Instance.TimeScale.ToString("0.00") + "×";
            var caption=State.transform.parent.Find("Caption")?.GetComponent<TMPro.TMP_Text>();
            if(caption)caption.text=UnityEngine.Mathf.Abs(UnityEngine.Time.timeScale-EmberTimeManager.Instance.TimeScale)>.001f?UnityTime.text+" / "+EmberTime.text:"GameLauncher";
        }
    }
}

#else
namespace Game.UI { public partial class EUISoftGlassGMStateItem {
public override bool NeedUpdate => false;
public override void OnInit() { GMReleaseView.Suppress(this, false); }
public override void OnOpen(object param) { GMReleaseView.Suppress(this, false); }
public override void OnShow() { GMReleaseView.Suppress(this, false); }
public void Refresh() {}
} }
#endif
