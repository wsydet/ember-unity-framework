/*=============================================================
 * author       : Bingo
 * prefab name  : EUIHiddenObjectChapterItem
 * page name    : 
 * update time  : 2026/11/25 16:03:37
 * ============================================================
 * 本文件为自动生成，请勿修改
*/
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Game.UI
{
    public partial class EUIHiddenObjectChapterItem : Ember.UI.EUILogic
    {
        /// <summary>
        /// Title
        /// </summary>
        private Ember.UIExtension.TMPEx Title;



    public override void OnBind()
    {
        base.OnBind();
            Title = ControlMap["Title"] as Ember.UIExtension.TMPEx;

    }
}
}
