# 规则地形临时 Sprite 生命周期契约

2026-12-12。归属：框架 LevelAuthoring（Runtime + Editor + Tests）。本页是现行生命周期契约的唯一权威正文；
[B02](terrain-cache-b02.md) 与 [B03](terrain-cache-b03.md) 保留当轮历史验收结论，不再各自描述现行实现。

本契约替代 B02 时期“`OnDisable` 释放临时 Sprite”的做法；B03 的 Player 场景加载刷新不受影响。

## 契约摘要

- **内容寻址、不可变**：`EmberTerrainTile` 生成的渲染 Sprite 以 `(源 Sprite, 转角, 镜像, cellSize, anchor)` 为键，
  每个资产实例内同一组合只创建一个对象并复用。临时对象使用 `HideAndDontSave`，不随场景/Prefab 序列化。
- **已交付引用不销毁**：`GetTileData` 是临时 Sprite 交给 `Tilemap` 的唯一出口。任何已经交付给 Tilemap 的引用
  都不得在 `OnDisable`、`Configure` 或 Player 运行期被销毁——这是原缺陷“按 Tile 资源整批透明且静默”的直接原因。
- **唯一释放点**：编辑器 `AssemblyReloadEvents.beforeAssemblyReload`。它在 Unity **进入 Play** 与**脚本重载**
  发生域重载之前触发；本轮实测该工程配置下**退出 Play 不触发域重载**，因此退出路径不发生释放
  （其他 Unity 版本/Enter Play Mode 组合未验证）。释放后**同一回调内立即**排队一次刷新（`QueueRestore`）；
  释放与刷新是同一事务的两半，不允许只释放不刷新。`ReleaseAllRenderSprites()` 在测试/探针中可直接调用以验证契约。
- **运行时不释放**：`EmberTerrainRuntimeLifecycle` 只负责 `SceneManager.sceneLoaded` 之后的刷新，从不销毁缓存。
- **无公开 API 变化**：释放、修剪与计数入口全部为 `internal`
  （`ReleaseAllRenderSprites()`、`PruneDestroyedRenderSprites()`、`TempRenderSpriteCount`），
  通过 `InternalsVisibleTo` 提供给 `Ember.LevelAuthoring.Editor`、`Ember.LevelAuthoring.Tests`、
  `Ember.LevelAuthoring.PlayModeTests`，消费端无需也不会调用它们。
- **无新增日志**：正常路径不写 `Console`，也不新增每帧全场扫描或稀疏 `cellBounds` 遍历。
- **刷新仍是原生 `Tilemap.RefreshAllTiles()`**：重新求值 `GetTileData`，不 `SetTile`、不改 Grid/Anchor、
  不保存或标脏场景；占格、TileBase、颜色、矩阵、flags、排序与碰撞语义不变。

## 生命周期与安全点

| 时机 | 行为 |
| --- | --- |
| 资产 `OnEnable` | 空实现。不再为每条规则急切预热；临时 Sprite 只在 `GetTileData` 首次需要时惰性创建。 |
| 首次 / 邻域变化后的 `GetTileData` | 命中非空缓存即复用；否则创建并登记。 |
| `OnDisable` | 空实现。**不是**释放点；已铺格继续持有原对象。 |
| `Configure` | 只更新序列化字段，不清空缓存、不预热。旧条目按内容寻址仍然有效。 |
| `beforeAssemblyReload`（Editor） | 域重载前枚举本域已加载的地形资产与草稿实例，逐个 `ReleaseAllRenderSprites()`，随后立即 `QueueRestore()`。本轮实测该配置下退出 Play 不触发域重载，故退出路径不执行本行（见矩阵 #3）。 |
| `EnteredPlayMode` / `EnteredEditMode`（Editor） | 先 `PruneDestroyedRenderSprites()`（只剔除被外部销毁的登记项），再排队刷新；域重载关闭时缓存跨 Play 会话复用。 |
| `DidReloadScripts`（Editor） | 排队刷新。新域由它完成重载后的第一次一次性扫描。 |
| `SceneManager.sceneLoaded`（Runtime） | 只刷新本次加载场景根下的 Tilemap；不释放、不影响其他已加载场景。 |

安全点（释放不会破坏现存引用，因为所有现存引用随后必然被重新求值）：

- **S1** 编辑器脚本重载边界：释放后同一回调内排队，新域 `DidReloadScripts` 或当前域兜底刷新完成重新求值。
- **S2** 未来任何“显式重建”入口必须自带同一函数内的刷新，否则不得释放。

