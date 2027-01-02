# ET2 · 统一试玩编辑器外骨骼——跨房恢复期间只读展示身份修复

2027-01-02 · QA-01b · 回交 Windward WTL 的 R2/AC2、R3/AC3。框架修复及本地定向验证完成，随 [0.38.1](../../dev/release-0.38.1.md) 交付，待消费端接入和联合验收。

## 问题与基线

框架 main 基于 `8736b7fa58d89f0ddeaf34d277b688efe55420bd` 的工作区增量。Unity 6000.5.4f1，embedded com.ember 0.38.0，平台模板 platformer-2d 0.14.14。已发布的 [v0.38.0](../../dev/release-0.38.0.md) 仅提供 [ET1](ET1.md) 的能力。Windward main `98685ba5` 的 Git UPM 仍锁定上述框架提交，活动部署 0.14.14。只读核对的 WindwardAttachedGame 和 WindwardMakingWorld.Attached 文件 SHA-256 前缀为 01EB44E0、E2233E05，与 WTL r3 一致。

Windward 仓内 `docs/tasks/20270102-unified-play/` 的 ET1-rework.md、WTL-report.md 和 WTL-QA-r1 至 r3 给出了三次对照。

| 轮次 | 已观察到的行为 | 对 ET2 的约束 |
| --- | --- | --- |
| r1 | f7157–7225 Game 为 A，f7158 画布仍是 B v0，f7227 才到 A v1 | 看公开回调中的房、版本和绑定 |
| r2 | 自然刷新期间地图和工具没有重绘。强制重绘能画 A，原 Stamp 仍是 B | 需要核对三窗自然重绘，避免每帧强刷 |
| r3 | f1412 展示切 A，当帧无绘制。f1413、1414 三窗绘 A，Stamp 仍为 B/13。f1476 恢复 A/17。127 个死亡采样均撤权，危险带 42×1 | QA-01a 的项目重绘已生效。QA-01b 要消除约 64 帧的身份差，不能提前授写 |

ET1 的 Prepare 仅登记预备稿。Suspend 经 TrackPlayer(false) 释放编辑输入和暂停，保留原画布。工作台从画布和制作会话生成键、快照与 Stamp。只有 Activate 会替换房间，且必须有真实玩家、当前世界和隔离仓库。死亡期间玩家不可用，项目即便重新绘制，也无法改变宿主签发的上下文。

## R1 / AC1 · 三条生命周期

接口位于 Ember.LevelAuthoring.Editor 程序集的 Editing 命名空间。见[随包手册](../../../Packages/com.ember/Documentation~/manual/level-attached-game.md)及[会话实现](../../../Packages/com.ember/LevelAuthoring/Editor/EmberAttachedSession.cs)。

| 时刻 | 游戏会话与接线 Current | 三窗 Presented | 玩家与权限 |
| --- | --- | --- | --- |
| BeginGame | 会话存活，无接线 | 空 | 无 |
| Activate B，预备 A | B | B | B 依照正常规则运行，预备不抢权 |
| Suspend | B | B | 撤销输入、编辑暂停和写权，取挂起后的玩家代次 |
| PresentSuspended 指向 A | B，沿用原 Request | A 的完整键、槽、确认版本、尺寸和快照 | 无脚点，保持显示选择。换代后旧采样、预览和命令失效 |
| 再切目标 | B | 最新有效目标 | 仍挂起，用新事件和新代次 |
| 玩家就绪，Activate A | A，新世界接线和请求 | A | 通过正常核验后才可暂停编辑 |
| Release 当前接线 | 会话存活，无接线 | 空 | 等待下次 Activate |
| Dispose | 会话结束 | 空 | 解绑并释放编辑资源 |

新增 `EmberPreparedRoom Presented` 和 `bool PresentSuspended(EmberMakingSession owner, long generation, EmberPreparedRoom target)`。原 Current 用于追踪接线，不能用它代替展示目标。三窗共用 GameBinding，各窗有独立的 Binding。绑定改变时按窗口丢弃旧姿态、命令与快照引用。游戏仍拥有房间、玩家与显示资源。

## R2 / AC2 · Windward 接入示例

在 WindwardAttachedGame.Follow 的恢复分支，先沿用 Suspend 和 World.FollowRecovery。目标实际切换、已完成放置且通过真实展示核验后，在同一主线程事件内调用下例。这里的 session、binding、token、room、target 均来自该事件，token 取自成功挂起之后。异步实现还要冻结 Life、章节及本次展示事件序号，在调用前与最新状态比较。

