/*=============================================================
 * author       : Bingo
 * prefab name  : FeatureGateFixturePage
 * page name    : FeatureGateFixturePage
 * update time  : 2026/11/20 19:05:50
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class FeatureGateFixturePage : Ember.UI.EUILogic
    {
        /// <summary>
        /// m_PlayerInfo
        /// </summary>
        private Button PlayerInfo;

        /// <summary>
        /// m_LockedInfo
        /// </summary>
        private Button LockedInfo;

        /// <summary>
        /// m_Plain
        /// </summary>
        private Button Plain;

        /// <summary>
        /// m_Reason
        /// </summary>
        private TMP_Text Reason;

        /// <summary>
        /// m_Lock
        /// </summary>
        private Image Lock;



    public override void OnBind()
    {
        base.OnBind();
            PlayerInfo = ControlMap["PlayerInfo"] as Button;
            LockedInfo = ControlMap["LockedInfo"] as Button;
            Plain = ControlMap["Plain"] as Button;
            Reason = ControlMap["Reason"] as TMP_Text;
            Lock = ControlMap["Lock"] as Image;

    }
}
}
