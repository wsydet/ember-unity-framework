/*=============================================================
 * author       : Bingo
 * prefab name  : RedDotFixtureRowItem
 * page name    : 
 * update time  : 2026/11/20 17:13:39
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class RedDotFixtureRowItem : Ember.UI.EUILogic
    {
        /// <summary>
        /// m_Badge
        /// </summary>
        private UnityEngine.RectTransform Badge;

        /// <summary>
        /// m_Badge/Dot
        /// </summary>
        private Image BadgeDot;

        /// <summary>
        /// m_Badge/Number
        /// </summary>
        private TMP_Text BadgeNumber;

        /// <summary>
        /// m_Badge/Text
        /// </summary>
        private TMP_Text BadgeText;

        /// <summary>
        /// m_Badge/Special
        /// </summary>
        private TMP_Text BadgeSpecial;



    public override void OnBind()
    {
        base.OnBind();
            Badge = ControlMap["Badge"] as UnityEngine.RectTransform;
            BadgeDot = ControlMap["BadgeDot"] as Image;
            BadgeNumber = ControlMap["BadgeNumber"] as TMP_Text;
            BadgeText = ControlMap["BadgeText"] as TMP_Text;
            BadgeSpecial = ControlMap["BadgeSpecial"] as TMP_Text;

    }
}
}
