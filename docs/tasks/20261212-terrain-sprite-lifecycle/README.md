# 20261212-terrain-sprite-lifecycle：修复 Ember 规则地形运行时 Sprite 生命周期缺陷

- 完成日期：2026-12-12（Asia/Shanghai）
- 仓库基线：`ember-unity-framework` `main` @ `21055be9a`；Unity 6000.5.4f1；`Packages/com.ember` 0.32.0
- 验收性质：框架内独立验收（隔离子代理，未参与实施）；消费端 Windward 复验另行安排
- 执行模式：完整多对话（需求 → 方案 → 实施 → 框架内验证 → 独立验收 → 归档）
- 权威契约正文：[terrain-cache-lifecycle.md](../../../Packages/com.ember/Documentation~/maintenance/terrain-cache-lifecycle.md)（B02/B03 历史页保留当轮验收范围并指向该页）

## 1. 问题与结论

**现象**（Windward 实测）：2D 平台关卡的规则地形（视觉层）在编辑器 Play 下按单个 Tile 资源整批透明，Game/Scene 均不可见，Console 无任何 error/warning，同一次 Play 内不恢复，换一次 Play 换成另一批房间；碰撞层正常。

**根因**：`EmberTerrainTile` 把临时渲染 Sprite 缓存为每资产字典，并在 `OnDisable` 中销毁并清空。Tilemap 只在重新求值时再向 Tile 索要 Sprite，销毁后没有任何自愈路径 → 该资产的所有已铺格同时变成伪空引用且永久静默。既有恢复接线只在域重载、Play 状态切换、`sceneLoaded` 三个边界各刷新一次，无法覆盖“刷新之后才发生的销毁”。

**修复（方案 B）**：把销毁收口到唯一安全点——编辑器 `AssemblyReloadEvents.beforeAssemblyReload`，同一回调内先 `ReleaseAllRenderSprites()` 再 `QueueRestore()`（释放与刷新是同一事务的两半）；`OnDisable`/`Configure` 不再销毁已交付引用；移除 `OnEnable` 急切预热，改为 `GetTileData` 惰性创建；运行时永不释放，只保留 `sceneLoaded` 后的刷新。新增入口全部 `internal`（`InternalsVisibleTo` 给 Editor/Tests/PlayModeTests），不新增公开 API。

## 2. 代码与文档改动

| 文件 | 改动 |
| --- | --- |
| `Packages/com.ember/LevelAuthoring/Runtime/EmberTerrainTile.cs` | 删除 `OnDisable` 释放与 `Configure` 清空/预热；新增内部登记表与 `ReleaseAllRenderSprites()`/`PruneDestroyedRenderSprites()`/`TempRenderSpriteCount`；`RenderSprite` 创建即登记；类级契约注释 |
| `Packages/com.ember/LevelAuthoring/Runtime/AssemblyInfo.cs`（新） | `InternalsVisibleTo`：Editor / Tests / PlayModeTests |
| `Packages/com.ember/LevelAuthoring/Editor/EmberTerrainCacheLifecycle.cs` | 新增 `beforeAssemblyReload` 释放 + 同事务 `QueueRestore()`；Play 状态切换追加修剪；一次性扫描逻辑不变 |
| `Packages/com.ember/LevelAuthoring/Runtime/EmberTerrainRuntimeLifecycle.cs` | 仅补契约注释（运行时不释放、只刷新、实例化 Prefab 不在保证范围） |
| `Packages/com.ember/LevelAuthoring/Tests/EmberTerrainCacheLifecycleTests.cs` | 新契约用例：禁用/启用不销毁、释放必须有刷新跟随、N 轮计数有界、`Configure` 不销毁已铺格；保留几何/语义断言 |
| `Packages/com.ember/LevelAuthoring/Tests/PlayMode/`（新） | PlayMode 程序集与用例：play 分支不销毁、释放后须刷新才恢复、`OnSceneLoaded` 回归（含纯普通 Tile 图跳过） |
| `Packages/com.ember/Documentation~/maintenance/terrain-cache-lifecycle.md`（新） | 权威契约页：内容寻址/不可变、唯一安全点、受保证/不受保证矩阵、`Configure` 与草稿语义、内存上界、复现与验证方法 |
| `Packages/com.ember/Documentation~/maintenance/terrain-cache-b02.md`、`b03.md` | 各加一行现行契约指针，历史结论未改写 |

## 3. 验收结果（终判 rev4）

| AC | 结论 | 依据摘要 |
| --- | --- | --- |
| AC01 | **通过** | 3 次 Enter Play（域重载开启）6 格全部非空 + 3 张 Game 截图（6 格清晰、三帧 SHA 一致）；P1 等价失效路径在修复版实做：释放后 6 格立即全空、下一帧仍空、刷新即恢复 |
| AC02 | **通过** | `OnDisable`/`OnEnable` 空实现；EditMode 4/4、PlayMode 3/3 复跑通过，禁用/启用后同对象、无需刷新 |
| AC03 | **通过** | 两组夹具各 3 轮 `tempRenderSpriteCount=1`、全局 `HideAndDontSave` 计数恒定，无累积；P4 实测 `UnloadUnusedAssets` 前后 8→8（不会被自动回收，故必须显式释放） |
| AC04 | **通过** | 干净编译 + 域重载 + `scriptCompilationFailed=False` + Console 0 error/warning |
| AC05 | **通过** | 规则求值/几何/碰撞断言保留并通过；代码 diff 未改 `GetTileData` 的 `data.*` 赋值 |
| AC06 | **部分**（Player 未验，用户明确承接延期） | B02 编辑器域重载有多轮证据；B03 运行时代码零逻辑变化、编辑器 PlayMode 回归通过；Player/Windows 构建未做 |
| AC07 | **通过** | 契约页与 B02/B03 指针；P6 改成“框架夹具实测 + 边界”，矩阵 #3/#11/#14 按证据降级，无夸大 |
| AC08 | **通过** | 改动全在 `Packages/com.ember`；11 项本任务前既有改动保留；无模板/Bump/发布/消费端改动；工程设置已恢复 |

