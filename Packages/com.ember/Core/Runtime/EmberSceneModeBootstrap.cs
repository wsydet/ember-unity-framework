using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ember.Core
{
    public sealed class EmberModeFactories
    {
        public EmberSceneMode Mode;
        public Type[] Modules;
        public Func<InitState> Init;
        public Func<MainState> Main;
        public Func<GameplayState> Gameplay;
        public Func<SettingsState> Settings;
        public Action<EmberModeSession> Guard;
        public EmberLevelSceneBinding[] Levels;
    }

    /// <summary>生产者独立核对部署、Registry、SO 及实际引用。返回本次启动专用证明。</summary>
    public interface IEmberSceneProofSource
    {
        EmberSceneProof Verify(GameLauncher launcher, EmberSceneModeConfig config);
    }

    public sealed class EmberModeSession
    {
        public EmberSceneModeSnapshot Snapshot { get; }
        public EmberLevelSceneBindings Levels { get; }
        public CancellationToken Cancellation { get; }
        internal bool CommitFailed { get; set; }
        public bool IsCurrent => !CommitFailed && !Cancellation.IsCancellationRequested && ReferenceEquals(this, EmberSceneModeBootstrap.Current);
        internal Action<EmberModeSession> Guard;
        internal Task Initial = Task.CompletedTask;

        internal EmberModeSession(EmberSceneModeSnapshot snapshot, CancellationToken cancellation,
            EmberLevelSceneBinding[] levels = null)
        {
            Snapshot = snapshot;
            Cancellation = cancellation;
            if (levels != null) Levels = new EmberLevelSceneBindings(this, levels);
        }

        internal void Validate()
        {
            if (IsCurrent) Guard?.Invoke(this);
            if (!IsCurrent) throw new InvalidOperationException("场景模式会话过期");
        }
    }

    public static class EmberSceneModeBootstrap
    {
        private static IEmberSceneProofSource _source;
        private static Func<EmberSceneModeSnapshot, EmberModeFactories> _provider;
        private static string _project, _legacyId;
        private static Func<EmberSceneModeSnapshot, EmberModeFactories> _legacyProvider;
        private static int _schema;
        private static bool _conflict;
        private static readonly HashSet<string> Consumed = new();
        private static Task _drain = Task.CompletedTask;
        internal static EmberModeSession Current { get; private set; }
        internal static bool HasConflict => _conflict;
        internal static bool Declared => _source != null || _provider != null || _conflict || Current != null || !_drain.IsCompleted;

        public static void RegisterProof(IEmberSceneProofSource source)
        {
            if (_source != null || source == null || Current != null) _conflict = true;
            else _source = source;
        }

        public static void RegisterFactories(string project, int schema,
            Func<EmberSceneModeSnapshot, EmberModeFactories> provider)
        {
            if (_provider != null || provider == null || Current != null) _conflict = true;
            else
            {
                _project = project;
                _schema = schema;
                _provider = provider;
            }
        }

        /// <summary>模板只登记一次。旧项目正式组使用与来源身份绑定的专属工厂。</summary>
        public static void RegisterFactoriesWithLegacy(string project,int schema,
            Func<EmberSceneModeSnapshot,EmberModeFactories> provider,string legacyId,
            Func<EmberSceneModeSnapshot,EmberModeFactories> legacyProvider)
        {
            if (string.IsNullOrWhiteSpace(legacyId) || legacyProvider == null || legacyProvider == provider)
            {
                _conflict = true;
                return;
            }
            RegisterFactories(project,schema,provider);
            if (_conflict) return;
            _legacyId = legacyId;
            _legacyProvider = legacyProvider;
        }

        public static EmberModeFactories CreateFactories(EmberSceneModeSnapshot snapshot,
            Func<EmberSceneModeSnapshot,EmberModeFactories> provider,string legacyId,
            Func<EmberSceneModeSnapshot,EmberModeFactories> legacyProvider)
        {
            if (!snapshot.UsesLegacyBusiness) return provider(snapshot);
            if (legacyId != snapshot.LegacyBusinessId || legacyProvider == null || legacyProvider == provider)
                throw new InvalidOperationException("旧业务适配工厂缺失或身份不符：" + snapshot.LegacyBusinessId);
            return legacyProvider(snapshot);
        }

        public static void Revoke(object owner)
        {
            if (ReferenceEquals(owner, _source)) _source = null;
            if (owner != null && (ReferenceEquals(owner, _provider) || ReferenceEquals(owner,_legacyProvider)))
            {
                _provider = _legacyProvider = null;
                _legacyId = null;
            }
        }

        internal static void ClearPending()
        {
            _provider = _legacyProvider = null;
            _legacyId = null;
            _source = null;
            _project = null;
            _schema = 0;
            _conflict = false;
        }

        internal static void Reset()
        {
            ClearPending();
            Consumed.Clear();
            Current = null;
            _drain = Task.CompletedTask;
        }

        internal static EmberModeSession Open(GameLauncher launcher, string startupPath, EmberSceneModeConfig config,
            bool required, string project, int schema, out EmberModeFactories factories)
        {
            if (_conflict || Current != null || !_drain.IsCompleted || !required || schema != 1 ||
                _schema != schema || !config || config.ProjectId != project || project != _project ||
                _source == null || _provider == null)
                throw new InvalidOperationException("场景模式接入缺失、冲突或上代仍未排空：" + project);

            var proof = _source.Verify(launcher, config);
            if (proof == null || proof.Launcher != launcher || proof.Launcher.GetType() != typeof(GameLauncher) ||
                !Consumed.Add(proof.Token)) throw new InvalidOperationException("启动证明错绑或已消费");
            string[] enabled = null;
#if !UNITY_EDITOR
            enabled = new string[SceneManager.sceneCountInBuildSettings];
            for (int i = 0; i < enabled.Length; i++) enabled[i] = SceneUtility.GetScenePathByBuildIndex(i);
#endif
            if (!EmberSceneModeSnapshot.TryFreeze(config, proof, startupPath, enabled,
                out var snapshot, out var diagnostic)) throw new InvalidOperationException(diagnostic);
            factories = CreateFactories(snapshot,_provider,_legacyId,_legacyProvider);
            if (_conflict || factories == null || factories.Mode != snapshot.Mode || factories.Modules == null ||
                factories.Init == null || factories.Main == null || factories.Gameplay == null || factories.Settings == null)
                throw new InvalidOperationException("工厂组无效：" + snapshot.Mode);
            ClearPending();
            return Current = new EmberModeSession(snapshot, launcher.Lifetime.Cancellation, factories.Levels) { Guard = factories.Guard };
        }

        internal static void Close(EmberModeSession session, Task transitions)
        {
            if (session == null || session != Current) return;
            session.Guard = null;
            _drain = Task.WhenAll(session.Initial, transitions ?? Task.CompletedTask);
            Current = null;
            ClearPending();
        }
    }
}
