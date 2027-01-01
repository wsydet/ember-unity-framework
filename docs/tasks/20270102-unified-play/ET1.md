# ET1 · Ember 编辑器外骨骼与会话接口

2027-01-02 · 供 Windward WTL 接入核对。框架仓 main，Unity 6000.5.4f1，活动模板 platformer-2d 0.14.14，本工程已通过项目中心重新签收原扩展组合。交付版本为 [com.ember 0.38.0](../../dev/release-0.38.0.md)，与转场系统同版。合并回归包含本任务三项 EditMode 测试，均通过。

读取时 Windward 位于 98685ba5a113980cff40636974db9c8696fbfd2d，WT1 有并行改动。清单、锁文件和缓存仍为 v0.37.17，锁定 c4344b6fd5c635123a2bbb2a08a1e0f563fc52ec。该 tag 到框架基线间 LevelAuthoring 无差异。联调前须另获授权交付并解析含本次源码的包，逐项核对实际来源和接口。未修改消费仓、包缓存、模板或部署状态。

## 所有权与兼容边界

- 原 AttachGame 在 EmberGameAttachment 中固定房间与玩家引用。任一引用失效都会影响 Live，原接线随解绑释放。旧消费者仍可按绑定请求 ID 调用 Stop。
- 原独立制作工具的 SwitchRoom 需要暂停、同适配器、同关卡、同槽，且拒绝附着模式。保留这条限制。统一试玩由项目选择起点、初始能力与隔离存档，再走正式游戏入口。框架不创建第二个房间图、角色或恢复流程。
- 游戏负责实例、驻留、碰撞与伤害。项目 Editor 适配层把游戏事件送入制作工作区。关闭接线只释放编辑资源。项目保存、卸载和复活仍归游戏。

## WTL 前置条件 · Windward 升级后须重新签收

**在完成下列检查前，暂不启动 WTL。** Ember 本机的签收仅适用于本工程。Windward 原先的 7 项绑定与 v0.37.17 匹配，无法代表升级后的授权。

1. 另获授权后交付并接入包含 ET1 的 Ember 包，确认 Windward 实际解析的版本和源码，等待 Unity 编译与域重载完成。
2. 在 Windward 的 **Ember → 项目中心 → 扩展组合** 中保留原有蓝图、关卡制作、房间地图组合和关卡试玩，尤其保留 `ember.level.room-graph`。执行“预览绑定与 Skill”，审查差异后“确认保存项目组合”。不得复制框架工程的组合或手改哈希。单为重新签收无需重新部署模板。
3. 重读 Windward 自身配置和 Resolve 结果。按原组合确认 4 个显式项、共 7 个有效绑定，无依赖问题，检查工作台与项目试玩入口可用。记录实际包、模板身份、绑定及 Console。双方任务均交齐后再按授权启动 WTL。

## WTL 接入与复验清单

1. 对照 WT1 最终回交复核 WindwardCanvasStudio、PlayRoom、MakingTicket 与 MakingWorld.Switch。原房和有改稿的试玩均用正式运行时。在隔离会话内载入覆盖，失败时保留原稿并显示原因。检查正式数据、个人存档和试跳点重试。
2. 调整 WindwardAttachedGame 的观察与离场处理。死亡、恢复、玩家短暂缺席不能触发整场 Leave。按真实驻留集合预备，过门回调跨帧后重新核对实例和代次。房间未成为当前时保持 CanReadWhitebox 保护。
3. 由项目从真实危险区域生成语义和颜色。四窗中核对首次进入、往返两轮、连续死亡及跨房重生的 Game 与画布，普通地形保持原色，伤害仍生效。检查切回美术、退出和重进时原渲染状态。
4. 用相同机器、场景、路线与采样条件，对照正式 Play、冷切和预热往返。记录门前后逐帧峰值、P95、GC、项目加载与碰撞扫描、网格、工作台绑定和实际绘制。按项目预算判断，框架示例不能代替该结论。
5. 核对 Windward 的 Player 编译图与可用构建产物，确认编辑工具、草稿入口和调试资源未进入成品。将实际包来源、WT1 修订、各项结果、失败首帧和堆栈回传 ET1 主对话。联合验收由 Windward 牵头，本轮未启动。

## 公开接口及调用顺序

完整 C# 示例见[随包接入手册](../../../Packages/com.ember/Documentation~/manual/level-attached-game.md)。另有[可执行双房示例](../../../Packages/com.ember/LevelAuthoring/Tests/EmberAttachedSessionTests.cs)。入口位于 Ember.LevelAuthoring.Editor，房间和会话类型在其 Editing 命名空间。只从 Editor 主线程调用。

