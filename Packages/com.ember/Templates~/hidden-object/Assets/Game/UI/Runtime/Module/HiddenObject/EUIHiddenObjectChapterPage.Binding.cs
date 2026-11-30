/*=============================================================
 * author       : Bingo
 * prefab name  : EUIHiddenObjectChapterPage
 * page name    : EUIHiddenObjectChapterPage
 * update time  : 2026/11/25 16:03:38
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIHiddenObjectChapterPage : Ember.UI.EUILogic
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
        /// Animator/EUISafeArea/Center/Content/Back
        /// </summary>
        private Ember.UIExtension.EUIButtonEx Back;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Status
        /// </summary>
        private Ember.UIExtension.TMPEx Status;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/Levels/Content
        /// </summary>
        private UnityEngine.RectTransform Levels;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/LevelTemplate
        /// </summary>
        private UnityEngine.RectTransform LevelTemplate;

        /// <summary>
        /// Animator/EUISafeArea/Center/Content/ChapterTemplate
        /// </summary>
        private UnityEngine.RectTransform ChapterTemplate;



    public override void OnBind()
    {
        base.OnBind();
            Content = ControlMap["Content"] as UnityEngine.RectTransform;
            Title = ControlMap["Title"] as Ember.UIExtension.TMPEx;
            Back = ControlMap["Back"] as Ember.UIExtension.EUIButtonEx;
            Status = ControlMap["Status"] as Ember.UIExtension.TMPEx;
            Levels = ControlMap["Levels"] as UnityEngine.RectTransform;
            LevelTemplate = ControlMap["LevelTemplate"] as UnityEngine.RectTransform;
            ChapterTemplate = ControlMap["ChapterTemplate"] as UnityEngine.RectTransform;

    }
}
}
