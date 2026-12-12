using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Ember.LevelAuthoring.Editor
{
    /// <summary>
    /// 脚本域重载重建临时 Sprite 后，让已加载的 Tilemap 重新取得渲染引用。
    /// 现行契约见 Documentation~/maintenance/terrain-cache-lifecycle.md。
    /// </summary>
    [InitializeOnLoad]
    internal static class EmberTerrainCacheLifecycle
    {
        #region 内部参数
        private static TileBase[] _usedTiles = Array.Empty<TileBase>();
#if UNITY_INCLUDE_TESTS
        /// <summary>测试专项：允许在编译/导入期间执行恢复；产品路径不设置。</summary>
        internal static bool TestIgnoreBusy;
#endif
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        static EmberTerrainCacheLifecycle()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            // 唯一释放点：域卸载前回收本域临时 Sprite；同一回调内紧接着排队刷新。
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
        }

        private static void OnBeforeAssemblyReload()
        {
            // 释放与刷新是同一事务的两半：先回收已交付的临时 Sprite，再排队让新域重新求值。
            // 不在此处访问场景；编译失败/重载取消时，同一个 QueueRestore 在当前域兜底刷新。
            foreach (var tile in Resources.FindObjectsOfTypeAll<EmberTerrainTile>())
                tile.ReleaseAllRenderSprites();
            QueueRestore();
        }

        [UnityEditor.Callbacks.DidReloadScripts]
        private static void OnScriptsReloaded()
        {
            QueueRestore();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode && state != PlayModeStateChange.EnteredPlayMode) return;
            // 域重载关闭时登记表跨 Play 会话存活；只剔除被外部销毁的条目，不新建、不销毁。
            foreach (var tile in Resources.FindObjectsOfTypeAll<EmberTerrainTile>())
                tile.PruneDestroyedRenderSprites();
            QueueRestore();
        }

        internal static void QueueRestore()
        {
            // 合并同一轮重载与 Play 通知；不在资产 OnEnable 中访问尚未完成恢复的场景。
            // delayCall 依赖 Inspector 更新；编辑器失焦时也必须完成恢复。
            EditorApplication.update -= RestoreLoadedTilemaps;
            EditorApplication.update += RestoreLoadedTilemaps;
        }

        private static void RestoreLoadedTilemaps()
        {
#if UNITY_INCLUDE_TESTS
            // 测试运行期间切换 Build Profile 会留下永不结束的编译请求；真实门禁保持不变。
            if (!TestIgnoreBusy && (EditorApplication.isCompiling || EditorApplication.isUpdating)) return;
#else
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
#endif
            // 仅在等待就绪期间订阅。扫描前解除，后续帧不会重复遍历场景；不新增每帧扫描。
            EditorApplication.update -= RestoreLoadedTilemaps;

            // 包括 inactive 对象和 Prefab Stage，排除磁盘 Prefab 资产与未加载场景。
            // 每个生命周期边界只扫描一次组件和使用的 Tile 类型，不遍历稀疏 cellBounds。
            foreach (var map in Resources.FindObjectsOfTypeAll<Tilemap>())
            {
                if (EditorUtility.IsPersistent(map) || !map.gameObject.scene.IsValid() || !map.gameObject.scene.isLoaded)
                    continue;
                int count = map.GetUsedTilesCount();
                if (_usedTiles.Length < count) _usedTiles = new TileBase[count];
                int used = map.GetUsedTilesNonAlloc(_usedTiles);
                bool terrain = false;
                for (int i = 0; i < used; i++)
                    if (_usedTiles[i] is EmberTerrainTile) { terrain = true; break; }
                Array.Clear(_usedTiles, 0, _usedTiles.Length);
                // 原生刷新重新求值 TileData；不 SetTile、不改 Grid/Anchor、不保存或标脏场景。
                if (terrain) map.RefreshAllTiles();
            }
        }
        #endregion
    }

}
