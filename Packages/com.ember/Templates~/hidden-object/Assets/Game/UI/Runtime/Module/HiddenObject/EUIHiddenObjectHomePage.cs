using Cysharp.Threading.Tasks;
using Ember.UI;
using Ember.UIExtension;
using Game.HiddenObject;
namespace Game.UI
{
    public partial class EUIHiddenObjectHomePage
    {
        private bool _open;
        public override void OnInit(){base.OnInit();Start.onClick.AddListener(Begin);Settings.onClick.AddListener(HiddenObjectNavigation.Settings);Quit.onClick.AddListener(Exit);}
        public override void OnOpen(object param){base.OnOpen(param);_open=true;HiddenObjectNavigation.Initialize();HiddenObjectProgressModule.Instance.Changed+=Refresh;HiddenObjectProgressModule.Instance.LoadAsync().Forget();Refresh();}
        public override void OnClose(){_open=false;HiddenObjectProgressModule.Instance.Changed-=Refresh;base.OnClose();}
        public override void OnDispose(){HiddenObjectProgressModule.Instance.Changed-=Refresh;Start.onClick.RemoveListener(Begin);Settings.onClick.RemoveListener(HiddenObjectNavigation.Settings);Quit.onClick.RemoveListener(Exit);base.OnDispose();}
        private void Begin(){var progress=HiddenObjectProgressModule.Instance;if(progress.IsReady)HiddenObjectNavigation.Chapters();else progress.LoadAsync().Forget();}
        private void Exit()=>HiddenObjectProgressModule.Instance.QuitAsync().Forget();
        private void Refresh(){if(!_open)return;var p=HiddenObjectProgressModule.Instance;Start.interactable=p.IsReady||p.Error.Length>0;Quit.interactable=!p.IsSaving&&!p.HasPending;Status.SetSource(p.Error.Length>0?p.Error:p.IsReady?"两章 · 三关 / 每次发现，都是新的开始。":"正在读取进度…");Start.GetComponentInChildren<TMPEx>().SetSource(p.Error.Length>0?"重试读取":"开始寻找   →");}
    }
}