~~~csharp
static bool TryPresent(EmberAttachedSession session, EmberMakingSession binding,
    long token, WindwardRoomContent room, EmberPreparedRoom target)
{
    if (session == null || session != game || session.IsDisposed ||
        binding == null || binding != owner || binding != Trial.Making ||
        binding.PlayerGeneration != token || binding.PlayerAvailable ||
        !chapter || !room || !room.PlacementApplied || chapter.PlayableContent != room ||
        !chapter.IsPreparationResident(room) || !prepared.TryGetValue(room, out var entry) ||
        target == null || entry.Prepared != target || !ReferenceEquals(target.RoomInstance, room) ||
        entry.Generation != target.Generation || !Same(entry.Local.Key, target.Key) ||
        target.Slot != "live-" + entry.Local.Id || target.Version != entry.Local.Version)
        return false;
    return session.PresentSuspended(binding, token, target);
}
~~~

1. 复用 Resident.Prepared。若目标尚未预备或确认稿版本已变，在新事件中走项目原 Prepare(room)，保留 DraftStamp、Resident.Revision 和启动覆盖核验。不要在每次 Observe 里调用 Prepare 或 TryPresent。原房未切走时保留已确认画布，避免用编辑前的预备版本覆盖当前稿。
2. 返回 false 时丢弃过时通知。来源、依赖或稿件变化可抛异常，应在恢复分支局部处理，避免进入 Observe 的 End / StopTrial 全局失败路径。只在新事实到达后重新核验。若 Presented 与真实房不符，停止消费不匹配的姿态并显示等待状态。不要改写 Stamp、借用新代次重放旧请求或伪造玩家。
3. 每次换目标后重新为后续通知捕获 PlayerGeneration。保留 RetryLease 对原 token 的校验。原事件过期时由新的观察事件跟进。不要把 bound、actor、store 或 World 提前改为展示房，也不要扩大 Owns、Allows 或 CanReadWhitebox。
4. 同房恢复按原流程 RebindPlayer 后 Resume。跨房恢复等 Ready、玩家传感器、相机与实际实例就绪，调用项目 Activate(room, player)，用全新世界、隔离存储及请求 ID 走框架 Activate。若挂起中又回到原房，先切回有效原凭证，无法复用时以最新稿重新 Activate。
5. 卸载按实例 Release 并清理对应网格和引用。若 Making 已清空，同步清空项目旧 owner 等接线引用，避免下一次 Follow 将正常卸载误判为用户停止。不要把 Stop 当作普通换房。退出或换局执行原有 Dispose 与事件退订。

## Windward 迁移边界

以下均供后续获授权升级时使用。项目文件在 `Assets/Game/Module/WindwardFlow/Editor/LevelAuthoring/`。

| 位置 | 接入后可移除的补偿 | 继续由项目负责 |
| --- | --- | --- |
| WindwardAttachedGame.Follow | 仅为更换展示身份而等待 Ready 的延迟 | 核对 Making 布局、Life、章节、PlayableContent 和真实驻留实例。保留 FollowRoom 的跨帧检查、RetryLease 和玩家就绪门禁 |
| WindwardMakingWorld.Attached | RecoveryDisplay 根据旧 B 的 Store 拼接另一份地图身份，及仅用于该替换的登记 | FollowRecovery、SetRecovery 中的目标核对、真实碰撞与危险网格、动态跟随、原美术显隐及按实例清理。保留目标改变时的重绘通知，直至证实框架通知覆盖全部绘制变化 |
| WindwardWorkspaceLive.World.ReadLive | 在旧房过滤通过后再替换目标 | 先分流挂起采样，核对原请求、当前帧、展示凭证、完整键、槽、版本、白盒状态和当前实例，才取该实例的 Bands。不可先用旧 Store 的房槽过滤新上下文。正常采样继续严格核对 Store 和 Current |
| WindwardWorkspaceLive.Draw | 因旧画布尺寸错误而引入的 RecoverySize 缩放，在确认目标投影后移除 | 保留无玩家时白盒保护、真实危险色、移动碰撞、无有效采样时的安全回退，清掉旧轨迹 |
| WindwardWorkspaceWorld、WindwardCanvasStudio | 地图标题、定位、ReadCanvas 用 RecoveryDisplay 替换 Key 的分支 | 地图用上下文 Key 解析正式登记槽。MapSlot 不可只靠 PlayerFeet.HasValue 区分附着与独立试玩。live 槽用于稿件，不能当工作图槽。无脚点时不补取旧角色。工具条动作校验当前绑定和玩家权限 |
| WindwardWorkspaceTools | 用替代房名遮盖旧快照的分支 | 保留恢复只读提示，标题、尺寸、版本和内容取同次上下文。Stamp 换代后清理选中项、预览和旧命令 |

