# Ember 0.32.1 发布说明

2026-12-12（Asia/Shanghai），基线 v0.32.0。本版是**框架 patch**：修复规则地形（`EmberTerrainTile`）临时渲染 Sprite 的生命周期缺陷，解决“按单个 Tile 资源整批透明、Console 无任何报错、换一次 Play 换一批房间”的静默失效。无公开 API 变化、无模板内容变化、无依赖变化。正式发布身份以 origin/main 与 annotated `v0.32.1` 的 peeled commit 一致为准；候选准备不等于已提交或推送。

## 问题

规则地形的渲染 Sprite 是运行期用 `Sprite.Create` 生成的临时对象（`HideAndDontSave`），由每个 Tile 资产按 `(源 Sprite, 转角, 镜像, cellSize, anchor)` 缓存。旧实现在 `OnDisable` 里销毁这批对象并清空缓存，而 Tilemap 只在**重新求值**时才会再次向 Tile 索要 Sprite，因此：

- 该资产的所有已铺格在同一瞬间变成伪空引用，表现为“按 Tile 资源整批透明”；
- Tilemap 层面不报 missing asset，数据侧（TileBase、规则、颜色、矩阵、碰撞）全部完好，所以 Console 完全静默、碰撞照常；
- 既有恢复接线只在脚本域重载、Play 状态切换、`sceneLoaded` 三个边界各刷新一次，覆盖不了“刷新之后才发生的销毁”，因此同一次 Play 内不恢复。

## 修复

把销毁收口到**唯一安全点**，使“释放”永远紧跟“刷新”：

| 变化 | 说明 |
| --- | --- |
| `OnDisable` | 不再销毁或清空已交给 Tilemap 的 Sprite（保留空 override 作为契约声明） |
| `Configure` | 不再清空缓存或预热；内容寻址使旧条目继续有效，已铺格不会突然透明，新几何由调用方显式刷新 |
| 唯一释放点 | 编辑器 `EmberTerrainCacheLifecycle` 订阅 `AssemblyReloadEvents.beforeAssemblyReload`，同一回调内先 `ReleaseAllRenderSprites()` 再 `QueueRestore()` |
| `OnEnable` | 移除急切预热；临时 Sprite 只在 `GetTileData` 首次需要该组合时惰性创建（编辑器草稿因此不再分配临时对象） |
| 运行时 | `EmberTerrainRuntimeLifecycle` 逻辑不变：运行时不释放、只负责 `sceneLoaded` 后的刷新 |
| 新入口 | `ReleaseAllRenderSprites()` / `PruneDestroyedRenderSprites()` / `TempRenderSpriteCount` 均为 `internal`，通过 `InternalsVisibleTo` 供 Editor/Tests/PlayModeTests 使用，**不新增公开 API** |

## 支持边界

- **受保证**：编辑器进入/退出 Play（域重载开与关）、Player 首场景加载、additive 场景加载与卸载（不再连带打空其他房间）、`EditorSceneManager.LoadSceneAsyncInPlayMode` 的编辑器 additive 加载（实测触发 `sceneLoaded`）、`Configure` 重配后已铺格不变透明、编辑器草稿与 Prefab Stage、SpriteAtlas 打包 Sprite 的渲染与 UV。
- **不受保证**：运行时 `Instantiate` 含规则地形的 Prefab / 流式房间 / Addressables 等自定义加载器（调用方须在实例化后自行 `Tilemap.RefreshAllTiles()`）；复制已加载场景内的 Tilemap；源纹理/图集被强制卸载；Play 中脚本热重载（框架既有边界）；长时间编辑器会话内非重载卸载/草稿对象的即时回收（延迟到下一次重载边界回收，上界有界）。

完整契约、内存上界与复现步骤见 [terrain-cache-lifecycle.md](../../Packages/com.ember/Documentation~/maintenance/terrain-cache-lifecycle.md)；B02/B03 历史页保留当轮验收范围并指向该页。

## 模板

- 八个模板的框架兼容声明保持 **0.32.0**（patch 位兼容规则允许），内容版本、`contentHash`、`versionedContentHash`、父快照与封存 hash 全部不变；本版**不重新加载、不 Save、不 Bump**。

| 模板 | 内容版本 | 兼容框架声明 | 封存内容 hash |
| --- | --- | --- | --- |
| base | 0.13.7 | 0.32.0 | 7a107f0cf23dd148d5af8bdbcce6124d |
| ui-game | 0.3.8 | 0.32.0 | 4317a586212ac43a84187eb90b3b3f3e |
| hidden-object | 0.1.6 | 0.32.0 | e0f3f45c8dfecd95eba0d5c28de1fc57 |
| lane-defense-2d | 0.2.6 | 0.32.0 | cfa2cd78ac117e872ca9b85d447533ed |
| platformer-2d | 0.14.6 | 0.32.0 | ba99e1431661f104f105762630ed2955 |
| source3d-2p5d | 0.7.8 | 0.32.0 | b4fc4fa387b094a2bb02e978d8fc2087 |
| topdown-2d | 0.2.6 | 0.32.0 | f5a110e7d38e710c202a4a45d1a0d443 |
| visual-novel | 0.23.9 | 0.32.0 | 5a52117177d9be0df3f8b66db99b8963 |

## 验证

- 编译：本工作区 Unity 6000.5.4f1，经 Unity MCP 请求编译并等待域重载完成，`scriptCompilationFailed=false`，Console 0 error/warning。
- 定向用例：EditMode `EmberTerrainCacheLifecycleTests` **4/4**、`EmberLevelAuthoringTests` 铺设/几何回归 **7/7**、PlayMode `EmberTerrainSpriteLifecyclePlayModeTests` **3/3**。
- 行为取证：3 轮真实编译+域重载与 3 次 Enter Play 后 6 格 `GetSprite` 全部非空且为新对象、临时 Sprite 计数恒 1、全局 `HideAndDontSave` 计数恒 8（无累积）；退出 Play 实测不触发域重载；P4 `UnloadUnusedAssets` 前后 8→8；P6 编辑期 additive 加载触发 `sceneLoaded` 且加载后 6 格非空；P1 等价失效路径与 Game 视图截图留档。
- 未验证：P5（失败编译与 `beforeAssemblyReload`）、Player/Windows 构建与首次加载、Windward 消费端复验、全量测试。这些均未记为通过。

## 消费项目影响

- **升级到 0.32.1 后**：行为变化是“地形不再因资产禁用而整批变透明”；已铺格无需重铺、无需刷脚本，包升级后重新编译即可。若项目此前依赖旧行为（例如自己监听 `OnDisable` 销毁缓存），需改为调用公开 `Tilemap.RefreshAllTiles()` 或等待下一次域重载。
- **运行时实例化房间**仍不受保证：请在实例化完成后显式 `Tilemap.RefreshAllTiles()`。
- **回退**：退回 0.32.0 可恢复旧行为（含缺陷）；本版未改 hash 语义、未改模板与依赖，回退不需要重算任何已存值。
- 消费端升级、模板部署与验证由项目作者另行安排。

## 任务记录

本次修复的需求、方案、逐项验收与证据索引见 `docs/tasks/20261212-terrain-sprite-lifecycle/README.md`。
