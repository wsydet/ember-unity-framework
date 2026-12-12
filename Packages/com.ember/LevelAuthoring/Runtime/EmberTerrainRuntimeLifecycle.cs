using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace Ember.LevelAuthoring
{
    /// <summary>
    /// 场景反序列化结束后恢复不可序列化的地形渲染引用，早于场景内 Start。
    /// 运行时不释放任何临时 Sprite：临时 Sprite 的所有权与唯一释放点都在编辑器脚本重载边界。
    /// 本类只负责 SceneManager.sceneLoaded 后的刷新；运行时实例化/流式构建的 Prefab 房间
    /// 从未经过该回调，不在保证范围，调用方须自行调用 Tilemap.RefreshAllTiles()。
    /// 契约与边界见 Documentation~/maintenance/terrain-cache-lifecycle.md。
    /// </summary>
    internal static class EmberTerrainRuntimeLifecycle
    {
        #region 内部参数
        private static readonly List<Tilemap> Maps = new();
        private static TileBase[] _usedTiles = Array.Empty<TileBase>();
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            // Domain Reload 关闭时也保持单次订阅；不依赖业务 GameInit 或 Scope。
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // 只刷新本次加载场景；不释放任何缓存，其他已加载场景的格子因此不会被连带打空。
            foreach (var root in scene.GetRootGameObjects())
            {
                root.GetComponentsInChildren(true, Maps);
                foreach (var map in Maps)
                {
                    int count = map.GetUsedTilesCount();
                    if (_usedTiles.Length < count) _usedTiles = new TileBase[count];
                    int used = map.GetUsedTilesNonAlloc(_usedTiles);
                    bool terrain = false;
                    for (int i = 0; i < used; i++)
                        if (_usedTiles[i] is EmberTerrainTile) { terrain = true; break; }
                    Array.Clear(_usedTiles, 0, _usedTiles.Length);
                    if (terrain) map.RefreshAllTiles();
                }
                Maps.Clear();
            }
        }
        #endregion
    }
}
