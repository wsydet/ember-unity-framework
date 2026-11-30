using Ember.UI;
using Game.HiddenObject;
namespace Game.UI
{
    public partial class EUIHiddenObjectResumePage
    {
        private HiddenObjectSession _session;
        public override void OnInit(){base.OnInit();Continue.onClick.AddListener(Resume);}
        public override void OnOpen(object param){base.OnOpen(param);_session=param as HiddenObjectSession;if(!HiddenObjectModule.Instance.IsCurrent(_session))EUIManager.Instance.ClosePage(Page);}
        public override void OnDispose(){Continue.onClick.RemoveListener(Resume);_session=null;base.OnDispose();}
        private void Resume(){var world=HiddenObjectWorld.Current;if(world!=null&&ReferenceEquals(world.Session,_session))world.ConfirmResume();EUIManager.Instance.ClosePage(Page);}
    }
}
