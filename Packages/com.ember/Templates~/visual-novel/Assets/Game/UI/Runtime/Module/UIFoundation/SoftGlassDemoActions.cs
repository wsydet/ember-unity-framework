#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using Ember.Basic;
using UnityEngine;
using UnityEngine.UI;
namespace Game.UI
{
    public static class SoftGlassDemoActions
    {
        private static bool _verbose;
        public static int BackgroundMode=>SoftGlassDemoBackground.BackgroundMode;
        private sealed class Provider : IGMActionProvider
        {
            public IReadOnlyList<GMActionDescriptor> Actions { get; }=new[] {
                new GMActionDescriptor{Key="sample.background",Group="1 Consumer sample",Order=0,Title="Background",Icon="◇",Execute=CycleBackground},
                new GMActionDescriptor{Key="sample.verbose",Group="1 Consumer sample",Order=1,Title="Verbose log",Icon="≡",ReadToggle=()=>_verbose,WriteToggle=value=>{if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) return; _verbose=value;EmberDebug.LogEvent(LogTags.Game,"Sample verbose logging: "+value);}}
            };
        }
        [HasGC]
        public static IDisposable RegisterSamples()=>GMActionRegistry.Register(new Provider());
        [NoGC]
        public static void CycleBackground() { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  if (Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) SoftGlassDemoBackground.CycleBackground(); }
        [NoGC]
        public static void SetBackground(int mode) { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }  if (Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) SoftGlassDemoBackground.SetBackground(mode); }
        [NoGC]
        public static void AnimateBackground(Image[] backgrounds) => SoftGlassDemoBackground.AnimateBackground(backgrounds);
    }
}

#else
using System; using UnityEngine.UI; namespace Game.UI { public static class SoftGlassDemoActions {
public static int BackgroundMode => SoftGlassDemoBackground.BackgroundMode;
[Ember.Basic.NoGC] public static IDisposable RegisterSamples() => GMNoopLease.Instance;
[Ember.Basic.NoGC] public static void CycleBackground() {}
[Ember.Basic.NoGC] public static void SetBackground(int mode) {}
[Ember.Basic.NoGC] public static void AnimateBackground(Image[] backgrounds) => SoftGlassDemoBackground.AnimateBackground(backgrounds);
} }
#endif
