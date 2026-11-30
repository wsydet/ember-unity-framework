#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Ember.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.UI
{
    public partial class EUISoftGlassGMPage
    {
        #region 内部参数
        private float _nextRefresh;
        private GMHudController _hud;
        private int _normalOrder;
        public override bool NeedUpdate=>true;
        public bool IsExpanded=>CenterHost.gameObject.activeSelf;
        #endregion
        #region 生命周期
        public override void OnInit()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            base.OnInit();Entry.Activated+=ToggleCenter;Center.CloseRequested+=Collapse;
            _hud=Page.GameObject.GetComponent<GMHudController>();
            _normalOrder=Page.EUIPageDef.FreePageSortingOrder??30000;GMActionRegistry.ConfirmationVisibilityChanged+=SetConfirmation;
            SetExpanded(false);
        }
        public override void OnOpen(object param) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  base.OnOpen(param); if(param is bool expanded)SetExpanded(expanded); }
        public override void OnUpdate()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            base.OnUpdate();
            if(!GMActionRegistry.ConfirmationActive&&IsExpanded&&Keyboard.current!=null&&Keyboard.current.escapeKey.wasPressedThisFrame)SetExpanded(false);
            if(IsExpanded&&UnityEngine.Time.unscaledTime>=_nextRefresh){_nextRefresh=UnityEngine.Time.unscaledTime+.2f;Center.RefreshInfo();}
        }
        public override void OnDispose()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            Entry.Activated-=ToggleCenter;Center.CloseRequested-=Collapse;Center.ClosePanel();base.OnDispose();
            GMActionRegistry.ConfirmationVisibilityChanged-=SetConfirmation;
        }
        #endregion
        #region 内部方法
        private void ToggleCenter()=>SetExpanded(!IsExpanded);
        private void Collapse()=>SetExpanded(false);
        private void SetConfirmation(bool active)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            var context=EUIViewEngine.Instance.PageContext;
            var below=context.GetTopPopup()??context.CurrentMainPage;
            Page.Canvas.sortingOrder=active?(below?.Canvas?below.Canvas.sortingOrder+1:1001):_normalOrder;
            EUIBackdrop.MarkOrderDirty();
        }
        #endregion
        #region 外部方法
        public void SetExpanded(bool expanded)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            _hud?.Close();
            if(expanded){CenterHost.gameObject.SetActive(true);Center.OpenPanel();Entry.SetVisible(false);}
            else{Center.ClosePanel();CenterHost.gameObject.SetActive(false);Entry.SetVisible(true);}
            EUIBackdrop.MarkOrderDirty();
            Page.GameObject.GetComponent<EUIBackdropGroup>()?.RefreshSurfaces();
        }
        #endregion
    }
}

#else
namespace Game.UI { public partial class EUISoftGlassGMPage {
public override bool NeedUpdate => false;
public override void OnInit() { GMReleaseView.Suppress(this, true); }
public override void OnOpen(object param) { GMReleaseView.Suppress(this, true); }
public override void OnShow() { GMReleaseView.Suppress(this, true); }
public bool IsExpanded => false; public void SetExpanded(bool expanded) {}
} }
#endif