合计：**7 通过（AC01/02/03/04/05/07/08）、1 部分（AC06，用户明确承接延期）、0 失败**。

## 4. 明确延期与未验证项（不得写成已保证）

1. **AC06 / ACC-03**：Player/Windows 构建与 B03 的 Player 场景加载恢复**未验**。用户 2026-12-12 在本会话表示「我去框架项目自会打包处理」，由用户自行承接、延期至消费端 Windward 复验承接。**这不是默认通过**。
2. **P5**：编译失败时是否触发 `beforeAssemblyReload` 未执行，契约页矩阵 #14 仍按“设计推断 + `QueueRestore` 兜底”处理。
3. **ACC-06 残余**：本工程配置实测退出 Play 不触发域重载（故退出无释放、无跨域残留风险）；其他 Unity 版本、其他 Enter Play Mode 组合、Player 运行时未验。
4. **AC01 边界**：P1 是“修复版上调用同一内部释放入口”的等价路径复现，不是旧实现端到端复现（旧实现行为依据源码与 diff）；画面证据为 Game 视图，Scene 视图截图因取景不含地形已删除。
5. Windward 消费端复验、全量测试均未做。

## 5. 复现与验证方法（可重跑）

1. 运行定向用例：EditMode `EmberTerrainCacheLifecycleTests`（4 项）与 `EmberLevelAuthoringTests` 的 5 个铺设/几何用例；PlayMode `EmberTerrainSpriteLifecyclePlayModeTests`（3 项）。
2. 真实域重载：改任一脚本触发编译，确认 `last_compile_*`/`last_domain_reload_after_unix_ms` 推进且 Console 无 error/warning；重载后已铺格 `GetSprite` 应非空且为新对象。
3. Enter Play 取证：如需真实域重载，临时关闭 Enter Play Mode Options（`EditorSettings.enterPlayModeOptionsEnabled = false`），完成后恢复并核对 `ProjectSettings/EditorSettings.asset` 的 SHA-256 与 `git diff`。
4. P1 等价路径：在夹具中对活动 Tilemap 的 Tile 调用 `ReleaseAllRenderSprites()`（internal，反射可调）→ 6 格立即为空且不刷新不复原；`RefreshAllTiles()` 后恢复。
5. 注意事项：进入 Play 前若存在未保存场景，Unity 会弹出保存模态框并阻塞自动化调用；探针场景应独立为唯一活动场景，结束后从磁盘重开工作场景。

## 6. 证据归档

完整证据包：`.utmp/ember-task-archives/20261212-terrain-sprite-lifecycle/`（项目根 `.utmp/` 已被 `.gitignore:13` 忽略，归档下无 Git 跟踪文件；逐文件 SHA-256 已在归档建立时登记）。主要文件：

| 文件 | 用途 | SHA-256 |
| --- | --- | --- |
| `requirements.md` | 需求基线 rev1.1（R01–R07 / AC01–AC08） | `1894D830C2EF92DD783549C115C30C6E6055F18CDA45DBD5EEC6247197990874` |
| `design.md` | 方案 rev1（因果链、D1–D6、安全点、矩阵、实施清单） | `9D97100A33A4823043130CBF1839B373B982FFE7C9890DEDD8867090C601677D` |
| `implementation.md` | 实施 rev4（改动、偏差、静态自检、手动清单） | `09449DC4A62EBAF4CD4FE157372FEB4166C88BACED8BCADB8896B9C5CCCBCF13` |
| `acceptance.md` | 独立验收 rev4（逐项判定、问题表、收束结论） | `1825636BB2DB042269A448785EB9EB981CB15BDB5A18D8E5F3E92C8965A9EA82` |
| `evidence/verification-20261212.md` | 十二轮流验证证据（测试、重载、Enter Play、P4、P6、P1、截图） | `82487131957202C02A2F61BF1AB196F3B232A9AD4BA6DF7DD2B19E3566847F33` |
| `evidence/static-checks.md` | 静态自检（IVT/asmdef/API 面/排除路径） | `A2B20566D936167A094FD89FBF8242A3A495F0DDEB4B3BDE4D8822FF7B4CB643` |
| `evidence/git-status-before.txt` | 开工前 11 项既有未提交改动基线 | `435E1E140B41024E7A5EBF934F4D40D682F8AFE143B0FA50ED69A21C3335A671` |
| `evidence/terrain-play-game.png`（及 `-r2`/`-r3`，三帧同字节） | 3 次 Enter Play 的 Game 视图画面 | `C528386053437DB18B01F3053161DEAA172F75D0FDC8BC6551F6CABE910E716A` |
| `probe/`、`args/`、`mcp_*.py`、`mcp-call.ps1` | 复现用探针脚本与 MCP 调用器 | 见归档内逐文件哈希 |

获取方式：本归档位于项目根 `.utmp/ember-task-archives/`，不随 Git 同步；跨机器共享需按项目约定传递。

## 7. 决策来源与授权边界

- 用户选择：完整模式 + 框架内验收；阶段对话以隔离子代理承载；允许临时关闭 Enter Play Mode Options 取证并恢复；Player/Windows 打包由用户自行处理（延期）。
- 未授权且未执行：提交、发布/打 tag、升级 Windward、模板保存/Bump/部署、全量测试。
- 任务未产生模板、发布或消费端包改动。
