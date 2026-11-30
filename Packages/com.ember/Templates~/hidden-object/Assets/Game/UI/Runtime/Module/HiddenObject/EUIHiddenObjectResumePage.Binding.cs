/*=============================================================
 * author       : Bingo
 * prefab name  : EUIHiddenObjectResumePage
 * page name    : EUIHiddenObjectResumePage
 * update time  : 2026/11/25 16:03:39
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIHiddenObjectResumePage : Ember.UI.EUILogic
    {
        /// <summary>
        /// Animator/EUISafeArea/Center/Title
        /// </summary>
        private Ember.UIExtension.TMPEx Title;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content
        /// </summary>
        private UnityEngine.RectTransform Content;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Continue
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Continue;



    public override void OnBind()
    {
        base.OnBind();
            Title = ControlMap["Title"] as Ember.UIExtension.TMPEx;
            Content = ControlMap["Content"] as UnityEngine.RectTransform;
            Continue = ControlMap["Continue"] as Ember.UIExtension.EUIButtonEx;

    }
}
}
