using System;
using Cysharp.Threading.Tasks;
using Ember.Basic;
using Ember.Camera;
using Ember.Core;
using Game.Input;
using Game.SceneFlow;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Game.HiddenObject
{
    public sealed class HiddenObjectSceneParticipant : GameSceneParticipant
    {
        #region 编辑器面板参数
        [SerializeField] private HiddenObjectWorldItem _itemPrefab;
        [SerializeField] private CinemachineCamera _virtualCamera;
        [SerializeField] private EmberCameraRegistration _registration;
        #endregion
        #region 外部方法
        public override async UniTask<IGameScenePreparedParticipant> PrepareAsync(GameScenePreparationContext context)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var request = context.Args as HiddenObjectStartRequest ?? throw new InvalidOperationException("缺少合法关卡请求");
            var progress = HiddenObjectProgressModule.Instance;
            if (!progress.CanEnter(request.LevelId, out string reason)) throw new InvalidOperationException(reason);
            var input = await GameInputModule.Instance.WhenReady;
            context.Cancellation.ThrowIfCancellationRequested();
            if (GameInputModule.Instance.Service == null) throw new InvalidOperationException("GameInput未准备完成");
            if (_itemPrefab == null || _virtualCamera == null || _registration == null || GameLauncher.Instance.MainCamera == null)
                throw new InvalidOperationException("场景缺少物品Prefab/虚拟相机/注册器/MainCamera");
            request.Plan.ValidateResources();
            if (!request.TryClaim()) throw new InvalidOperationException("关卡请求尚未确认、已取消或已被领取");
            var plan = request.Plan;
            var root = new GameObject("HiddenObject.PreparedWorld"); root.SetActive(false); SceneManager.MoveGameObjectToScene(root, context.Scene);
            HiddenObjectWorld world = null;
            try
            {
                world = root.AddComponent<HiddenObjectWorld>();
                var items = new HiddenObjectWorldItem[plan.Spawns.Count];
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < items.Length; i++)
                {
                    context.Cancellation.ThrowIfCancellationRequested();
                    items[i] = Instantiate(_itemPrefab, root.transform); items[i].Configure(plan.Spawns[i], plan.Items[plan.Spawns[i].ItemIndex],plan.Spawns[i].MotionPadding,plan.EffectRecipe.Limits,plan.EffectRecipe);
                    if (i % 64 == 63) await UniTask.Yield();
                }
                context.Cancellation.ThrowIfCancellationRequested();
                world.Prepare(HiddenObjectModule.Instance.PrepareSession(plan), items, _virtualCamera, _registration, watch.Elapsed.TotalMilliseconds, request.Id,presentation:request.Presentation);
                root.AddComponent<HiddenObjectPerformance>().Configure(world.Session,world.InstantiateMilliseconds);
                return new Prepared(world);
            }
            catch { if (world != null) world.Release(); Destroy(root); throw; }
        }
        #endregion
        #region 内部方法
        private sealed class Prepared : IGameScenePreparedParticipant
        {
            private HiddenObjectWorld _world;
            internal Prepared(HiddenObjectWorld world) { _world = world; }
            public void Start() { if (_world == null) throw new ObjectDisposedException("world"); _world.StartSession(); }
            public void Dispose() { if (_world == null) return; _world.Release(); Destroy(_world.gameObject); _world = null; }
        }
        #endregion
    }
}