| 游戏事件 | 框架调用与结果 |
| --- | --- |
| 正式运行时就绪 | EmberLevelTrialSession.BeginGame(sessionId) 返回 EmberAttachedSession，保存对象引用。Active 已为真，Making 可能为空。与旧 AttachGame 互斥 |
| 驻留房预备就绪 | game.Prepare(key, slot, instance, generation, revision) 返回 EmberPreparedRoom。传原始 N 格式 GUID，返回的 Slot 带 live- 前缀。保留 Key、RoomInstance、Generation、Version。此时不创建窗口绑定 |
| 游戏确认当前房与玩家 | game.Activate(room, world) 返回新的 EmberMakingSession。每次给新 world、隔离 store 与唯一请求 ID。先核验实例、版本、草稿及 Verify 的文档副本，再释放旧房、挂接新画布、恢复显示并发出 Started |
| 死亡、恢复中 | game.Suspend(owner, generation) 撤销编辑、暂停与输入，保留 White 和画布。工作台上下文 PlayerFeet 为空。捕获的是 owner.PlayerGeneration，与房间代次不同 |
| 同房复活 | world.Player 返回新引用后 game.Resume(owner, generation) 复核并重新跟踪。成功挂起及恢复均递增玩家代次，产生 Phase 通知。同步调用可省略代次。异步须提前捕获绑定及代次，返回 false 时丢弃过期通知 |
| 跨房复活或切换 | 游戏完成交接后直接 Activate 目标。此前已卸载的同名房须增加正整数代次，迟到回调不能改用新凭证 |
| 卸载与结束 | game.Release(room) 移除缓存，当前房同时解绑。项目丢弃对应引用并按实例释放显示资源。game.Dispose() 结束会话。Stop(当前请求 ID) 也会结束整场编辑，不用于普通换房 |

### 失效与回退

- revision 必须廉价、同步、非空，覆盖来源、依赖、目录授权和项目覆盖版本。不能沿用示例的固定测试值。预备与游戏写授权分开。允许授权预载数据读取，Current 仍须核验当前真实实例、玩家和请求。白盒采样保留项目保护。危险碰撞用 EmberCanvasRole.Hazard 和 EmberCanvasStyle.tint，项目自绘层与 Game 同步应用。
- 同 roomId 同代次可按同一实例、完整键及槽重新预备。改稿后重新 Prepare。预检拒绝释放新接线，旧画布不获得新房权限。旧房释放后若接管失败，不自动回退草稿或重建游戏，等待新的就绪事件。事务中不重入。
- 需要撤回接入时先 Dispose，解除项目事件订阅，再恢复原单次绑定调用。保留隔离槽与原始内容。不得让两套观察器同时工作。

## AC04 · Ember 工程正式重新签收

2027-01-02，Unity MCP 调用项目中心扩展组合面板的 Read、Preview、Save，同一份预览经复核后保存。仅更新本工程 ProjectSettings/EmberExtensions.platformer-2d.json。保留 platformer-2d 0.14.14、schema 2、原有三个显式选择及 contractVersion 1。项目中心同步恢复 8 个模板 Skill 的本地发现副本，重读均一致。

| 范围 | 结果 |
| --- | --- |
| 原有选择 | ember.fsm.blueprint、ember.level.authoring、ember.level.trial，未额外启用房间地图组合 |
| 依赖 | ember.core、ember.fsm.runtime、ember.level.runtime，合计 6 项生效 |
| 签收变化 | core、fsm.blueprint、level.authoring、level.trial 更新内容哈希。两个 runtime 的内容哈希未变 |
| 项目配置新 SHA256 | 558D2849B106B1537DB8CA11F64050128FCC95CE287B4C125AE39A81EA3016A9 |
| 活动 Assets 与模板快照的 EmberExtensionDefaults.json | 两份 SHA256 均保持 33FB74362B51C30418FC04B83532FA11D6153E39746A8883E1023B81DBA6858A |

哈希按源码范围计算。v0.37.18 的项目中心改动已改变 core 与蓝图指纹，原模板默认的制作与试玩签收早于 v0.37.17。ET1 另改变 LevelAuthoring/Editor，对制作、试玩和房间地图组合的指纹均有影响。此次没有更新作者默认组合，新加载模板时仍需核对签收状态。

### 正式配置复验通过，待 Windward 联合验收

