/*=============================================================
 * author       : Bingo
 * prefab name  : EUIProductionGameplayPage
 * page name    : EUIProductionGameplayPage
 * update time  : 2026/12/21 21:48:49
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIProductionGameplayPage : Ember.UI.EUILogic
    {
        /// <summary>
        /// Animator/EUISafeArea/Panel/m_Btn_Home
        /// </summary>
        private Button Btn_Home;

        /// <summary>
        /// Animator/EUISafeArea/Panel/m_Btn_Settings
        /// </summary>
        private Button Btn_Settings;



    public override void OnBind()
    {
        base.OnBind();
            Btn_Home = ControlMap["Btn_Home"] as Button;
            Btn_Settings = ControlMap["Btn_Settings"] as Button;

    }
}
}