禁止销毁的时机：

- **U1** 一般的 `OnDisable`（无法区分域卸载、资产卸载/重导入、被 `Destroy`）。
- **U2** 任何 Tilemap 已取到引用的时刻（不能靠枚举活动 Tilemap 判定）。
- **U3** Player 运行期（没有跨域重载增长问题，释放只会带来失效风险）。
- **U4** `Configure` 作用于已铺格样式（旧对象内容仍然正确；需要立刻呈现新几何时由调用方显式刷新）。
- **U5** 外部强制卸载源纹理/图集（见下文边界）。

## 受保证 / 不受保证

前提：地形通过 `EmberTerrainTile` 铺设；Tilemap 位于已加载的、通过 `SceneManager` 正常加载的场景或 Prefab Stage；
源纹理/图集没有被外部强制卸载。

| # | 路径 | 结论 | 说明 |
| --- | --- | --- | --- |
| 1 | 编辑器 Enter Play，域重载开启 | 受保证 | `beforeAssemblyReload` 释放 → 新域重建 → `EnteredPlayMode` 一次性扫描 + 刷新，首次读取前完成。 |
| 2 | 编辑器 Enter Play，域重载关闭（本仓库默认配置） | 受保证 | 不释放、缓存跨会话复用；场景重载后的新 Tilemap 由 `EnteredPlayMode` 与 `sceneLoaded` 刷新补齐。 |
| 3 | 编辑器 Exit Play（两种配置） | 该工程配置实测：退出不触发域重载、不释放；其他配置未验证 | 本轮（进入 Play 触发域重载的配置）实测退出 Play **不触发域重载**：`last_domain_reload_after` 120 秒未推进、Sprite 标识跨 Play/退出连续，因此退出时不发生释放，也不存在“退出时延迟 `Destroy` 跨域残留”的场景；`EnteredEditMode` 仍执行修剪与排队刷新，编辑期继续复用同一批 Sprite。域重载关闭（本仓库默认）本就无退出重载；其他 Unity 版本/Enter Play Mode 组合、Player 与“退出伴随编译/重载”未测，不作为全配置保证。 |
| 4 | Player 首场景加载 | 受保证 | B03 的 `sceneLoaded` 回调内刷新，早于场景内 `Start` 与首次渲染；`Awake` 内提前查询不在保证范围。 |
| 5 | additive 场景加载（编辑器 Play 与 Player） | 受保证 | 每个 `sceneLoaded` 刷新本次加载场景，前一批场景不受影响。 |
| 6 | additive 场景卸载 | 受保证（以“不失效”形式） | 卸载本身不需要刷新；不再有 `OnDisable` 释放，其他仍加载场景中引用同一资产的格子不会被连带打空。 |
| 7 | 运行时 `Instantiate` 含规则地形的 Prefab / 流式房间 / Addressables 实例化 | **不受保证** | 无 `sceneLoaded`，Sprite 槽天然为 null。调用方须在实例化完成后显式调用 `Tilemap.RefreshAllTiles()`；框架不新增入口。 |
| 8 | 复制/克隆已加载场景内的 Tilemap（`Object.Instantiate`） | **不受保证** | 同 #7。 |
| 9 | `Configure` 重配已铺格样式 | 不会变透明；不自动呈现新几何/新规则 | 旧 Sprite 保持有效；需要立刻生效时调用方显式刷新。 |
| 10 | 编辑器草稿实例（预览板 / Inspector 草稿）与 Prefab Stage | 受保证 | 草稿的临时 Sprite 属草稿自己的登记；草稿销毁后延迟到下一次重载边界回收。Prefab Stage 由 Editor 一次性扫描覆盖。 |
| 11 | SpriteAtlas 打包的源 Sprite | 渲染/UV 路径未在本轮实测 | 临时 Sprite 用 `source.texture`（图集页）与源 UV 创建并强引用图集页；设计上在其存活期间图集页不会被卸载，但本轮未用真实 SpriteAtlas 资源验证（B03 亦记录该路径未覆盖，工程 SpritePackerMode=Disabled）。 |
| 12 | 源纹理/图集被强制卸载（`AssetBundle.Unload(true)`、`Resources.UnloadAsset(源图/图集)`、外部加载器释放） | **不受保证** | 临时 Sprite 的纹理会失效 → 透明且静默。这是 B03“自定义加载器”边界收窄后的剩余加载器风险。 |
| 13 | Play 中脚本热重载 | **不受保证**（框架既有边界） | `EmberPlayReloadGuard` 明确不支持并退出 Play；本契约不扩这条。 |
| 14 | 编译失败导致“未发生重载” | 设计推断；以 P5 未执行为前提 | 若失败编译触发了 `beforeAssemblyReload` 且已释放，同一回调的 `QueueRestore()` 在当前域兜底刷新；但 P5（失败编译是否触发该回调）本轮未执行，故该兜底未取得实证，不写成已保证。 |
| 15 | 长时间编辑器会话（域重载关闭）+ 大量草稿/重配 | 有界但会累积 | 只在重载边界回收，上界 = 期间创建的组合数；不新增每帧扫描。 |

