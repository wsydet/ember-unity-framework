/*=============================================================
 * author       : Bingo
 * prefab name  : EUIDynamicSummaryItem
 * page name    : 
 * update time  : 2026/12/7 20:35:28
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIDynamicSummaryItem : Ember.UI.EUILogic
    {
        /// <summary>
        /// 
        /// </summary>
        private Ember.UIExtension.TMPEx Label;



    public override void OnBind()
    {
        base.OnBind();
            Label = ControlMap["Label"] as Ember.UIExtension.TMPEx;

    }
}
}
