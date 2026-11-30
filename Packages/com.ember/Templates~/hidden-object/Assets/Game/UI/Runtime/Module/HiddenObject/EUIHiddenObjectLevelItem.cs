using System;
namespace Game.UI
{
    public partial class EUIHiddenObjectLevelItem
    {
        private Action _action;
        public override void OnInit(){base.OnInit();Play.onClick.AddListener(Choose);}
        public void Bind(string title,string details,bool allowed,Action action){Title.SetSource(title);Details.SetSource(details);Play.interactable=allowed;_action=action;}
        private void Choose()=>_action?.Invoke();
        public override void OnDispose(){Play.onClick.RemoveListener(Choose);_action=null;base.OnDispose();}
    }
}
