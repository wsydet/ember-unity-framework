/*=============================================================
 * author       : Bingo
 * prefab name  : EUIHiddenObjectTaskItem
 * page name    : 
 * update time  : 2026/11/27 6:36:21
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIHiddenObjectTaskItem : Ember.UI.EUILogic
    {
        /// <summary>
        /// Surface
        /// </summary>
        private UnityEngine.UI.Image Surface;

        /// <summary>
        /// Icon
        /// </summary>
        private UnityEngine.UI.Image Icon;

        /// <summary>
        /// Title
        /// </summary>
        private Ember.UIExtension.TMPEx Title;

        /// <summary>
        /// Count
        /// </summary>
        private Ember.UIExtension.TMPEx Count;

        /// <summary>
        /// m_Scr_Rule
        /// </summary>
        private UnityEngine.UI.ScrollRect RuleScroll;

        /// <summary>
        /// m_Scr_Rule/m_Txt_Rule
        /// </summary>
        private Ember.UIExtension.TMPEx Rule;

        /// <summary>
        /// m_Btn_Details
        /// </summary>
        private UnityEngine.UI.Button Details;

        /// <summary>
        /// m_Btn_Details/m_Txt_Details
        /// </summary>
        private Ember.UIExtension.TMPEx DetailsLabel;



    public override void OnBind()
    {
        base.OnBind();
            Surface = ControlMap["Surface"] as UnityEngine.UI.Image;
            Icon = ControlMap["Icon"] as UnityEngine.UI.Image;
            Title = ControlMap["Title"] as Ember.UIExtension.TMPEx;
            Count = ControlMap["Count"] as Ember.UIExtension.TMPEx;
            RuleScroll = ControlMap["RuleScroll"] as UnityEngine.UI.ScrollRect;
            Rule = ControlMap["Rule"] as Ember.UIExtension.TMPEx;
            Details = ControlMap["Details"] as UnityEngine.UI.Button;
            DetailsLabel = ControlMap["DetailsLabel"] as Ember.UIExtension.TMPEx;

    }
}
}
