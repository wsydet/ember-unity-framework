using System;
using Ember.UIExtension;
namespace Game.UI
{
    public partial class EUIHiddenObjectPropItem
    {
        private Action _action;
        public override void OnInit(){base.OnInit();Use.onClick.AddListener(Execute);}
        public void Bind(string title,int count,string description,bool enabled,Action action){Use.GetComponentInChildren<TMPEx>().SetSource(title+" "+count);Description.SetSource(description);Use.interactable=enabled&&count>0;_action=action;}
        private void Execute()=>_action?.Invoke();
        public override void OnDispose(){Use.onClick.RemoveListener(Execute);_action=null;base.OnDispose();}
    }
}
