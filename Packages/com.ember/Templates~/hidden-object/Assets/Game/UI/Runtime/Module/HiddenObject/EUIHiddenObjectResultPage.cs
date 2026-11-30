using Cysharp.Threading.Tasks;
using Game.HiddenObject;
namespace Game.UI
{
    public partial class EUIHiddenObjectResultPage
    {
        private HiddenObjectSession _session;
        private bool _open;
        public override void OnInit(){base.OnInit();Replay.onClick.AddListener(Restart);Chapters.onClick.AddListener(Return);RetrySave.onClick.AddListener(Save);}
        public override void OnOpen(object param){base.OnOpen(param);_session=param as HiddenObjectSession;if(!HiddenObjectModule.Instance.IsCurrent(_session))return;_open=true;HiddenObjectProgressModule.Instance.Changed+=Refresh;Refresh();if(_session.Outcome==HiddenObjectOutcome.Won)Save();}
        public override void OnClose(){_open=false;HiddenObjectProgressModule.Instance.Changed-=Refresh;_session=null;base.OnClose();}
        public override void OnDispose(){HiddenObjectProgressModule.Instance.Changed-=Refresh;Replay.onClick.RemoveListener(Restart);Chapters.onClick.RemoveListener(Return);RetrySave.onClick.RemoveListener(Save);base.OnDispose();}
        private void Save(){if(_session!=null)HiddenObjectProgressModule.Instance.SaveWinAsync(_session).Forget();}
        private void Restart(){if(_open&&!HiddenObjectProgressModule.Instance.HasPending)HiddenObjectNavigation.ReturnAsync(_session,true).Forget();}
        private void Return(){if(_open&&!HiddenObjectProgressModule.Instance.HasPending)HiddenObjectNavigation.ReturnAsync(_session,false).Forget();}
        private void Refresh()
        {
            if(!_open||!HiddenObjectModule.Instance.IsCurrent(_session))return;bool won=_session.Outcome==HiddenObjectOutcome.Won;var progress=HiddenObjectProgressModule.Instance;
            Title.SetSource(won?"每一次发现，都值得记住。":"差一点，再试一次。");
            Details.SetSource(_session.Plan.Title+"\n实际寻找 "+_session.ActiveElapsedSeconds.ToString("F1")+" 秒  ·  误点 "+_session.Misclicks+" 次\n完成任务 "+_session.CompletedTasks+" / "+_session.Plan.Tasks.Count);
            Status.SetSource(won?progress.SaveMessage:"时间已到。重玩会恢复全部道具与目标。");Replay.interactable=Chapters.interactable=!progress.IsSaving&&!progress.HasPending;
            RetrySave.gameObject.SetActive(won&&progress.HasPending&&!progress.IsSaving);
        }
    }
}