- 正式 Resolve 六项有效，Problems 为空，EmberLevelAccess.Available 为真。通过 Unity MenuItemExists 核对工作台、房间编辑画布、世界地图与拼接、制作工具与属性四项。旧三窗不会因重签自动恢复。空闲时调用 TryRebindWorkspace 原位重新绑定，三窗权限与绑定恢复。未点击会重排布局的四区入口。
- 在 FrameworkScene 正常 Play 直接运行公开会话接口，使用包内编辑器示例来源 EmberWorkbenchSample 和内存适配器，全程未调用测试程序集、测试夹具或替换扩展配置。arc 和 gallery 分属两个定义与两个隔离槽。预备不抢占、死亡挂起、旧代次恢复被拒、换人后恢复、两轮往返、旧绑定不能暂停新房、显示选择一致均通过。释放两房后 Current 与 Making 为空，5 次接线全部释放，Dispose 后 Active 为假。
- 已退出 Play 回到 EmberEmpty。窗口位置、停靠、选择、重绑状态及签收配置保持，Console 无错误，仍有既有 CS0105。此次仅变更项目配置、同步本地 Skill 及更新记录，未改源码，未额外编译。
- 本轮验证正式授权、菜单注册、窗口绑定与会话生命周期。未在本轮执行草稿写入或真实物理、画面、性能验收。下方计时和草稿写入属于前轮夹具证据。
- 增量证据包位于框架仓 .utmp/ember-task-archives/20270102-unified-play/ET1-signoff.zip。formal.md 索引项目入口、Play 与退出证据，project-center.json 为项目中心预览与保存回执，signed.json 为签收结果，包内 ET1.md 为修订前备份。
- 增量包 SHA256 DD562A79D16B60DFE29CE812DC56EC8253B419F128B772EF9525B788CF68CE94

## 框架验证及待验边界

### 首轮验证记录（重新签收前）

以下为原测试夹具结果。原工程扩展配置列出了 authoring 和 trial，但实际 Resolve 仅 ember.core 有效，依赖的核心哈希未签收或已变化。示例用既有 EmberExtensionTestScope 同步临时启用，原配置 SHA256 前后均为 33FB74362B51C30418FC04B83532FA11D6153E39746A8883E1023B81DBA6858A。该轮未重新签收。后续正式配置结果单列。

- AC01 / AC02 通过框架示例。Unity MCP 在 FrameworkScene 正常 Play 调用 Ember.LevelAuthoring.Tests.EmberAttachedSessionTests.RunPlaySample()。首轮发现已有三窗，前置检查中止。修正示例后保留原来未绑定的三窗，使用自有临时面板。核对预备不抢占、切换没有重复 Read、不同定义与槽、同房换人、死亡只读、跨房恢复、白盒选择、两轮往返、重载拒绝旧代次、订阅与存储释放、退出重进。已退出回单一干净 EmberEmpty。真实逐帧画面待验。
- AC02 / AC03 共 8 个不同 EditMode 用例通过。首轮初始化超时后确认无在途再运行，旧 EmberMakingAttachmentTests 四项和 EmberFourPaneBindingTests.RoomSwitchRequiresSameSourceLevelAndSlot 通过。新增三项首轮一项因配置跳过，夹具补验后将作用域纳入测试，第二轮 EmberAttachedSessionTests 3/3 通过，无跳过。覆盖真实临时槽改稿与另一槽不落盘、来源失效、换人复核和危险色选择。
- AC03 两轮普通刷新并显式请求编译，均确认编译、域重载完成和编辑器空闲。第二轮 Tests MVID ae71f7db-1d5a-4304-8722-f941681ceb72。Console 0 Error，原 EmberLevelAuthoringTests.cs 第 5 行 CS0105 重复 using 警告。实际资源导入次数未知。
- AC03 Editor 与 Tests 的 asmdef 限 Editor。Unity Player 图 94 个程序集，排除测试后 80 个，均未发现本次 Editor、Tests 引用或新增源码。未执行成品构建。保留旧工具及运行时程序集，未增加运行时依赖。

### 同步耗时样本（毫秒）

| 操作 | Prepare | Activate 总计 | 内含 Verify | 内含 Window |
| --- | ---: | ---: | ---: | ---: |
| 首次 A | 8.4375 | 28.7815 | 0.0164 | 23.3376 |
| A → B | 8.4109 | 10.6019 | 0.0154 | 4.3436 |
| B → A | 复用 | 8.2955 | 0.0160 | 4.2841 |
| A → B | 复用 | 8.1822 | 0.0138 | 4.4029 |
| B → 新代 A | 8.4908 | 8.0913 | 0.0109 | 4.4827 |
| 新会话 A | 5.8354 | 6.3443 | 0.0092 | 3.7386 |

均在示例帧 530 同步执行。Prepare 单列，Verify 为示例项目回调，Window 包含同步绑定与重绘请求。嵌套阶段不能相加。旧 A 迟到被拒耗时 0.1468 毫秒，未计入成功切换。分配计数为 -1，GC 未知。该样本不能判定 Windward 帧预算达标。

### 证据

本机框架仓根目录下保留 .utmp/ember-task-archives/20270102-unified-play/ET1.zip。包内 implementation.md 索引各轮结果，evidence/ 下有 compile-r2.json、edit-retry-r1.json、edit-r2.json、play-r2.json、graph-r1.json 和工作区文件摘要 source.sha256。待消费端回交，保留临时任务记录。

- ET1.zip SHA256 310FA1722A2BD2ADB608E1E6E85F3086455F02B5FA53C6FDD0E33642E6147E6D
- source.sha256 清单 SHA256 D7EEE228CE433B3CDC7DF3A396FE5E92FB15912F4A168E0AE97EF5B6B1C599A5
