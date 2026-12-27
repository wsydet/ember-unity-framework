using System;
using UnityEngine;

namespace Ember.Core
{
    public enum EmberSceneMode { Example, Production }
    public enum EmberSettingsPresentation { Unspecified, Popup, Additive }
    public enum EmberSceneScope { Example, Production, Shared }
    public enum EmberExtraUsage { Unspecified, Gameplay, Auxiliary }

    [Serializable]
    public sealed class EmberSceneGroup
    {
        public EmberSceneField Main, Gameplay, Settings;
        public EmberSettingsPresentation Presentation;
    }

    [Serializable]
    public sealed class EmberSceneExtra
    {
        public string Id;
        public EmberSceneScope Scope;
        public EmberExtraUsage Usage;
        public EmberSceneField Scene;
    }

    /// <summary>项目唯一的双组配置。启动场景由 Registry 独立证明。</summary>
    public sealed class EmberSceneModeConfig : ScriptableObject
    {
        public int Schema = 1;
        public string ProjectId;
        public EmberSceneMode Mode = EmberSceneMode.Example;
        public EmberSceneGroup Example = new(), Production = new();
        public EmberSceneExtra[] Extras = Array.Empty<EmberSceneExtra>();
    }
}