项目启动覆盖、确认稿、真实恢复、角色、相机、存档与双向布局切换保持原归属。切回开发时按既有 Detach 撤销编辑表现，换局才清空本局槽。框架不会生成危险网格、应用项目碰撞、替换关卡或启动另一套游戏。

## 兼容性与安全边界

展示副本复用目标的预备文档，独立保存界面状态，不登记可写会话、不接入提交副本，不持有第二份世界接线。切换前核对会话、扩展权限、原接线与隔离仓库、挂起状态、玩家代次、登记凭证、实例、适配器、revision 和草稿摘要。房间代次由 Prepare 校验，同代重备须保持实例、完整键及槽，卸载重载要增加代次。项目负责让 revision 反映依赖、目录授权和内存覆盖变化，并确认哪个实例确实可见。

重复展示同一有效目标只重验，不换代。每次实际切换递增玩家代次并更新 GameBinding。Release 展示目标时，仅在原实例仍驻留、来源与实际确认稿核验通过时回到原挂起画布；无法安全返回时解绑，校验异常会继续上抛。此时保留游戏会话，待重新激活。释放原接线时一起撤销展示。正常 Activate 预检失败释放新接线，旧画布已释放后的失败则等待有效事件重新接管。

原 AttachGame 及独立制作工具无需接入。附着挂起期间直接读 owner.PlayerFeet 或 owner.Start 会抛 InvalidOperationException，要先看 PlayerAvailable。上下文 PlayerFeet 为 null。挂起时拒绝切换显示模式，沿用挂起前选择。现有 Activate 的当前实例、真实玩家、Live、Busy、Verify、隔离仓库和请求唯一性要求均保留。

## R3 / AC3 · 框架本地证据

- 通过 Unity MCP 锁定 `ember-unity-framework@dfae45d36eab59e6`，含返工共三轮脚本编译请求均已启动。末轮编译完成及域重载时间戳分别为 1798832679472、1798832696296（Unix 毫秒），随后 idle，无待重载。加载的 Editor MVID 为 `11c18f0d-e466-4a1d-a5fe-d5b59deccc78`，Tests 为 `8c0228bb-5e4e-4d3d-b3de-44bc761cce89`。Console 零错误，末轮仅既有 CS0105，前轮另有 MCP WebSocket 警告。实际资源导入次数未知。
- EditMode 作业 `47a62c0134de4a23898d73bb2b9d78a8`，EmberAttachedSessionTests 3 项、EmberMakingAttachmentTests 4 项、EmberIndependentMakingTests 1 项，共 8/8 通过，无跳过。覆盖预备与隔离稿变化、换人、旧单房绑定、独立示例与危险色。未跑全量。
- 新增跨房断言在 [EmberAttachedSessionTests.RunPlaySample](../../../Packages/com.ember/LevelAuthoring/Tests/EmberAttachedSessionTests.cs)，与上面的 8 项分开计。正常 Play 用测试作用域、临时三窗、arc 和 gallery 不同定义、宽 32 和 19、不同槽及版本。两轮均通过。实际观察 Room、World、Tools 公开回调，逐窗检查键、Stamp、快照、版本、尺寸、显示、脚点、绑定失效。检查预备不抢占、切回恢复、反复换房、过期凭证、来源异常、磁盘稿变化、无玩家 Activate 被拒、卸载重载、旧快照拒绝、释放及重进。切换未增加示例来源 Read 或实际世界 Verify 次数。
- 两个程序集限 Editor。Unity Player 编译图未包含这两个程序集或本轮六个 C# 文件。未打包，未对 Windward 操作。已退出框架 Play，返回 EmberEmpty。该示例验证回调数据和权限，真实绘制、人工输入、实际项目渲染器与消费端重试由 WTL 复验。

### 同步分段

同一次 Play 的首次路线 f60 与重复路线 f329。每格为毫秒 / 主线程 GC.Alloc 次数。按成功调用配对，跳过预期拒绝和同目标重验。

