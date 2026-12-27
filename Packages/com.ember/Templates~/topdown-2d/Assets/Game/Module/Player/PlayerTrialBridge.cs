#if UNITY_EDITOR
using System;
using Ember.Core;
using Game.Module;
using UnityEngine;

namespace Game.Player
{
    /// <summary>一次试玩只允许一个持有者注入、自动进局和回收。</summary>
    public static class PlayerTrialBridge
    {
        public static string RequestId { get; private set; }
        public static long Generation { get; private set; }
        public static bool Active => RequestId != null && !_closing;
        public static bool AutoEnterPending { get; private set; }
        public static string ScenePath { get; private set; }
        public static PlayerScheme Scheme { get; private set; }
        public static Vector2? Position { get; private set; }
        public static PlayerDataConfig Storage { get; private set; }
        public static string StorageRoot { get; private set; }
        public static Action StartGameplay { get; private set; }
        public static Func<bool> HasRequest;
        private static bool _closing;
        private static Action<EmberSceneModeSnapshot> _validate;
        private static Action _restore;

        public static bool Owns(long generation) => Active && Generation == generation;

        public static void Configure(string id, string scene, PlayerScheme scheme, Vector2? position,
            PlayerDataConfig storage, string root, Action<EmberSceneModeSnapshot> validate, Action<long> enter)
        {
            if (RequestId != null || !Guid.TryParseExact(id, "N", out _) || validate == null || enter == null)
                throw new InvalidOperationException("试玩身份无效或上轮尚未清理。");
            long generation = ++Generation;
            RequestId = id;
            ScenePath = scene;
            Scheme = scheme;
            Position = position;
            Storage = storage;
            StorageRoot = root;
            _validate = validate;
            AutoEnterPending = true;
            StartGameplay = () =>
            {
                if (!Owns(generation) || !AutoEnterPending || _restore == null) return;
                AutoEnterPending = false;
                enter(generation);
            };
        }

        public static void ValidateLaunch(EmberSceneModeSnapshot snapshot)
        {
            if (RequestId == null && HasRequest?.Invoke() != true) return;
            if (!Active || snapshot?.Mode != EmberSceneMode.Example || HasRequest?.Invoke() != true || _restore != null)
                throw new InvalidOperationException("残留试玩请求或启动模式不匹配。");
            _validate(snapshot);
        }

        public static void Inject(EmberSceneModeSnapshot snapshot)
        {
            ValidateLaunch(snapshot);
            if (Active) _restore = PlayerDataModule.Instance.PushTrialConfiguration(Storage, StorageRoot);
        }

        public static void Cancel()
        {
            _closing = true;
            StartGameplay = null;
            AutoEnterPending = false;
        }

        public static void Clear()
        {
            Cancel();
            _restore?.Invoke();
            _restore = null;
            if (Storage) UnityEngine.Object.DestroyImmediate(Storage);
            RequestId = null;
            _closing = false;
            _validate = null;
            ScenePath = null;
            Scheme = null;
            Position = null;
            Storage = null;
            StorageRoot = null;
        }
    }
}
#endif
