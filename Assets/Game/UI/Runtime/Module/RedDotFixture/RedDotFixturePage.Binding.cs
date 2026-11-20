/*=============================================================
 * author       : Bingo
 * prefab name  : RedDotFixturePage
 * page name    : RedDotFixturePage
 * update time  : 2026/11/20 17:13:38
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class RedDotFixturePage : Ember.UI.EUILogic
    {
        /// <summary>
        /// m_Summary
        /// </summary>
        private UnityEngine.RectTransform Summary;

        /// <summary>
        /// m_Summary/Dot
        /// </summary>
        private Image SummaryDot;

        /// <summary>
        /// m_Summary/Number
        /// </summary>
        private TMP_Text SummaryNumber;

        /// <summary>
        /// m_Summary/Text
        /// </summary>
        private TMP_Text SummaryText;

        /// <summary>
        /// m_Summary/Special
        /// </summary>
        private TMP_Text SummarySpecial;

        /// <summary>
        /// m_Inbox
        /// </summary>
        private UnityEngine.RectTransform Inbox;

        /// <summary>
        /// m_Inbox/Dot
        /// </summary>
        private Image InboxDot;

        /// <summary>
        /// m_Inbox/Number
        /// </summary>
        private TMP_Text InboxNumber;

        /// <summary>
        /// m_Inbox/Text
        /// </summary>
        private TMP_Text InboxText;

        /// <summary>
        /// m_Inbox/Special
        /// </summary>
        private TMP_Text InboxSpecial;

        /// <summary>
        /// m_Objective
        /// </summary>
        private UnityEngine.RectTransform Objective;

        /// <summary>
        /// m_Objective/Dot
        /// </summary>
        private Image ObjectiveDot;

        /// <summary>
        /// m_Objective/Number
        /// </summary>
        private TMP_Text ObjectiveNumber;

        /// <summary>
        /// m_Objective/Text
        /// </summary>
        private TMP_Text ObjectiveText;

        /// <summary>
        /// m_Objective/Special
        /// </summary>
        private TMP_Text ObjectiveSpecial;

        /// <summary>
        /// m_Maximum
        /// </summary>
        private UnityEngine.RectTransform Maximum;

        /// <summary>
        /// m_Maximum/Dot
        /// </summary>
        private Image MaximumDot;

        /// <summary>
        /// m_Maximum/Number
        /// </summary>
        private TMP_Text MaximumNumber;

        /// <summary>
        /// m_Maximum/Text
        /// </summary>
        private TMP_Text MaximumText;

        /// <summary>
        /// m_Maximum/Special
        /// </summary>
        private TMP_Text MaximumSpecial;

        /// <summary>
        /// m_RowHost
        /// </summary>
        private UnityEngine.RectTransform RowHost;



    public override void OnBind()
    {
        base.OnBind();
            Summary = ControlMap["Summary"] as UnityEngine.RectTransform;
            SummaryDot = ControlMap["SummaryDot"] as Image;
            SummaryNumber = ControlMap["SummaryNumber"] as TMP_Text;
            SummaryText = ControlMap["SummaryText"] as TMP_Text;
            SummarySpecial = ControlMap["SummarySpecial"] as TMP_Text;
            Inbox = ControlMap["Inbox"] as UnityEngine.RectTransform;
            InboxDot = ControlMap["InboxDot"] as Image;
            InboxNumber = ControlMap["InboxNumber"] as TMP_Text;
            InboxText = ControlMap["InboxText"] as TMP_Text;
            InboxSpecial = ControlMap["InboxSpecial"] as TMP_Text;
            Objective = ControlMap["Objective"] as UnityEngine.RectTransform;
            ObjectiveDot = ControlMap["ObjectiveDot"] as Image;
            ObjectiveNumber = ControlMap["ObjectiveNumber"] as TMP_Text;
            ObjectiveText = ControlMap["ObjectiveText"] as TMP_Text;
            ObjectiveSpecial = ControlMap["ObjectiveSpecial"] as TMP_Text;
            Maximum = ControlMap["Maximum"] as UnityEngine.RectTransform;
            MaximumDot = ControlMap["MaximumDot"] as Image;
            MaximumNumber = ControlMap["MaximumNumber"] as TMP_Text;
            MaximumText = ControlMap["MaximumText"] as TMP_Text;
            MaximumSpecial = ControlMap["MaximumSpecial"] as TMP_Text;
            RowHost = ControlMap["RowHost"] as UnityEngine.RectTransform;

    }
}
}
