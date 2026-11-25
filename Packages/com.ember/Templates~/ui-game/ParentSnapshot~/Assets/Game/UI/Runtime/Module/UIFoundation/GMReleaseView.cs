using System;
using Ember.Basic;
using Ember.UI;
using UnityEngine;

namespace Game.UI
{
    /// <summary>只抑制自己的 GM 视图。固定子 Logic 不能借 Page 属性关闭其普通父页面。</summary>
    internal static class GMReleaseView
    {
        internal static void Suppress(EUILogic logic, bool isPage)
        {
            if (isPage) { Suppress(logic.Page?.GameObject); return; }
            if (logic.Item != null) { Suppress(logic.Item.GameObject); return; }
            if (logic.ControlMap == null) return;
            foreach (var control in logic.ControlMap.Values)
                if (control) control.gameObject.SetActive(false);
        }

        internal static void Suppress(GameObject view)
        {
            if (!view) return;
            var group = view.GetComponent<CanvasGroup>();
            if (!group) group = view.AddComponent<CanvasGroup>();
            group.alpha = 0; group.interactable = false; group.blocksRaycasts = false;
            // EUIPage.CompleteShow restores its own CanvasGroup. Suppress the owned render/input surfaces
            // as well, so a direct definition open or a later Show cannot revive a Release GM view.
            foreach (var canvas in view.GetComponentsInChildren<Canvas>(true)) canvas.enabled = false;
            foreach (var raycaster in view.GetComponentsInChildren<UnityEngine.UI.GraphicRaycaster>(true)) raycaster.enabled = false;
            foreach (var selectable in view.GetComponentsInChildren<UnityEngine.UI.Selectable>(true)) selectable.interactable = false;
            foreach (var graphic in view.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
            { graphic.raycastTarget = false; graphic.enabled = false; }
        }
    }

    internal sealed class GMNoopLease : IDisposable
    {
        internal static readonly GMNoopLease Instance = new();
        public void Dispose() { }
    }
}