### 编辑器 Play 下的 `EditorSceneManager.LoadSceneAsyncInPlayMode`（P6：框架夹具实测）

Windward 在编辑器 Play 下用 `EditorSceneManager.LoadSceneAsyncInPlayMode` 加载 additive 房间
（`WindwardRoomChapterParticipant.cs:98-101`；Player 下走 `SceneManager.LoadSceneAsync`）。

2026-12-12 框架夹具实测（Unity 6000.5.4f1，编辑器 Play，临时 additive 探针场景，加载后不手动刷新）：

- 该 API **会触发** `SceneManager.sceneLoaded`：观测到 `spyLoaded=[ProbeSceneA:Additive]`，随后加载 B 时
  记录到 A、B 两个 additive 场景。
- 加载完成、未做任何修复性刷新时，A 的 6 格 `GetSprite` **全部非空**（`nulls=0`）。
- A 与 B 共享同一 Tile 资产时，两场景格子均非空且共享同一 Sprite 标识。
- `UnloadSceneAsync(B)` 后 A 的格子仍为同一批有效 Sprite（`nulls=0`，Sprite 标识不变）：
  additive 卸载不会连带打空其他已加载房间。

适用边界（不要把实测范围扩大）：

- 以上仅为**编辑器 Play 的 additive 加载路径**、框架夹具的结果；Windward 消费端、Player/Windows 构建与
  其他加载器（Addressables、自建 AssetBundle、运行时实例化 Prefab）本轮均未复验，仍按 #7/#8/#12 处理。
- 因此本页把“编辑器 Play 下由 `EditorSceneManager.LoadSceneAsyncInPlayMode` 加载的 additive 场景”
  归入受保证 #5 的实测范围；Player 侧仍沿用 B03 的历史验收口径，本轮未新增 Player 证据。

复验方法：Play 中记录该 API 返回值与 `SceneManager.sceneLoaded` 是否收到对应场景，加载后**先**读取房间内
规则格 `GetSprite` 与截图，再做任何辅助诊断。

## 源纹理/图集强制卸载（U5）

框架不控制外部对源纹理或图集页的强制卸载。此时临时 Sprite 仍然存在、`GetSprite` 仍然非空，
但采样到的纹理已失效，表现为透明或错误内容，且 Unity 不报 missing asset。此类加载器（AssetBundle `Unload(true)`、
`Resources.UnloadAsset`、自建资源释放）不在保证范围；消费端需要保活源纹理，或在该释放发生后重新加载并显式刷新 Tilemap。

## `Configure` 与草稿实例

- `Configure` 只做参数校验与字段赋值，**不再**清空缓存或重建预热。
- 旧缓存键仍指向内容正确的对象，因此改动 `cellSize`/`anchor` 后已铺格不会突然透明；新几何要等调用方显式刷新
  （例如规则 Inspector 的“应用规则草稿到源资产”会刷新已打开场景的 Tilemap）。
- 编辑器草稿（`EmberTerrainRulePreview` 预览板、`EmberTerrainTile` Inspector 草稿）通过 `Instantiate`/`CreateInstance`
  + `HideAndDontSave` 创建，拥有独立登记表。由于不再预热，草稿通常不分配任何临时 Sprite；
  若草稿经 `GetTileData` 创建过对象，这些对象随草稿实例延迟到下一次重载边界回收。

## 内存上界

- 每域临时 Sprite 数 = 该域内实际渲染过的不同 `(源 Sprite, 转角, 镜像, cellSize, anchor)` 组合数
  （发布后、重配前才会随 `Configure` 改变）。
- 编辑器会话内未被重载覆盖的资产卸载/草稿对象会延迟到下一次重载边界回收；
  上界 = 这段期间创建的组合数，不随 Play 次数累积。
