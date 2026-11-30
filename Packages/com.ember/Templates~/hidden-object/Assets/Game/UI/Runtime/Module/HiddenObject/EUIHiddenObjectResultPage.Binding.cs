/*=============================================================
 * author       : Bingo
 * prefab name  : EUIHiddenObjectResultPage
 * page name    : EUIHiddenObjectResultPage
 * update time  : 2026/11/25 16:03:39
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIHiddenObjectResultPage : Ember.UI.EUILogic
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
        /// Animator/EUISafeArea/Center/Content/Details
        /// </summary>
        private Ember.UIExtension.TMPEx Details;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Status
        /// </summary>
        private Ember.UIExtension.TMPEx Status;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Replay
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Replay;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Chapters
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Chapters;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/RetrySave
        /// </summary>
        private Ember.UIExtension.EUIButtonEx RetrySave;



    public override void OnBind()
    {
        base.OnBind();
            Content = ControlMap["Content"] as UnityEngine.RectTransform;
            Title = ControlMap["Title"] as Ember.UIExtension.TMPEx;
            Details = ControlMap["Details"] as Ember.UIExtension.TMPEx;
            Status = ControlMap["Status"] as Ember.UIExtension.TMPEx;
            Replay = ControlMap["Replay"] as Ember.UIExtension.EUIButtonEx;
            Chapters = ControlMap["Chapters"] as Ember.UIExtension.EUIButtonEx;
            RetrySave = ControlMap["RetrySave"] as Ember.UIExtension.EUIButtonEx;

    }
}
}
