using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.Tilemaps;

namespace Ember.LevelAuthoring.Tests
{
    /// <summary>Play 模式下临时 Sprite 生命周期与加载后刷新的定向用例；不替代真实域重载验收。</summary>
    public sealed class EmberTerrainSpriteLifecyclePlayModeTests
    {
        #region 内部参数
        private GameObject _grid;
        private Tilemap _map;
        private EmberTerrainTile _tile;
        private Texture2D _texture;
        private Sprite _source;
        private Scene _scene;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void BuildMap()
        {
            _grid = new GameObject("PlayModeTerrainGrid", typeof(Grid));
            _grid.GetComponent<Grid>().cellSize = new Vector3(1.5f, .75f, 1);
            var go = new GameObject("PlayModeTerrainMap", typeof(Tilemap), typeof(TilemapRenderer));
            go.transform.SetParent(_grid.transform);
            _map = go.GetComponent<Tilemap>();
            _map.tileAnchor = new Vector3(.2f, .7f, 0);
            _map.SetTile(Vector3Int.zero, _tile);
            _map.SetTile(Vector3Int.right, _tile);
            _map.RefreshAllTiles();
        }

        private static void InvokeSceneLoaded(Scene scene)
        {
            // 处理器是 Runtime 内部实现，私有方法用反射直接调用；不伪造场景加载顺序。
            var method = typeof(EmberTerrainRuntimeLifecycle).GetMethod("OnSceneLoaded", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method, "EmberTerrainRuntimeLifecycle.OnSceneLoaded 必须存在");
            method.Invoke(null, new object[] { scene, LoadSceneMode.Additive });
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [UnitySetUp]
        public IEnumerator Setup()
        {
            _texture = new Texture2D(16, 8);
            _source = Sprite.Create(_texture, new Rect(0, 0, 16, 8), new Vector2(.1f, .8f), 32);
            _tile = ScriptableObject.CreateInstance<EmberTerrainTile>();
            _tile.Configure("playmode", "playmode", new Vector2(1.5f, .75f), new Vector3(.2f, .7f, 0),
                EmberTerrainPhysics.Solid, _source, Color.cyan,
                new[] { new EmberTerrainTile.Rule { required = 1, sprite = _source, quarterTurns = 1, mirrorX = true } });
            BuildMap();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_scene.IsValid() && _scene.isLoaded) yield return SceneManager.UnloadSceneAsync(_scene);
            if (_grid != null) Object.Destroy(_grid);
            if (_tile != null) _tile.ReleaseAllRenderSprites();
            Object.Destroy(_tile);
            Object.Destroy(_source);
            Object.Destroy(_texture);
            yield return null;
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator PlayModeDisableEnableNeverDestroysRenderSprites()
        {
            var rule = _map.GetSprite(Vector3Int.zero);
            var fallback = _map.GetSprite(Vector3Int.right);
            Assert.IsFalse(rule == null || fallback == null, "首次求值应创建临时 Sprite");
            int count = _tile.TempRenderSpriteCount;
            Assert.AreEqual(2, count, "fallback 与规则各一个临时 Sprite");
            _tile.OnDisable();
            _tile.OnEnable();
            // Play 分支用延迟 Destroy；等待一帧确认没有对象被真正销毁。
            yield return null;
            Assert.IsTrue(rule != null, "Play 下禁用不得销毁已交付的临时 Sprite");
            Assert.AreSame(rule, _map.GetSprite(Vector3Int.zero), "Play 下禁用/启用后必须复用同一对象");
            Assert.AreSame(fallback, _map.GetSprite(Vector3Int.right), "Play 下禁用/启用后必须复用同一 fallback 对象");
            Assert.AreEqual(count, _tile.TempRenderSpriteCount, "不得新建或销毁登记项");
        }

        [UnityTest]
        public IEnumerator ReleaseThenRefreshRestoresNewRenderSprites()
        {
            var oldRule = _map.GetSprite(Vector3Int.zero);
            Assert.IsFalse(oldRule == null, "释放前应持有有效临时 Sprite");
            _tile.ReleaseAllRenderSprites();
            // Play 分支 Destroy 在帧末生效，先等一帧再确认对象已死。
            yield return null;
            Assert.IsTrue(oldRule == null, "安全点释放必须真正销毁旧 Sprite");
            Assert.AreEqual(0, _tile.TempRenderSpriteCount, "释放后登记表必须归零");
            Assert.IsTrue(_map.GetSprite(Vector3Int.zero) == null, "只释放不刷新时已铺格保持伪空引用");
            _map.RefreshAllTiles();
            Assert.IsFalse(_map.GetSprite(Vector3Int.zero) == null, "刷新后规则格必须恢复有效 Sprite");
            Assert.IsFalse(_map.GetSprite(Vector3Int.right) == null, "刷新后 fallback 格必须恢复有效 Sprite");
            Assert.AreEqual(2, _tile.TempRenderSpriteCount, "刷新只重建实际使用的缓存组合，不累积");
        }

        [UnityTest]
        public IEnumerator RuntimeSceneLoadedRefreshesTerrainMapAndSkipsOrdinaryMap()
        {
            _scene = SceneManager.CreateScene("TerrainPlayModeSceneLoadedRegression");
            SceneManager.MoveGameObjectToScene(_grid, _scene);
            // 先释放，使处理器成为唯一恢复路径。
            _tile.ReleaseAllRenderSprites();
            yield return null;
            Assert.IsTrue(_map.GetSprite(Vector3Int.zero) == null, "前置：规则格应为伪空引用");
            // 同一场景内放一张纯普通 Tile 图，用于观察是否被无谓地全图刷新。
            var plainRoot = new GameObject("PlainGrid", typeof(Grid));
            SceneManager.MoveGameObjectToScene(plainRoot, _scene);
            var plainGo = new GameObject("PlainMap", typeof(Tilemap), typeof(TilemapRenderer));
            plainGo.transform.SetParent(plainRoot.transform);
            var plainMap = plainGo.GetComponent<Tilemap>();
            var counting = ScriptableObject.CreateInstance<CountingTile>();
            counting.sprite = _source;
            plainMap.SetTile(Vector3Int.zero, counting);
            plainMap.RefreshAllTiles();
            counting.ResetCalls();
            InvokeSceneLoaded(_scene);
            Assert.IsFalse(_map.GetSprite(Vector3Int.zero) == null, "sceneLoaded 处理器必须刷新本次加载场景内的规则图");
            Assert.AreEqual(0, counting.GetTileDataCalls, "纯普通 Tile 图必须跳过，不做全图刷新");
            Object.Destroy(counting);
        }
        #endregion
    }

    /// <summary>测试用普通 Tile：只统计 GetTileData 调用，用于验证“纯普通 Tile 图跳过”。</summary>
    internal sealed class CountingTile : Tile
    {
        internal int GetTileDataCalls;
        internal void ResetCalls() => GetTileDataCalls = 0;

        public override void GetTileData(Vector3Int position, ITilemap tilemap, ref TileData data)
        {
            GetTileDataCalls++;
            base.GetTileData(position, tilemap, ref data);
        }
    }
}