| 步骤 | 首次路线 | 重复路线 |
| --- | ---: | ---: |
| 预备 A | 31.1143 / 3707 | 5.6348 / 3320 |
| 接管 A | 23.4688 / 7065 | 5.3356 / 6938 |
| 预备 B | 8.4449 / 3358 | 4.6739 / 3352 |
| 首次挂起 | 3.6348 / 2505 | 0.6024 / 2492 |
| 首次只读展示 B | 3.3258 / 3918 | 3.0558 / 3916 |
| 切回原画布 A | 1.9146 / 3777 | 1.1839 / 3776 |
| 同房 Resume | 3.1769 / 6407 | 2.7149 / 6407 |
| 重载后只读展示 B | 2.2359 / 3916 | 2.1051 / 3916 |
| 首次成功接管 B | 6.1379 / 7777 | 4.2316 / 7769 |

重复路线接管 B 含 Verify 0.0092、Release 0.3756、Window 2.6144 ms。嵌套计时不相加。每轮在单帧内同步执行，含插桩与重绘请求，不含后续实际绘制。各测量窗口 Gen 0 回收增量均为零。Mono 线程分配字节计数返回 −1，字节数未知。GC.Alloc 次数由单独的 ProfilerRecorder 记录。样本不能推断 Windward 达到 60 FPS。

### 独立核验与现场

独立静态核验发现 AC2-01、AC2-02 两处同代次重备风险。返工后复核通过。A1 接管后同实例同代重新预备 A2，挂起展示 B 再释放 B，框架按实际确认稿复核并保留 A 原接线，恢复成功。若展示 A2，迟到的 Release(A1) 返回 false，不能清空 A2。卸载应释放最新登记凭证。上述两条均已加入末轮 Play 断言。

源码指纹变化后，框架工程扩展原签收未更新。项目中心自动移出四个 ember-level-add-* 发现副本（background、decoration、mechanism、terrain）。原配置 SHA-256 仍为 558D2849B106B1537DB8CA11F64050128FCC95CE287B4C125AE39A81EA3016A9。备份在框架根目录 `.utmp/ember-ai-skills/5e86c2c80dd0420783b7e317561befb7/backup/`，四份正文及配套 meta 与原所有权记录和 Assets 维护源逐份一致。测试使用 EmberExtensionTestScope，正式工具可用性待框架工程另行授权在项目中心预览并重新签收原组合。未手改签收哈希、模板或技能。

完整本机证据包位于框架根目录 `.utmp/ember-task-archives/20270102-unified-play/ET2.zip`，SHA-256 为 `58FD4D1F9CAAEB632CAA67EBABF9A5E367E582F0A26379B649856EA511495EB4`。解压后查 ET2/evidence/r2 的 unity.json、r2sample.txt 和 r2warm.txt，另有 source.sha256、源码差异、备份及独立复核 acceptance.md。待消费端反馈，保留工作记录。文档严格审计仍有原有的 ember-platformer-add-state 发现副本 integration.md 第 25 行断链，ET2 与手册无新增断链。

## R4 / AC4 · WTL 升级后复验清单

1. 待用户授权后升级 Windward。核实新包 tag、锁定提交、实际加载 API、模板身份和编译重载。通过项目中心预览原组合，按授权重新签收变化的扩展指纹，保留 blueprint、authoring、room-graph、trial 四个显式项及七个有效绑定。核实 Problems 为空，勿复制框架工程配置。
2. Making 序章 A 隔离试玩，检查点留 A。聚焦画布切白盒，暂停确认 2×1 临时平台，记录 A 的槽和版本。恢复后穿右门进入 B，确认 B 没有平台，触碰 (41, -19.5) 的危险区。
3. 按帧和事件顺序记录 Game 展示实例、相机、实际碰撞及三窗自然回调。每个角色记录 Key、Stamp、快照内容、尺寸、White、脚点与权限。分别标明切换时刻和首个自然绘制时刻，禁止注入每帧重绘。用录像或截图核对可见画面，尤其是红带中心 x 从 41 到 −1、42×1 范围及美术无闪现。无回调帧单列。
4. 从 A 展示成功起，三窗新上下文都应属于 A。检查同一 GameBinding 和各窗自己的 Binding，拒绝旧 B 采样、暂停、提交与重试。整个死亡期间无脚点、无写权。玩家恢复后正常接管 A，复查已确认稿、平台、角色位置、编辑和自定义重试。
5. 复测同房死亡、连续跨房、目标再变与卸载重载、白盒和美术切换、退出重进、草稿与个人存档隔离。抽查已有布局往返。记录新增调用的次数、耗时及分配，不据此关闭原 WTL 性能问题。
6. 在 Windward 同目录 WTL-report.md 回交环境、修复基线、逐项结果、原始帧记录与可见画面。失败附首个错帧、前后事件、请求及代次、异常堆栈和复现路径，返交 ET2。未收到上述结果前不签收整体。
