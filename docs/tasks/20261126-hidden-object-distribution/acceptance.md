# A1 初版独立验收

2026-11-30（Asia/Shanghai）。执行对话 `01a22bf7-2ab8-7062-b2a1-88bcf40aabef`，完整多对话中的全新独立验收阶段；依据 `prompts/04-acceptance-v1-closeout.md`、`root-v1-closeout-scope.md`、`root-v1-normal-recovery-scope.md` 及正式 backlog。**V01–V08 在用户确认的编辑器初版最小范围内通过，可交根收束；不签原 33 AC 全部通过。** 本阶段结束，整体归档/任务完成仍由根核定。

## 冻结与执行边界

- 工程 ember-unity-framework；分支 `codex/release-0.26.0`，HEAD `f0e347a69a5f7cbd502ad47ff99f1a076d147635`。实际工作区含已有未提交内容，以冻结逐文件指纹为准。
- Unity `6000.5.4f1`，唯一实例 `ember-unity-framework@b23e9b768e85ed30`。UPM manifest 为 `com.ember=file:com.ember`，embedded 工作区版本 `0.29.0`，不表示已发布。
- 正式正在编辑模板 `hidden-object 0.1.0`，parent `ui-game 0.3.2`。A1 通过实时正式 CompareEditingTemplate 与原 Save operation 查询核定身份和状态，没有凭场景猜模板。
- 冻结 `freeze-v1.json`：`SAVED_PENDING_INDEPENDENT_ACCEPTANCE`，content/active/saved hash 均 `af8546053deae55359a463e0f159d4d1`。A1 首尾各核 378 源和 236 资源 SHA，全部 exact；两个 manifest 自身 SHA 与 freeze 一致。
- 普通 Save `545c5231938e4218a30d913c12bee1f6` 实时仍为 completed / filesCommitted=true / cleanup=completed；正式比较 Difference/Error/Warning 均 0、ProjectFingerprint 与冻结相同。未重新 Save、Bump、提交、发布、部署或构建。
- 无产品/测试源修改，无新生成/三关重玩、单元矩阵、性能/Profiler。A1 新执行仅一次 Framework 首页→选关真实 UI 烟测；其余通过实际源码、输入脚本文本、原始 JSONL 调用栈、截图和真实存储文件独立复核，未将实施摘要当行为原件。

## V01–V08

| 项 | 结论 | 独立核查与范围 |
| --- | --- | --- |
| V01 编译 | 通过 | 最终 I7 显式 MCP 编译 started1796032410653 / finished1796032423383 / domain1796032439717；A1 实际加载 Runtime `4d7c6363-44ae-46f6-90a1-6c6a8774bf46`、Scene `1fe62b5a-4af3-4e57-9698-bf3669f8fe4d`、Editor `ff8172e5-d2da-4458-9cb6-3406a28ae26b` 均与 freeze 一致，首尾空闲且非编译/导入，Console error0。A1 未改 C#/asmdef/磁盘资源，无重编译必要，未将本轮无新增编译写成新编译通过。 |
| V02 正式入口 | 通过最小范围 | A1 从原 FrameworkScene 进入 Play 首页，真实 Dynamic 虚拟 Mouse 经 InputActions/EventSystem 点击 Start；点击前 Raycast 顶层 Start，后见正式选关截图。实际正常默认用户档三关 record=null，第一关 allowed、后两关“先完成前一关”，两章三关正确。保持原 QHD 2560×1440 和正常配置，没有生成夹具。生成等待复核 I7 正常入口原件 wall5061.2107ms；A1 不新增生成等待样本。 |
| V03 关前确认 | 通过证据复核 | 直接审 Navigation.StartAsync/PrepareBriefing/ConfirmAsync、BriefingPage、Module.PrepareSession、World.TryBeginPlay/输入就绪门和 Session.Tick。I5 E/N、I7 H 的 briefing→实际 playable 为同 seed/hash，准备阶段 sessionAbsent；首次可玩分别 InitialSeconds100/90/80、active0。H prepared09:40:36.941→confirmed09:41:25.172，约48.23秒阅读不扣时；任务 Presentation 由同冻结 Plan 展示，World 接收 prepared Session，单次 BeginPlay。 |
| V04 三关主线 | 通过限定样本 | 独立读取并交叉核对 3 份 actions/result、生产 runtime-events 原栈、结果 PNG 和 commit。E `-771004023` 3/3 Won、active4.1380343、误点1；N `-699297438` 在正常 Lost 后同 Plan 重试 5/5 Won、active5.4000623、误点0；H 正常 UI 新 seed `-1133619150` 6/6 Won、active5.1454644、误点0。生产 collect 分别6/9/10次，全部有 InputSurface.OnPointerUp→EventSystem.Update 栈，均有拖动与正式结算/保存；未直接 Collect/SetWon/改时/改档。见下方点击次数笔误。此处采用 I5 前两关与 I7 第三关有效组合；最终相较 I5 的 Adaptive cap 前移已核为共享预算常量32M→64M，不改 E/N Plan/任务/输入语义，不冒称 A1 重玩最终三关。 |
| V05 重试与新局 | 通过相关路径 | 复核正常倒计时 Lost remaining0/active102 原件，后正常 Replay 回关前页 samePlanReference=true，再进入新 Session/代次且计数、道具、alive 重置；原 seed/hash 不变。I5 正常新局 seed `-771004023→-1087090719`、新 Plan/hash；I7 正常 UI 不指定 seed 的新开局原件另存。未扩大生命周期穷举。 |
| V06 真实长期进度 | 通过 | 核 V1PlayProfileProbe 原文本：用公开下一次初始化配置接真实 FileIO 独立根，无 FakeStorage；probe 已移出正式源。三次正式 commit、实际二进制 .progress、index bodySha/slot SHA/长度全部匹配，revision3、commit `21816d703dc84f20bd80ce38ba47cc46`。退出并 Framework 重进原 Console 明示 Loaded records=3，统计与真实文件一致（时间容差1e-12）。A1 未重接隔离 profile 或另重进三关档；本轮正常默认档只读且669项保护字节无变化。 |
| V07 交付卫生 | 通过，环境差异留证 | 55 私有隔离文件均已不在 Assets，证据原件 SHA exact；扫描 Assets C# 无寻物硬编码 .utmp 依赖。复核正常公共制作/API smoke 及保留的生产能力，未要求完整 GUI 认证。154 历史 owner 键无活值，A1 所有输入/字体临时持有键释放、World null、profile键空、原设备1/2/3与 InputSettings恢复。A1字体/场景保护详下，不冒称所有 dirty/加载集合完全不变。 |
| V08 保存与独立验收 | 通过 | 普通 Save 实时 completed / Active=Saved，378/236 exact；本 A1 独立复核和代表性 UI 烟测已完成。本阶段无重新保存/封存，freeze原件未改。根可依据本报告进行最终核对与归档。 |

