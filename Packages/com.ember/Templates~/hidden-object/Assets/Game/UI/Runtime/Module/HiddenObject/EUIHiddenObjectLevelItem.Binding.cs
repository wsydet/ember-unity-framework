/*=============================================================
 * author       : Bingo
 * prefab name  : EUIHiddenObjectLevelItem
 * page name    : 
 * update time  : 2026/11/25 16:03:37
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIHiddenObjectLevelItem : Ember.UI.EUILogic
    {
        /// <summary>
        /// Title
        /// </summary>
        private Ember.UIExtension.TMPEx Title;

        /// <summary>
        /// Details
        /// </summary>
        private Ember.UIExtension.TMPEx Details;

        /// <summary>
        /// Play
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Play;



    public override void OnBind()
    {
        base.OnBind();
            Title = ControlMap["Title"] as Ember.UIExtension.TMPEx;
            Details = ControlMap["Details"] as Ember.UIExtension.TMPEx;
            Play = ControlMap["Play"] as Ember.UIExtension.EUIButtonEx;

    }
}
}
