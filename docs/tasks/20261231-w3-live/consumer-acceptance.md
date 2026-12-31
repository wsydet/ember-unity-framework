# W3 正常 Play 与原制作工作区联合验收

**待 Windward 接入和实测。** 两工程均为 Unity 6000.5.4f1。框架 main 与远端 HEAD 核对时同为 f09c2208bd449a6fd6aed86c049f20e4ff7f89c8。Windward 的 packages-lock.json 指向 v0.37.12。该版本没有运行中挂接入口。目标版本为 v0.37.13。消费端获准升级后核对实际包来源和接口。不要编辑 PackageCache。

## W3 接线检查

接口、示例和资源归属见[运行中接入指南](../../../Packages/com.ember/Documentation~/manual/level-attached-game.md)。

- WindwardMakingTicket.cs 的 DawnAdapter.AllowsLocalSlot 对 placementId 含 `/live-v1/` 的房间要求 r.slot 与请求槽相同。对这些房间直接使用新 GUID 将被拒绝。W3 需在核实完整 RoomKey、活动游戏代次和本次授权槽后允许对应的 `live-<GUID N>`，保留原槽限制。避免按前缀放行所有槽。

- 当前 WindwardLevelAuthoringAdapter.OwnsRequest 依据 Request.adapterId 判断，EnteredPlayMode 会调用 Enter。保留原独立启动链，正常 Play 等业务房间可玩事件，禁止转调 Enter、StartMaking 或独立出生点逻辑。为业务事件加代次校验，丢弃迟到的房间就绪和旧玩家回调。
- WindwardWorkspaceLive.Sample 依赖 Room、GameBound 与 Running/Editing。WindwardWorkspaceWorld.LiveMap 还比较 Stamp.Request、Making.RequestId 和 Phase。检查实际项目映射、当前世界与隔离存储引用，尤其是跨章切换适配器后的取值。沿用原地图、画布、素材库、图层、蓝图和属性工具。
- WindwardWorkspaceLive 的 Guides 回调绘制玩家，也会绘制轨迹和诊断。Background 在暂停白盒下补绘原房碰撞。框架保留这两处回调，W3 需在附着白盒中隐藏项目轨迹、诊断、背景和美术，仅画玩家和填充碰撞，并由 Display 同步 Game。对照正常运行、暂停、撤销和继续四个时点。
- 逐项审查 WindwardMakingWorld.Dispose 对临时根、原生对象、陷阱、环境和门的处理。只清理本次编辑产生的覆盖、订阅和暂停句柄，实际玩家、过门逻辑、死亡重生和正常存档始终由游戏控制。

## 原窗复测

从原停靠布局开始，用独立测试存档和可核对的正式关卡、个人存档、原草稿摘要。记录来源提交、Unity/包版本、房间与玩家实例 ID、脚底位置、绑定 ID、时间和原窗画面。

| 编号 | 操作与预期 | W3 结果 |
|---|---|---|
| AC1 | 顶部 Play，依次观察初始化、菜单、继续、选关及其他非关卡页。保留布局，三窗不绘制制作内容，无制作输入和持续重绘。 | 待测 |
| AC2 | 分别新游戏和读取非首房非出生点存档。核对实际章节、房间、唯一玩家、相同位置与地图定位，移动后画布实时跟随，原工具完整。 | 待测 |
| AC3a | 暂停后编辑碰撞、撤销、再修改并原地继续，核对实际碰撞与玩家同步。运行和暂停各切换白盒，Game 和画布仅玩家与填充碰撞，关闭后恢复。 | 待测 |
| AC3b | 自动过门、跨章、同房重生、重新读档各核对一次换绑及旧回调失效。回菜单再进入，注入无效实例和验证失败后恢复，检查暂停、输入和存储释放。 | 待测 |
| AC3c | 停止 Play，核对原编辑现场、草稿和布局。右上单房入口按原试跳点试玩。比对正式关卡和个人存档，正常游戏存档不得含编辑覆盖。 | 待测 |
| AC4 | 绑定前后按下述方法测量。 | 待测 |

## 同帧性能

沿用 Windward 的 docs/tasks/20261229-windward-level-workspace-integration/windward-performance-same-frame-r32.md 和 docs/tasks/20261230-windward-chapter-tone/W3/performance.md。以同一可玩房间、玩家位置、内容量、布局和 Game 前台自然刷新为条件，比较无绑定与已绑定，分列美术、白盒和不可比条件。每段 15 秒，采样期间不使用 MCP，截屏和状态读取安排在段外。

排除首秒，按 frame 取首行，对 changed 和 scanChanged 分别取或。首帧只计总数。核验帧 f 对照连续的 f−1、f、f+1，缺邻帧排除相应配对。按前帧标记区分核验后、仅扫描后和普通帧。无核验时报告无样本。记录帧数、缺帧、失焦、P50、最近秩 P95、最大值、≥80 和 ≥100 ms 次数、整帧分配及 GC。保留逐帧 CSV 和调用明细，整帧时间不归给单个方法。

反馈到本任务主对话或提供 W3 结果路径，附逐项结论、失败复现和未覆盖项。原版本历史数据不计为本轮结果。

## 框架验证记录

0.37.13 发布前工作区，EmberMakingAttachment.cs 的 SHA-256 为 3805EA7E1A4DD87E5FF58AE861B888561821E09B5AB0BC17F88947F3884563FA。无活动模板，保留原有工程修改。实现方定向自检，未做框架侧独立验收。

- Unity MCP 实例 ember-unity-framework@dfae45d36eab59e6，普通 AssetDatabase.Refresh() 和显式 RequestScriptCompilation()。最终编译事件 1798732102447 至 1798732106509，域重载完成 1798732123699，空闲、无待重载，Console 错误 0。
- EditMode 首轮 28/28。修正白盒回调和解绑顺序后扩测 29/32，三个同步画布用例因无模板在初始化失败。将其纳入现有 LevelSample 夹具，未调整生产权限或跨帧用例。最终作业 edee9d152ad940229f0ff8e55fe297bb，32/32 通过，无跳过，4.897 秒。
- 范围包括 EmberMakingAttachmentTests、EmberGameWorkspaceTests、EmberIndependentMakingTests、EmberMakingDoorTests、EmberMakingRecoveryTests，以及 EmberWorkspaceLiveTests 的四个同步用例。覆盖实例更换、移动、重生撤权、拒绝释放、槽隔离、模拟三窗恢复、独立制作、门和恢复逻辑、帧身份、动态绘制缓存及镜头拾取。
- 当前编辑态夹具不支持真实 Play 试玩扩展。没有运行成功挂接的端到端场景，未以模拟结果替代上表任何一项。实际房间碰撞、玩家、过门、存档和帧时均待 W3 反馈。原三窗不完整、交互手势未结束、来源或草稿变化时可能无法自动恢复编辑现场。
- git diff --check 通过。框架文档严格链接审计在其他路径报告 92 个问题，本任务文档未命中。
