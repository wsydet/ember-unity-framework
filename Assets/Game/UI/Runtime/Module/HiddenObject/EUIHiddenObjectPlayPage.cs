using System;
using Cysharp.Threading.Tasks;
using Ember.UI;
using Game.HiddenObject;
using Game.Module.Guide;
using UnityEngine;
namespace Game.UI
{
    public partial class EUIHiddenObjectPlayPage
    {
        private HiddenObjectSession _session;
        private HiddenObjectWorld _world;
        private HiddenObjectItemOwner _owner;
        private EUIHiddenObjectTaskItem[] _tasks;
        private EUIHiddenObjectPropItem[] _props;
        private bool _open,_ending,_resumeShown,_viewVisible,_resultRouted;
        private float _nextTimer;
        private int _resultOwner;
        private string _windowMessage;
        private bool _windowEverReady;
        public override bool NeedUpdate=>true;
        public override void OnInit(){base.OnInit();Settings.onClick.AddListener(HiddenObjectNavigation.Settings);Home.onClick.AddListener(Return);Tutorial.onClick.AddListener(ReplayTutorial);}
        public override void OnOpen(object param)
        {
            base.OnOpen(param);Release();_session=param as HiddenObjectSession;_world=HiddenObjectWorld.Current;
            if(!HiddenObjectModule.Instance.IsCurrent(_session)||_world==null||!ReferenceEquals(_world.Session,_session))return;
            _open=true;_ending=false;_resumeShown=false;_viewVisible=false;_resultRouted=false;_windowMessage=null;_windowEverReady=false;Settings.interactable=Home.interactable=Tutorial.interactable=true;_owner=new HiddenObjectItemOwner();
            _world.BindPageInputSurface(Input.GetComponent<HiddenObjectInputSurface>());
            _tasks=new[]{_owner.Add<EUIHiddenObjectTaskItem>(Task0),_owner.Add<EUIHiddenObjectTaskItem>(Task1),_owner.Add<EUIHiddenObjectTaskItem>(Task2)};
            _props=new[]{_owner.Add<EUIHiddenObjectPropItem>(Prop0),_owner.Add<EUIHiddenObjectPropItem>(Prop1),_owner.Add<EUIHiddenObjectPropItem>(Prop2)};
            _session.Changed+=Refresh;_session.Collected+=FeedbackCollected;_world.Dragged+=OnDrag;_world.HintUsed+=OnHint;
            Title.SetSource(_session.Plan.Title);Feedback.SetSource("按住画面拖动，松手点选当前目标");Refresh();if(_session.Plan.Tutorial)HiddenObjectNavigation.Tutorial();
        }
        public override void OnUpdate()
        {
            if(!_open||!HiddenObjectModule.Instance.IsCurrent(_session))return;
            _world.SetPresentationReady(_viewVisible&&Page.State==PageState.Opened);
            string message=_viewVisible?_world.WindowDiagnostic:null;
            if(!_ending&&message!=_windowMessage)
            {
                bool recovering=_windowMessage!=null;_windowMessage=message;
                if(message!=null){Feedback.SetSource(message.StartsWith("ViewportValidating")?"正在准备可玩窗口…":"可玩窗口暂不可用，可调整界面或返回\n"+message);Feedback.color=new Color(1,.76f,.45f);}
                else if(recovering){Feedback.SetSource(_windowEverReady?"窗口已恢复，松开后可继续寻找":"按住画面拖动，松手点选当前目标");Feedback.color=Color.white;}
            }
            _windowEverReady|=_world.WindowValid&&_session.HasStarted;
            if(Time.unscaledTime>=_nextTimer){_nextTimer=Time.unscaledTime+.1f;Timer.SetSource(Math.Ceiling(_session.RemainingSeconds).ToString("0")+" 秒");}
        }
        public override void OnShow()
        {
            base.OnShow();if(!_open||!HiddenObjectModule.Instance.IsCurrent(_session))return;_viewVisible=true;
            if(_ending&&!_resultRouted&&!HiddenObjectNavigation.Navigating)FinishResultAsync(_resultOwner,_session,_world).Forget();
        }
        public override void OnHide()
        {
            // SetPresentationReady(false) can synchronously complete the terminal signal.
            // Invalidate the page owner before invoking it; a temporary view restore can re-arm explicitly in OnShow.
            _viewVisible=false;_resultOwner++;_world?.SetPresentationReady(false);base.OnHide();
        }
        public override void OnClose(){Release();base.OnClose();}
        public override void OnDispose(){Release();Settings.onClick.RemoveListener(HiddenObjectNavigation.Settings);Home.onClick.RemoveListener(Return);Tutorial.onClick.RemoveListener(ReplayTutorial);base.OnDispose();}
        private void ReplayTutorial(){if(_open&&!_ending)HiddenObjectNavigation.Tutorial(true);}
        private void OnDrag()=>GuideModule.Instance.NotifyCustom(77011);
        private void OnHint()=>GuideModule.Instance.NotifyCustom(77013);
        private void Return(){if(_open&&!_ending)HiddenObjectNavigation.ReturnAsync(_session,false).Forget();}
        private void FeedbackCollected(HiddenObjectCollection delta)
        {
            if(!_open)return;
            if(delta.Misclick){Feedback.SetSource("这不是当前目标 · -"+_session.Plan.MisclickPenalty+"秒");Feedback.color=new Color(1,.45f,.4f);}
            else {int completed=0;for(int i=0;i<_session.Plan.Tasks.Count;i++)if((delta.CompletedTasks&(1u<<i))!=0)completed++;
                Feedback.SetSource(completed>1?"一次发现，多项完成！ +"+delta.Reward+"秒":completed==1?"任务完成！ +"+delta.Reward+"秒":"找到了！");Feedback.color=new Color(.45f,.84f,.68f);GuideModule.Instance.NotifyCustom(77012);}
        }
        private void Refresh()
        {
            if(!_open||!HiddenObjectModule.Instance.IsCurrent(_session))return;
            int slot=0;var roots=new[]{Task0,Task1,Task2};
            for(int i=0;i<_session.Plan.Tasks.Count;i++)if(_session.IsActive(i))
            {var task=_session.Plan.Tasks[i];roots[slot].gameObject.SetActive(true);_tasks[slot].Bind(task.Presentation,_session.Count(i),task.Required);slot++;}
            while(slot<3)roots[slot++].gameObject.SetActive(false);
            bool enabled=_session.IsInputAllowed;_props[0].Bind("提示",_session.Hints,"定位当前目标",enabled,_world.Hint);_props[1].Bind("加时",_session.TimeProps,"+"+_session.Plan.ExtraSeconds+" 秒",enabled,_world.AddTime);_props[2].Bind("清除",_session.Clears,"移除干扰物",enabled,_world.Clear);
            if((_session.PauseReasons&HiddenObjectPause.ResumeConfirmation)!=0&&!_resumeShown){_resumeShown=true;EUIManager.Instance.ShowTopMost(GamePages.EUIHiddenObjectResumePage,_session);}
            if((_session.PauseReasons&HiddenObjectPause.ResumeConfirmation)==0)_resumeShown=false;
            if(!_ending&&_session.Outcome is HiddenObjectOutcome.Won or HiddenObjectOutcome.Lost)
            {
                _ending=true;Settings.interactable=Home.interactable=Tutorial.interactable=false;
                if(_session.Outcome==HiddenObjectOutcome.Won)HiddenObjectProgressModule.Instance.SaveWinAsync(_session).Forget();
                FinishResultAsync(_resultOwner,_session,_world).Forget();
            }
        }
        private async UniTask FinishResultAsync(int owner,HiddenObjectSession session,HiddenObjectWorld world)
        {
            await world.WhenTerminalFeedbackFinished;
            if(!_open||!_viewVisible||_resultRouted||owner!=_resultOwner||Page==null||Page.State!=PageState.Opened||HiddenObjectNavigation.Navigating||world.IsReleased||!ReferenceEquals(world,_world)||!ReferenceEquals(session,_session)||!HiddenObjectModule.Instance.IsCurrent(session))return;
            _resultRouted=true;_resultOwner++;_viewVisible=false;
            EUIManager.Instance.ClosePageByDef(GamePages.EUIHiddenObjectPlayPage);
            EUIManager.Instance.ShowMainPage(GamePages.EUIHiddenObjectResultPage,session,isCurrent:()=>!HiddenObjectNavigation.Navigating&&Ember.Core.GameLauncher.Instance.Fsm.Is<Ember.Core.GameplayState>()&&!Ember.Core.GameLauncher.Instance.Fsm.IsTransitioning&&HiddenObjectModule.Instance.IsCurrent(session)&&session.Outcome is HiddenObjectOutcome.Won or HiddenObjectOutcome.Lost);
        }
        private void Release()
        {
            _resultOwner++;_open=false;_viewVisible=false;if(_session!=null){_session.Changed-=Refresh;_session.Collected-=FeedbackCollected;}
            if(_world!=null){_world.SetPresentationReady(false);_world.Dragged-=OnDrag;_world.HintUsed-=OnHint;}
            GuideModule.Instance.StopCurrentGuide();EUIManager.Instance.ClosePageByDef(GamePages.EUIHiddenObjectTutorialPage);EUIManager.Instance.ClosePageByDef(GamePages.EUIHiddenObjectResumePage);
            _owner?.Dispose();_owner=null;_session=null;_world=null;
        }
    }
}
