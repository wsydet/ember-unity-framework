/*=============================================================
 * author       : Bingo
 * prefab name  : EUIHiddenObjectTutorialPage
 * page name    : EUIHiddenObjectTutorialPage
 * update time  : 2026/11/25 16:03:40
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIHiddenObjectTutorialPage : Ember.UI.EUILogic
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
        /// Animator/EUISafeArea/Center/Content/Lesson
        /// </summary>
        private Ember.UIExtension.TMPEx Lesson;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Continue
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Continue;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Skip
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Skip;



    public override void OnBind()
    {
        base.OnBind();
            Title = ControlMap["Title"] as Ember.UIExtension.TMPEx;
            Content = ControlMap["Content"] as UnityEngine.RectTransform;
            Lesson = ControlMap["Lesson"] as Ember.UIExtension.TMPEx;
            Continue = ControlMap["Continue"] as Ember.UIExtension.EUIButtonEx;
            Skip = ControlMap["Skip"] as Ember.UIExtension.EUIButtonEx;

    }
}
}
