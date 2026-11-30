/*=============================================================
 * author       : Bingo
 * prefab name  : EUIHiddenObjectPropItem
 * page name    : 
 * update time  : 2026/11/25 16:03:38
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIHiddenObjectPropItem : Ember.UI.EUILogic
    {
        /// <summary>
        /// Use
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Use;

        /// <summary>
        /// Description
        /// </summary>
        private Ember.UIExtension.TMPEx Description;



    public override void OnBind()
    {
        base.OnBind();
            Use = ControlMap["Use"] as Ember.UIExtension.EUIButtonEx;
            Description = ControlMap["Description"] as Ember.UIExtension.TMPEx;

    }
}
}
