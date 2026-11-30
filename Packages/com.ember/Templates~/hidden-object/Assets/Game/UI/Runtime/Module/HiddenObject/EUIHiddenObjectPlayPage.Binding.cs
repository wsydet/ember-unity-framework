/*=============================================================
 * author       : Bingo
 * prefab name  : EUIHiddenObjectPlayPage
 * page name    : EUIHiddenObjectPlayPage
 * update time  : 2026/11/28 16:50:30
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIHiddenObjectPlayPage : Ember.UI.EUILogic
    {
        /// <summary>
        /// Animator/EUISafeArea/Center/Content
        /// </summary>
        private UnityEngine.RectTransform Content;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/WorldInput
        /// </summary>
        private UnityEngine.RectTransform Input;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Title
        /// </summary>
        private Ember.UIExtension.TMPEx Title;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Timer
        /// </summary>
        private Ember.UIExtension.TMPEx Timer;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Settings
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Settings;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Home
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Home;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Tutorial
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Tutorial;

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
        /// Animator/EUISafeArea/Center/Content/Prop0
        /// </summary>
        private UnityEngine.RectTransform Prop0;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Prop1
        /// </summary>
        private UnityEngine.RectTransform Prop1;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Prop2
        /// </summary>
        private UnityEngine.RectTransform Prop2;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Feedback
        /// </summary>
        private Ember.UIExtension.TMPEx Feedback;



    public override void OnBind()
    {
        base.OnBind();
            Content = ControlMap["Content"] as UnityEngine.RectTransform;
            Input = ControlMap["Input"] as UnityEngine.RectTransform;
            Title = ControlMap["Title"] as Ember.UIExtension.TMPEx;
            Timer = ControlMap["Timer"] as Ember.UIExtension.TMPEx;
            Settings = ControlMap["Settings"] as Ember.UIExtension.EUIButtonEx;
            Home = ControlMap["Home"] as Ember.UIExtension.EUIButtonEx;
            Tutorial = ControlMap["Tutorial"] as Ember.UIExtension.EUIButtonEx;
            Task0 = ControlMap["Task0"] as UnityEngine.RectTransform;
            Task1 = ControlMap["Task1"] as UnityEngine.RectTransform;
            Task2 = ControlMap["Task2"] as UnityEngine.RectTransform;
            Prop0 = ControlMap["Prop0"] as UnityEngine.RectTransform;
            Prop1 = ControlMap["Prop1"] as UnityEngine.RectTransform;
            Prop2 = ControlMap["Prop2"] as UnityEngine.RectTransform;
            Feedback = ControlMap["Feedback"] as Ember.UIExtension.TMPEx;

    }
}
}
