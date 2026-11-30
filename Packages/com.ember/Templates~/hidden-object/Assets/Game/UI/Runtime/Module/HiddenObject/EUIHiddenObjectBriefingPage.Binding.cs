/*=============================================================
 * author       : Bingo
 * prefab name  : EUIHiddenObjectBriefingPage
 * page name    : EUIHiddenObjectBriefingPage
 * update time  : 2026/11/26 10:47:18
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIHiddenObjectBriefingPage : Ember.UI.EUILogic
    {
        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Title
        /// </summary>
        private Ember.UIExtension.TMPEx Title;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Details
        /// </summary>
        private Ember.UIExtension.TMPEx Details;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Task0
        /// </summary>
        private UnityEngine.RectTransform Task0;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Task1
        /// </summary>
        private UnityEngine.RectTransform Task1;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Task2
        /// </summary>
        private UnityEngine.RectTransform Task2;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Status
        /// </summary>
        private Ember.UIExtension.TMPEx Status;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Back
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Back;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Begin
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Begin;



    public override void OnBind()
    {
        base.OnBind();
            Title = ControlMap["Title"] as Ember.UIExtension.TMPEx;
            Details = ControlMap["Details"] as Ember.UIExtension.TMPEx;
            Task0 = ControlMap["Task0"] as UnityEngine.RectTransform;
            Task1 = ControlMap["Task1"] as UnityEngine.RectTransform;
            Task2 = ControlMap["Task2"] as UnityEngine.RectTransform;
            Status = ControlMap["Status"] as Ember.UIExtension.TMPEx;
            Back = ControlMap["Back"] as Ember.UIExtension.EUIButtonEx;
            Begin = ControlMap["Begin"] as Ember.UIExtension.EUIButtonEx;

    }
}
}