## 本轮保护与观察

先保全 fresh 10 字体完整 JSON、原 atlas CPU/GPU bin、761 场景组件 JSON、Input/设备/5配置和669项磁盘/用户档/配置备份。Play 首页和选关导致 DingTalk 字体2→114字形及一个新 atlas；只在确认本轮差异后恢复其原 JSON、CPU 数据并读回 GPU。新 atlas 经12304个已加载对象的序列化引用审计，references/errors均0，才精确销毁；没有全局 SaveAssets/SaveScene、SetDirty、ClearDirty、MarkSceneClean、ForceUpdate 或全局卸载。

原10字体/纹理数据及identity、5配置、761组件JSON、完整Input和设备最终相同，669项磁盘SHA无变化。正常Play停止曾卸载5字体，之后从原路径读回，引用审计也额外加载字体，最终 loaded font 集合10→24；只释放自有持有，不全局卸载。Camera CinemachineBrain 的 Editor dirty/count 自然由 true/1→false/0，scene dirty false→false，内容JSON相同；不追dirty计数。此差异与 I6/I7 的历史dirty变化分开保留。

Console保留1条 TMP NativeFormatImporter inconsistent-result Warning（DingTalk字体，TMP_EditorResourceManager.cs:263），error0；未测量引擎导入次数，不能声称零导入。恢复后的原磁盘、native字体JSON/CPU/GPU均精确，无产品主线错误证据。引用审计首工具返回空结果，未重放删除/恢复；随后原输出文件、实际 atlas 消失和owner状态确认该原请求已完成。

## 问题与保留边界

| ID / 严重度 | 复现、期望/实际、范围与承接 |
| --- | --- |
| A1-V1-001 / P3，非阻断报告笔误 | 源基线为本报告上述freeze。读取 `implementation-v1-normal-recovery.md` 第15行称“11次正确物品点击”；原 `normal-hard-actions.jsonl` 统计为10对 correct press/release、2对 drag，runtime collect也10次，总12动作。期望回交文字与原件一致；实际通关6/6及全部轨迹仍有效，一物可推进多个任务。影响V04说明精度，不影响产品/冻结/通关。交根在收束文本中更正，必要时返原实施更正任务报告；A1不改实施原报告或产品。 |

没有发现初版门内需要产品返工的阻断缺口。已知 seed `-1413436804` 在64M下仍 AdaptiveQualityUnmet，旧32M失败保留；成功 seed `-1133619150` 仅证明该一次正常恢复，随机成功率未知、不能称失败罕见。旧9.5708ms及新正常8.8907ms均超8ms。完整81矩阵/300压力、冷暖P95/分配、自然补空案例/取消回滚、完整GUI/多设备/自定义效果/生命周期等，按用户接受延期继续由正式 `docs/tasks/20261126-hidden-object-distribution/backlog.md` 承接，均未签通过。

证据入口：evidence/v1-a1/README.md（原路径 `../../../.utmp/ember-task-archives/20261126-hidden-object-distribution/v1-editor-closeout/evidence/v1-a1/README.md`）。根对话收取后统一安排报告笔误承接、正式归档和精确清理；本阶段不归档、不清理任务根、不创建或反向派发阶段。

## 根收束承接

2026-11-30，根已收A1 completed结果；A1-V1-001报告笔误已按原轨迹更正，产品、冻结文件、输入原件不变，无需重新生成或编译。本文为独立报告正式副本，原报告保存在完整证据归档中。完整包及SHA见[归档索引](archive.md)。
