/*=============================================================
 * author       : Bingo
 * prefab name  : EUIHiddenObjectHomePage
 * page name    : EUIHiddenObjectHomePage
 * update time  : 2026/11/25 16:03:38
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIHiddenObjectHomePage : Ember.UI.EUILogic
    {
        /// <summary>
        /// Animator/EUISafeArea/Center/Content
        /// </summary>
        private UnityEngine.RectTransform Content;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Title
        /// </summary>
        private Ember.UIExtension.TMPEx Title;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Start
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Start;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Settings
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Settings;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Quit
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Quit;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Status
        /// </summary>
        private Ember.UIExtension.TMPEx Status;



    public override void OnBind()
    {
        base.OnBind();
            Content = ControlMap["Content"] as UnityEngine.RectTransform;
            Title = ControlMap["Title"] as Ember.UIExtension.TMPEx;
            Start = ControlMap["Start"] as Ember.UIExtension.EUIButtonEx;
            Settings = ControlMap["Settings"] as Ember.UIExtension.EUIButtonEx;
            Quit = ControlMap["Quit"] as Ember.UIExtension.EUIButtonEx;
            Status = ControlMap["Status"] as Ember.UIExtension.TMPEx;

    }
}
}
