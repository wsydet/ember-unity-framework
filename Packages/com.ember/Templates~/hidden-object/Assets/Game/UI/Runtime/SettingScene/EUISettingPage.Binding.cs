/*=============================================================
 * author       : Bingo
 * prefab name  : EUISettingPage
 * page name    : EUISettingPage
 * update time  : 2026/11/25 15:23:42
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUISettingPage : Ember.UI.EUILogic
    {
        /// <summary>
        /// Animator/EUISafeArea/Center/PanelBg/m_Btn_Close
        /// </summary>
        private Button Btn_Close;

        /// <summary>
        /// Animator/EUISafeArea/Center/PanelBg/m_Txt_NowScene
        /// </summary>
        private EUISettingsContextItem Txt_NowScene;

        /// <summary>
        /// Animator/EUISafeArea/Center/PanelBg/HiddenObjectVolume/Music
        /// </summary>
        private UnityEngine.UI.Slider Music;

        /// <summary>
        /// Animator/EUISafeArea/Center/PanelBg/HiddenObjectVolume/Sound
        /// </summary>
        private UnityEngine.UI.Slider Sound;



    public override void OnBind()
    {
        base.OnBind();
            Btn_Close = ControlMap["Btn_Close"] as Button;
            Txt_NowScene = GetChildLogic<EUISettingsContextItem>("Txt_NowScene");
            Music = ControlMap["Music"] as UnityEngine.UI.Slider;
            Sound = ControlMap["Sound"] as UnityEngine.UI.Slider;

    }
}
}
