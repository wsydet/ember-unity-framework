using Ember.UI;
using Game.HiddenObject;
using Game.Module.Guide;
namespace Game.UI
{
    public partial class EUIHiddenObjectTutorialPage
    {
        private HiddenObjectSession _session;
        private int _step=-1;
        public override bool NeedUpdate=>true;
        public override void OnInit(){base.OnInit();Continue.onClick.AddListener(Begin);Skip.onClick.AddListener(SkipGuide);}
        public override void OnOpen(object param){base.OnOpen(param);_session=HiddenObjectWorld.Current?.Session;_step=-1;if(_session==null){EUIManager.Instance.ClosePage(Page);return;}HiddenObjectWorld.Current.SampleClock();_session.SetPause(HiddenObjectPause.Tutorial,true);OnUpdate();}
        public override void OnUpdate()
        {
            if(!HiddenObjectModule.Instance.IsCurrent(_session))return;var guide=GuideModule.Instance;if(!guide.IsGuiding){EUIManager.Instance.ClosePage(Page);return;}
            int step=guide.CurGuide.CurStepIndex;if(step==_step)return;_step=step;
            string[] lessons={"欢迎。下方显示当前目标，空白不会扣时。\n按下开始，体验三步轻教学。","1 / 3  按住画面拖动，看看更远的地方。\n拖动后松手，不会误收集。","2 / 3  松手轻点下方任务对应的物品。\n点错物品会扣时，只收集当前目标。","3 / 3  试试右侧提示，它会带你找到一个有效目标。\n加时延长倒计时，清除只移除干扰物。"};
            Lesson.SetSource(lessons[System.Math.Min(step,lessons.Length-1)]);Continue.gameObject.SetActive(step==0);
        }
        private void Begin(){_session?.SetPause(HiddenObjectPause.Tutorial,false);GuideModule.Instance.NotifyCustom(77010);}
        private void SkipGuide(){_session?.SetPause(HiddenObjectPause.Tutorial,false);GuideModule.Instance.SkipCurrentGuide();EUIManager.Instance.ClosePage(Page);}
        public override void OnClose(){if(HiddenObjectModule.Instance.IsCurrent(_session))_session.SetPause(HiddenObjectPause.Tutorial,false);_session=null;base.OnClose();}
        public override void OnDispose(){Continue.onClick.RemoveListener(Begin);Skip.onClick.RemoveListener(SkipGuide);base.OnDispose();}
    }
}
