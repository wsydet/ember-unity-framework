using System;
using Ember.Basic;
using Ember.UI;
using UnityEngine;

namespace Game.UI
{
    public static partial class EUIAppearanceBootstrap
    {
        [HasGC]
        public static IDisposable EnterUIViewport()
        {
            var profile = Resources.Load<EUIViewportProfile>("Config/UIFoundation/OpaqueUIViewport");
            if (profile) return EUIManager.Instance.SetViewportContext(profile);
            var settings = EUIViewportSettings.Opaque(new Color(.94f, .96f, .98f, 1));
            settings.Fullscreen = new EUIViewportFill { Mode = EUIViewportFillMode.Image, Color = Color.white,
                Texture = Resources.Load<Texture>("UI/Common/StaticTexture/BuiPilot/Background"), Fit = EUIViewportImageFit.Cover };
            return EUIManager.Instance.SetViewportContext(settings);
        }

        [HasGC]
        public static IDisposable EnterSceneViewport()
        {
            var profile = Resources.Load<EUIViewportProfile>("Config/UIFoundation/SceneViewport");
            return profile ? EUIManager.Instance.SetViewportContext(profile) : EUIManager.Instance.SetViewportContext(EUIViewportSettings.Scene());
        }
    }
}
