using UnityEngine;
using System;
using Game.HiddenObject;
namespace Game.UI
{
    public partial class EUIHiddenObjectTaskItem
    {
        private HiddenObjectTaskPresentationPlan _presentation;
        private bool _showDetails;
        public override void OnInit(){base.OnInit();Details.onClick.AddListener(ToggleDetails);}
        public override void OnDispose(){Details.onClick.RemoveListener(ToggleDetails);RuleScroll.StopMovement();_presentation=null;base.OnDispose();}
        private void ToggleDetails(){if(_presentation==null)return;_showDetails=!_showDetails;ShowRule();}
        private void ShowRule()
        {
            Rule.richText=false;Rule.SetSource(_presentation.PlayerRule+(_showDetails&&_presentation.Details.Length>0?"\n\n属性说明\n"+_presentation.Details:""));
            DetailsLabel.SetSource(_showDetails?"收起说明  ↕":"完整规则 / 说明  ↕");RuleScroll.StopMovement();RuleScroll.verticalNormalizedPosition=1;
        }
        public void Bind(HiddenObjectTaskPresentationPlan presentation,int count,int required)
        {
            if(presentation==null)throw new ArgumentNullException(nameof(presentation));
            if(!ReferenceEquals(_presentation,presentation))
            {_presentation=presentation;_showDetails=false;Title.richText=false;Title.SetSource(presentation.Title);Icon.sprite=presentation.Icon;Icon.enabled=presentation.Icon!=null;ShowRule();}
            Count.SetSource(count+" / "+required);Surface.color=new Color(.10f,.16f,.24f);
        }
        public void Bind(string title,int count,int required,Sprite sprite)
        {_presentation=null;_showDetails=false;Title.SetSource(title);Rule.SetSource(title);DetailsLabel.SetSource("完整规则  ↕");Count.SetSource(count+" / "+required);Icon.sprite=sprite;Icon.enabled=sprite!=null;Surface.color=new Color(.10f,.16f,.24f);}
    }
}