- `EnteredPlayMode` / `EnteredEditMode` 会修剪已被外部销毁的登记项；不新增每帧扫描。

## 复现与验证

### 自动用例

- EditMode `Ember.LevelAuthoring.Tests.EmberTerrainCacheLifecycleTests`：
  - `DisableEnableKeepsSameRenderSpritesWithoutAnyRefresh`：`OnDisable → OnEnable` 后不刷新，断言仍是同一对象且计数不变（AC02）。
  - `SafePointReleaseRequiresImmediateRestoreRefresh`：显式释放后旧 Sprite 必须为 null、已铺格短暂为伪空引用，
    随后一次刷新恢复非空并回到预期条目数（替代旧的“OnDisable 必须释放”断言）。
  - `RepeatedReleaseAndRestoreKeepsCacheBounded`：3 轮释放 + 刷新，计数稳定、几何/语义断言保持（AC03/AC05）。
- PlayMode `Ember.LevelAuthoring.PlayModeTests.EmberTerrainSpriteLifecyclePlayModeTests`：
  真实 `Destroy` 分支下禁用/启用不销毁；释放后必须刷新才恢复；`EmberTerrainRuntimeLifecycle.OnSceneLoaded`
  刷新规则图、跳过纯普通 Tile 图；`LogAssert.NoUnexpectedReceived()` 保证无新增 Console 输出。

### 真实域重载（AC01）

1. 记录 `ProjectSettings/EditorSettings.asset` 基线与 SHA-256，确认 `m_EnterPlayModeOptionsEnabled`、`m_EnterPlayModeOptions` 原值。
2. 在 Unity 中临时 `EditorSettings.enterPlayModeOptionsEnabled = false`（保留 `enterPlayModeOptions` 原值），
   确认文件改动只涉及该行；不要手改 YAML（Unity 运行时可能覆写）。
3. 连续 ≥3 次 Enter Play，至少一次真实域重载（程序集 MVID 变化）。每次**先读取已占格 `GetSprite`、再截图**，
   不做任何修复性刷新；记录 `beforeAssemblyReload` / `EnteredPlayMode` 时间戳与 `TempRenderSpriteCount`。
4. 恢复设置并逐项核对 SHA-256、`git diff` 与 `git status` 回到基线；未确认恢复前不能把 AC01 记为通过。

### 手动探针

| 探针 | 目的 | 判读 |
| --- | --- | --- |
| P1 | 证明“销毁时存在活动 Tilemap 且无后续刷新”的等价失效路径 | 旧实现应读到三帧持续 null；新实现不再发生销毁。 |
| P2 | 真实域重载时序与程序集 MVID 变化 | `beforeAssemblyReload` 早于 teardown；3 次 Play 全部非空。 |
| P4 | `HideAndDontSave` 是否会被 `UnloadUnusedAssets` 回收（**已执行：8→8**） | 关闭探针场景（移除全部 Tilemap 引用）后调用 `Resources.UnloadUnusedAssets()`：隐藏 Sprite 计数 8→8（未被回收，地形资产仍 loaded）→ “必须显式释放”的前提成立。 |
| P5 | 编译失败时 `beforeAssemblyReload` 是否触发（**本轮未执行**） | 若触发，依赖同一回调内 `QueueRestore()` 兜底；未执行前不得把 #14 写成已保证。 |
| P6 | `EditorSceneManager.LoadSceneAsyncInPlayMode` 是否触发 `sceneLoaded` | **已实测：会触发**（框架夹具，编辑器 Play additive）；加载后 6 格非空、卸载 B 后 A 保持同一批有效 Sprite。Windward/Player 未复验。 |

P5 本轮仍未执行：影响矩阵 #14 的可信度，只保留为待验证前提，不写成已保证；
P4 已执行（8→8），支持“必须显式释放”的前提（见上表）。

## 相关文件

- `Runtime/EmberTerrainTile.cs`：内容寻址缓存、登记表、释放/修剪/计数。
- `Runtime/EmberTerrainRuntimeLifecycle.cs`：`sceneLoaded` 后刷新，不释放。
- `Editor/EmberTerrainCacheLifecycle.cs`：`beforeAssemblyReload` 释放 + 同事务排队；一次性扫描刷新。
- `Runtime/AssemblyInfo.cs`：`InternalsVisibleTo`（Editor / Tests / PlayModeTests）。
- `Tests/EmberTerrainCacheLifecycleTests.cs`、`Tests/PlayMode/EmberTerrainSpriteLifecyclePlayModeTests.cs`：上述用例。
