using System;
using Cysharp.Threading.Tasks;
using Ember.UI;
using Game.HiddenObject;
namespace Game.UI
{
    public partial class EUIHiddenObjectChapterPage
    {
        private HiddenObjectItemOwner _owner;
        private bool _open;
        public override void OnInit(){base.OnInit();Back.onClick.AddListener(Return);}
        public override void OnOpen(object param){base.OnOpen(param);_open=true;HiddenObjectProgressModule.Instance.Changed+=Refresh;Refresh();}
        public override void OnClose(){HiddenObjectNavigation.CancelPreparation(this);_open=false;HiddenObjectProgressModule.Instance.Changed-=Refresh;_owner?.Dispose();_owner=null;base.OnClose();}
        public override void OnDispose(){HiddenObjectNavigation.CancelPreparation(this);HiddenObjectProgressModule.Instance.Changed-=Refresh;_owner?.Dispose();Back.onClick.RemoveListener(Return);base.OnDispose();}
        private void Return()
        {
            HiddenObjectNavigation.CancelPreparation(this);if(HiddenObjectNavigation.Navigating)return;
            EUIManager.Instance.ClosePageByDef(GamePages.EUIHiddenObjectChapterPage);
            EUIManager.Instance.ClosePageByDef(GamePages.EUIHiddenObjectHomePage);
            EUIManager.Instance.ShowMainPage(GamePages.EUIHiddenObjectHomePage,isCurrent:()=>Ember.Core.GameLauncher.Instance.Fsm.Is<Ember.Core.MainState>());
        }
        private async UniTask Enter(string id){await HiddenObjectNavigation.StartAsync(id,owner:this,isCurrent:()=>_open);if(_open)Refresh();}
        private void Refresh()
        {
            if(!_open)return;_owner?.Dispose();_owner=new HiddenObjectItemOwner();var p=HiddenObjectProgressModule.Instance;
            Status.SetSource(HiddenObjectNavigation.LastError.Length>0?HiddenObjectNavigation.LastError:p.Error.Length>0?p.Error:"完成当前关卡，将开启下一场寻找。已完成关卡可随时重玩。");
            if(p.Chapters==null)return;
            foreach(var chapter in p.Chapters.Chapters)
            {
                _owner.Add<EUIHiddenObjectChapterItem>(ChapterTemplate,true,Levels).Bind(chapter.Title);
                foreach(var level in chapter.Levels)
                {
                    bool allowed=p.CanEnter(level.Id,out string reason);var record=p.GetRecord(level.Id);string id=level.Id;
                    string details=record==null?(allowed?"首次寻找 · "+(level.Mode==HiddenObjectQueueMode.Refill?"逐条补位":"整组推进"):"尚未开放 · "+reason):"已完成 "+record.completions+" 次 · 最佳 "+record.bestSeconds.ToString("F1")+"秒 · 最少误点 "+record.fewestMisclicks;
                    _owner.Add<EUIHiddenObjectLevelItem>(LevelTemplate,true,Levels).Bind(level.Title,details,allowed,()=>Enter(id).Forget());
                }
            }
        }
    }
}
