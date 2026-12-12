using System.Collections;
using System.Reflection;
using Ember.LevelAuthoring.Editor;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.Tilemaps;

namespace Ember.LevelAuthoring.Tests
{
    /// <summary>缓存失效与安全点释放的定向用例；真实程序集重载另按 AC01 验收步骤执行。</summary>
    public sealed class EmberTerrainCacheLifecycleTests
    {
        #region 内部参数
        private const int EXPECTED_CACHE_ENTRIES = 2;
        private static readonly FieldInfo CacheField =
            typeof(EmberTerrainTile).GetField("_renderSprites", BindingFlags.NonPublic | BindingFlags.Instance);
        private Scene _scene;
        private Tilemap _map;
        private EmberTerrainTile _tile;
        private Tile _ordinary;
        private Texture2D _texture;
        private Sprite _source;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static void QueueLifecycleRestore()
        {
            // 生命周期调度仍在 Editor 程序集内部；Runtime 的释放/计数入口由 IVT 直接访问。
            var type = typeof(EmberTerrainEditing).Assembly.GetType("Ember.LevelAuthoring.Editor.EmberTerrainCacheLifecycle", true);
            type.GetField("TestIgnoreBusy", BindingFlags.NonPublic | BindingFlags.Static)?.SetValue(null, true);
            type.GetMethod("OnScriptsReloaded", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        }

        private int CacheEntryCount() => ((IDictionary)CacheField.GetValue(_tile)).Count;

        private IEnumerator WaitForSpritesRestored()
        {
            yield return null;
            yield return null;
            double deadline = UnityEditor.EditorApplication.timeSinceStartup + 15;
            while ((_map.GetSprite(Vector3Int.zero) == null || _map.GetSprite(Vector3Int.right) == null)
                && UnityEditor.EditorApplication.timeSinceStartup < deadline)
                yield return null;
        }

        private void AssertGeometryUnchanged(BoundsInt bounds, TileBase[] tiles, Vector2[] vertices, Vector2[] uv,
            Vector2[] ruleVertices, Vector2[] fallbackVertices, Bounds collision, bool dirty, TilemapCollider2D collider)
        {
            Assert.IsFalse(_map.GetSprite(Vector3Int.zero) == null, "规则格应恢复有效临时 Sprite");
            Assert.IsFalse(_map.GetSprite(Vector3Int.right) == null, "fallback 格应恢复有效临时 Sprite");
            Assert.AreEqual(EXPECTED_CACHE_ENTRIES, _tile.TempRenderSpriteCount, "登记表计数不得累积");
            Assert.AreEqual(EXPECTED_CACHE_ENTRIES, CacheEntryCount(), "缓存条目数应与实际使用组合一致");
            CollectionAssert.AreEqual(ruleVertices, _map.GetSprite(Vector3Int.zero).vertices);
            CollectionAssert.AreEqual(fallbackVertices, _map.GetSprite(Vector3Int.right).vertices);
            CollectionAssert.AreEqual(tiles, _map.GetTilesBlock(bounds));
            Assert.AreEqual(bounds, _map.cellBounds);
            Assert.AreEqual(Color.cyan, _map.GetColor(Vector3Int.zero));
            Assert.AreEqual(Matrix4x4.identity, _map.GetTransformMatrix(Vector3Int.zero));
            Assert.AreEqual(new Vector3(1.5f, .75f, 1), _map.layoutGrid.cellSize);
            Assert.AreEqual(new Vector3(.2f, .7f, 0), _map.tileAnchor);
            Assert.AreEqual(7, _map.GetComponent<TilemapRenderer>().sortingOrder);
            Assert.AreSame(_source, _map.GetSprite(new Vector3Int(3, 0, 0)));
            CollectionAssert.AreEqual(vertices, _source.vertices);
            CollectionAssert.AreEqual(uv, _source.uv);
            Assert.AreEqual(dirty, _scene.isDirty);
            if (collider.hasTilemapChanges) collider.ProcessTilemapChanges();
            Physics2D.SyncTransforms();
            Assert.AreEqual(collision, collider.bounds);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [SetUp]
        public void Setup()
        {
            _scene = EditorSceneManager.NewPreviewScene();
            var grid = new GameObject("CacheTestGrid", typeof(Grid));
            SceneManager.MoveGameObjectToScene(grid, _scene);
            grid.GetComponent<Grid>().cellSize = new Vector3(1.5f, .75f, 1);
            var go = new GameObject("CacheTestMap", typeof(Tilemap), typeof(TilemapRenderer), typeof(TilemapCollider2D));
            go.transform.SetParent(grid.transform);
            _map = go.GetComponent<Tilemap>();
            _map.tileAnchor = new Vector3(.2f, .7f, 0);
            _map.GetComponent<TilemapRenderer>().sortingOrder = 7;
            _texture = new Texture2D(16, 8);
            _source = Sprite.Create(_texture, new Rect(0, 0, 16, 8), new Vector2(.1f, .8f), 32);
            _tile = ScriptableObject.CreateInstance<EmberTerrainTile>();
            // 右邻居命中旋转/镜像规则；最右格使用 fallback。Configure 不再预热缓存。
            _tile.Configure("cache", "cache", new Vector2(1.5f, .75f), _map.tileAnchor,
                EmberTerrainPhysics.Solid, _source, Color.cyan,
                new[] { new EmberTerrainTile.Rule { required = 1, sprite = _source, quarterTurns = 1, mirrorX = true } });
            _ordinary = ScriptableObject.CreateInstance<Tile>();
            _ordinary.sprite = _source;
            _map.SetTile(Vector3Int.zero, _tile);
            _map.SetTile(Vector3Int.right, _tile);
            _map.SetTile(new Vector3Int(3, 0, 0), _ordinary);
            _map.RefreshAllTiles();
        }

        [TearDown]
        public void Teardown()
        {
            if (_scene.IsValid()) EditorSceneManager.ClosePreviewScene(_scene);
            if (_tile != null) _tile.ReleaseAllRenderSprites();
            Object.DestroyImmediate(_tile);
            Object.DestroyImmediate(_ordinary);
            Object.DestroyImmediate(_source);
            Object.DestroyImmediate(_texture);
        }

        [Test]
        public void DisableEnableKeepsSameRenderSpritesWithoutAnyRefresh()
        {
            int initial = _tile.TempRenderSpriteCount;
            Assert.AreEqual(EXPECTED_CACHE_ENTRIES, initial, "fallback 与规则各一个临时 Sprite");
            for (int cycle = 0; cycle < 3; cycle++)
            {
                var rule = _map.GetSprite(Vector3Int.zero);
                var fallback = _map.GetSprite(Vector3Int.right);
                Assert.IsFalse(rule == null || fallback == null, "禁用前应持有有效临时 Sprite");
                // OnDisable 不再是释放点，OnEnable 也不再预热；不调用任何刷新或恢复调度。
                _tile.OnDisable();
                _tile.OnEnable();
                Assert.AreSame(rule, _map.GetSprite(Vector3Int.zero), "禁用/启用后必须复用同一对象，无需刷新");
                Assert.AreSame(fallback, _map.GetSprite(Vector3Int.right), "禁用/启用后必须复用同一 fallback 对象");
                Assert.AreEqual(initial, _tile.TempRenderSpriteCount, "不得新建或销毁缓存对象");
            }
        }

        [Test]
        public void ConfigureDoesNotDestroyPaintedRenderSprites()
        {
            var rule = _map.GetSprite(Vector3Int.zero);
            var fallback = _map.GetSprite(Vector3Int.right);
            int count = _tile.TempRenderSpriteCount;
            // 重配已铺设样式：不销毁已交付引用，已铺格保持旧视觉；新几何由调用方显式刷新。
            _tile.Configure("cache", "cache", new Vector2(1.5f, .75f), _map.tileAnchor, EmberTerrainPhysics.Solid,
                _source, Color.cyan,
                new[] { new EmberTerrainTile.Rule { required = 1, sprite = _source, quarterTurns = 1, mirrorX = true } }, 2);
            Assert.AreSame(rule, _map.GetSprite(Vector3Int.zero), "Configure 不得销毁已交付引用");
            Assert.AreSame(fallback, _map.GetSprite(Vector3Int.right), "Configure 不得销毁已交付的 fallback 引用");
            Assert.AreEqual(count, _tile.TempRenderSpriteCount, "Configure 不得新建或销毁缓存对象");
        }

        [UnityTest]
        public IEnumerator SafePointReleaseRequiresImmediateRestoreRefresh()
        {
            var oldRule = _map.GetSprite(Vector3Int.zero);
            var oldFallback = _map.GetSprite(Vector3Int.right);
            Assert.IsFalse(oldRule == null || oldFallback == null, "释放前应持有有效临时 Sprite");
            _tile.ReleaseAllRenderSprites();
            Assert.IsTrue(oldRule == null && oldFallback == null, "释放点必须真正销毁登记对象");
            Assert.AreEqual(0, _tile.TempRenderSpriteCount, "释放后登记表必须归零");
            Assert.AreEqual(0, CacheEntryCount(), "释放后缓存键必须清空");
            Assert.IsTrue(_map.GetSprite(Vector3Int.zero) == null, "只释放不刷新时 Tilemap 保留伪空引用");
            // S1 的同一事务：释放后必须紧接刷新；重复通知应合并，不产生额外扫描。
            QueueLifecycleRestore();
            QueueLifecycleRestore();
            yield return WaitForSpritesRestored();
            Assert.IsFalse(_map.GetSprite(Vector3Int.zero) == null, "规则格应随释放后的刷新恢复");
            Assert.IsFalse(_map.GetSprite(Vector3Int.right) == null, "fallback 格应随释放后的刷新恢复");
            Assert.AreNotSame(oldRule, _map.GetSprite(Vector3Int.zero), "恢复必须由刷新创建新对象");
            Assert.AreEqual(EXPECTED_CACHE_ENTRIES, _tile.TempRenderSpriteCount);
            Assert.AreEqual(EXPECTED_CACHE_ENTRIES, CacheEntryCount());
        }

        [UnityTest]
        public IEnumerator RepeatedReleaseAndRestoreKeepsCacheBounded()
        {
            var bounds = _map.cellBounds;
            var tiles = _map.GetTilesBlock(bounds);
            var vertices = _source.vertices;
            var uv = _source.uv;
            var ruleVertices = _map.GetSprite(Vector3Int.zero).vertices;
            var fallbackVertices = _map.GetSprite(Vector3Int.right).vertices;
            var collider = _map.GetComponent<TilemapCollider2D>();
            collider.ProcessTilemapChanges();
            Physics2D.SyncTransforms();
            var collision = collider.bounds;
            bool dirty = _scene.isDirty;
            for (int cycle = 0; cycle < 3; cycle++)
            {
                _tile.ReleaseAllRenderSprites();
                Assert.AreEqual(0, _tile.TempRenderSpriteCount, "第 " + (cycle + 1) + " 轮释放后必须归零");
                QueueLifecycleRestore();
                yield return WaitForSpritesRestored();
                AssertGeometryUnchanged(bounds, tiles, vertices, uv, ruleVertices, fallbackVertices, collision, dirty, collider);
            }
        }
        #endregion
    }
}
