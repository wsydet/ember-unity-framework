> 正式归档记录；当前验收基线为 R3，仅 Unity 编辑器。当前结论见 [README](README.md)；原始证据路径对应完整证据包内条目。

# 寻物模板方案 D1

任务 `20261125-hidden-object-template`；2026-11-25（Asia/Shanghai）。输入为 requirements.md R1，完整保留 R01～R14、AC01～AC17。方案阶段只读核对代码、磁盘环境及基线，写入本任务文档；未请求编译、未运行测试/Play、未创建模板或修改产品。本文的类型、阈值和资产清单是待实施设计，不能当作已存在或已验收。

## 1. 结论与边界

新增正式模板 ID **`hidden-object`**，显示名“寻物游戏”，父链 `hidden-object → ui-game → base`。所有新增玩法、制作工具、样例与文档归派生模板，不新增必备 Manager，不修改 base/ui-game 保存内容，不迁移旧工程美术。创建使用项目中心 `CreateTemplate(..., parentId: "ui-game")`，随后正式 Load 子模板、在 Assets 实施、普通 Save。新模板初始版本由中心生成（当前源码为 0.1.0），本任务不 Bump、不提交发布。

玩法由一个可选 Gameplay Module、纯规则/生成核心、场景适配和 EUI 组成；Global 进度模块持有章节进度。继承 ui-game 的状态/场景准备、页面路由、会话代次、独立暂停/导航锁、迟到回调所有权模式，替换其中三步示例的接线。玩法仍有完整 2D 世界，不能因父模板名称而做成 UI 点按钮替代寻物。

随机生成先计算足以抵御重叠提前消耗的库存下界，再生成全关实例清单和有界布局，全部成功才交接可玩会话。采用保守的全队列保证，接受多生成一些目标的代价，避免只找到一条可行点击顺序却允许玩家走入死局。制作中心把库存成本和交集可视化，超预算明确报错。

交付包含第一章两关、第二章一关，以及 Windows x64 可执行包。实施自检和独立验收均保留编辑器外正常操作证据；编译/测试不能替代打开包、玩通三关和重启验证。

## 2. 已核实基线与源码依据

### 2.1 实际环境

| 项目 | D1 只读事实 |
| --- | --- |
| checkout | `codex/release-0.26.0`，HEAD `f0e347a69a5f7cbd502ad47ff99f1a076d147635`；不创建 worktree/分支 |
| Unity | 6000.5.4f1（d550df8bd089），本机 Unity.exe 存在 |
| Ember | manifest/lock 指向 embedded `Packages/com.ember`；package.json 0.29.0，本地工作区，不等于已发布 |
| 编辑身份 | `Assets/Editor/EmberEditingTemplate.json`：base 0.13.2，hash `6a7942a9620e1f28d00bf193f339fced` |
| 父模板 | ui-game 0.3.2，parent base 0.13.2，实时/封存 hash 均 `e0cdcc1f8db23a24b444ed4a188660b2` |
| 新 ID | 当前正式 template.json 清单中没有 hidden-object；实施开始必须再查重 |
| Windows 支持 | `6000.5.4f1/Editor/Data/PlaybackEngines/windowsstandalonesupport` 存在，含构建程序与 Variations；实际构建能力仍待验证 |
| 硬件 | CIM 的 CPU/GPU/OS 查询被当前沙箱拒绝，未取得 GPU/RAM/显示尺寸；不得编造性能实测。后续由 Unity SystemInfo/Player 采集 |
| 工作区 | 8 个 Assets 字体、1 个包共享字体、EditorBuildSettings、QualitySettings、slnx 和 scripts/__pycache__ 为原有修改，与入口交接一致 |

证据：环境（证据包内 `evidence/d1-environment.json`）、本轮状态（证据包内 `evidence/d1-status-before.txt`）、相关源码 SHA-256（证据包内 `evidence/d1-source-fingerprints.json`）；入口完整原有文件清单继续使用 `evidence/baseline-files.json`，不是实际备份。

### 2.2 已阅读且影响决策的真实接口

以下路径相对仓库；快照只读用于确认父模板，不作为手工复制来源。

| 源码/文档 | 核对结论及使用方式 |
| --- | --- |
| `Core/Editor/EmberProjectSetup.cs` | public `CreateTemplate(string,string,string,string parentId)`、`GetTemplates/GetEditingTemplate/ValidateTemplateGraph`；创建事务物化父内容及 ParentSnapshot，不切编辑身份；不从当前 base 草稿另存为 |
| `Core/Editor/EmberProjectOperationService.cs`、`Documentation~/maintenance/project-operations.md` | JSON `GetCapabilities/Preview/Apply/GetOperation`；Load/Save 分离，具名 paths 授权，Load 后编译及 scene_restore 子操作；没有 create action，不虚构协议动作 |
| ui-game `Module/UiGame/UiGameModule.cs`、`UiGameSession.cs` | Gameplay 激活/释放、Generation、IsCurrent；示例 TryRestart 仅成功后可用，新玩法必须允许成功和失败结果重玩 |
| ui-game `State/GameMainState.cs`、`GameGameplayState.cs`、`GameSettingsState.cs` | 请求级 SceneScope 准备/Start/Dispose，显式关闭 Play/Result，Settings Push/Pop；保留受管方法签名，在用户钩子实现子模板接线 |
| `Module/SceneFlow/GameSceneParticipant.cs`、`GameSceneSession.cs` | PrepareAsync 收到 RequestId/Args/Cancellation，候选 Start 只提交已准备资源，迟到结果清理；不是 Awake 自动开局 |
| `UI/Runtime/Module/UIFoundation/EUIAppearanceBootstrap.Viewport.cs` | 已有 `EnterSceneViewport()`；Gameplay 用此替换父示例 `EnterUIViewport()`，否则不透明 UI 背景盖住物品；首页/选关仍用 UI 模式 |
| `Module/GameInput/*`、`Documentation/GameInput.md` | GameInput 默认关闭，gameplay 通道默认 Deny；显式启用并等待 WhenReady，业务会话 Request Allow，暂停/转场独立 Deny；`GameTransitionInputGate` 等 WhenInteractive 解除自己的锁，不直接 SwitchMap |
| ui-game FrameworkScene | 已有唯一 EventSystem + InputSystemUIInputModule、Main Camera/UICamera、默认 CinemachineCamera；复用 UI 指针路径，不复制第二个 EventSystem |
| `Module/PlayerData/PlayerDataModule.cs`、`Documentation/PlayerDataStorage.md` | 默认关闭；WhenReady/ServiceEpoch；ReadAsync/SaveAsync 的 Completion；BeginDrain/DrainAsync/AcknowledgeResults/ResumeRequests/StopAsync；不用 DataSaver 存关卡进度 |
| `Module/Guide/*` | GuideModule/GuideConfig/GuideDefine、NotifyCustom、既有 OpenUI/CloseUI 执行器可复用；GuideExecutor 是固定分发表，不是可随意派生覆写的虚方法。原 GuideOverlay 会运行时构建占位 UI，本任务教程使用正式 EUI 提示页，不调用其 ShowTips/Hand 搭正式界面 |
| `UIExtension/Editor/Pages/EUICreationService.cs` | `TryBuildPlan/Create` 支持 Business、SourceSkeleton、ReferenceResolution、Viewport；不自动 Refresh，不等于编译完成 |
| UI 中心规则/契约/命名规范及 EUI 技能接口说明 | Prefab/Binding/注册均走中心；编辑 Prefab Contents 后保存回读再 `TryRegenerateCode`；动态 Item 一个实例一个 Logic 所有者 |

公共工作流、交接模板、仓库架构、目录规范、通用字典、编码/API 速查、项目操作协议、Unity 验证规范均已读；当前 Assets/base 没有专用 glossary.md，父 ui-game 的 glossary/README/lifecycle/artwork 已读。验证只按新增/直接相关范围执行。

旧工程只读核对了 `Assets/0.Main` 的 ItemDataSO、ItemDatabaseSO、StoryManager、CameraPanController、LevelGenerator：已有缩略图筛选思路，但 Inspector 嵌套深、全量扫描/显式筛选割裂；单任务推进、UI 内计时、逐次 Physics2D.SyncTransforms + 全对象距离检查、失败反复扩宽均不沿用。没有修改旧工程，也未依赖原作网页的内容或资产作本方案依据。

## 3. 正式操作顺序、保护与恢复

### 3.1 写前保护门槛

实施在首次产品写入前重新记录 Git、身份、父 hash、Unity SceneSetup/dirty/PrefabStage、相关对象 dirty 和原操作 journal。为本任务建立 `evidence/protection/<timestamp>/`：

1. 对五受管根 `Assets/Game`、`Assets/Resources`、`Assets/Ember/Editor`、`Assets/Settings`、`Assets/GameResource` 建立包含全部文件/meta、空目录及存在性的清单。可信干净内容可引用已核对基线，所有未提交/未跟踪/不同于可信基线的原字节必须存入独立备份 blob；最简单可做完整成对备份。不得只保存 git diff 或 HEAD。
2. 额外备份 `Assets/Editor` 身份/部署记录（只用于核对，不手改恢复身份）、相关 ProjectSettings、slnx、原有包共享字体及 meta、Skill owner/state/发现副本（实际可能被 Load 同步的范围）、当前 SceneSetup。保存 SHA-256、长度、原始相对路径及恢复说明。无关 scripts/__pycache__ 留原位，不递归清理。
3. 复制完成后回读 hash/目录清单，备份位于五受管根之外。磁盘空间或权限不足先停止 Load。Unity dirty 作者对象与磁盘字节不同则单独具名持久化/保护，不以磁盘备份冒充未保存内存保护，不全局 SaveAssets，也不清 dirty 绕过门禁。
4. 原有 Assets 字体草稿在正式 Load 期间可以被具名替换，但原字节已完整停放并有恢复 manifest；不把它们混进新模板 Save，不改包共享字体。备份未核验时绝不 Load。原草稿保持停放到验收完成，由主对话收束交接清楚；不在活动 hidden-object 下恢复整套 base 内容。若需回到 base，先正常保存子模板/证据，通过正式 Load base，再按 guard 恢复作者文件；当前字节若又变更则三方核对，不能覆盖。

这保证原草稿可恢复，并避免在验收之后覆盖现有新玩法。最终恢复原编辑现场属于主对话按实际成果安排的收束步骤，不能伪造 editing JSON；本方案不预承诺切回 base，也不删除保护包。

### 3.2 创建、加载和保存

1. 通过 MCP 查询真实项目根、embedded 来源、`GetCapabilities()`、模板图、当前正式身份与无在途写操作。告知目标 hidden-object、可能的 Skill/场景门禁；真实 dirty/Untitled/PrefabStage 必须按协议处理，正常原生确认由用户处理，不能桌面代点。
2. 在确认 ID 不存在、父内容/封存一致后，使用项目中心 public API `EmberProjectSetup.CreateTemplate("hidden-object", "寻物游戏", <完整描述>, "ui-game")`。这是正式中心创建，不直接写 Templates~；若超时先 `GetTemplates/ValidateTemplateGraph` 和实际目录核对，不重放创建、不自动 DeleteTemplate。若 ID 已存在，只在本任务正式创建证据匹配时接续，否则报冲突。
3. `Preview` action=`load`，targetIds=[hidden-object]，`scenePolicy=open_target_setup`，sceneSetup 指向 `Assets/Game/Scenes/FrameworkScene.unity` loaded/active。授权来源引用 R1 的具名创建/加载/保存许可，actions/targets/paths 精确绑定预览差异；额外未知草稿、Skill owner 或冲突不自动强制。protectedPaths 用于仍要求留在现场且不能被此操作改动的路径；已备份并获具名替换的作者字体不错误地列作不可写后再绕过阻断。
4. Apply 复用预览 token 与 N 格式 operationId；accepted 后仅查询原 ID。记录 filesCommitted/import/compile/cleanup/sceneStatus。Load 已提交不等于场景恢复或编译完成；按公共规范普通 AssetDatabase.Refresh（不 ForceUpdate）发现文件，然后 MCP 请求本轮脚本编译，核新 domain/MVID/Console；为同一 Load 具名执行 `scene_restore` 子操作。
5. 开始 Assets 制作。每批 C#/asmdef/生成输入变化主动通过 MCP 编译；仅资源普通刷新和相关验证，不强刷字体。生成的快照、metadata、ParentSnapshot/hash 不手改。
6. 全部实施、定向验证与文档完成后 Preview/Apply action=`save` hidden-object。Save 保留名称/完整描述，不 Bump；记录实时 hash、父基线、editing hash、封存 hash 差异。**普通保存后 contentHash 可能不同于 versionedContentHash，此时不再次 Load 子模板来验证，否则协议要求封存会阻断或读旧内容。** 验收基于已保存内容与活动 Assets/构建指纹，不能擅自 Bump 解决。
7. 独立验收前冻结该候选，记录源文件/资产及构建摘要。验收后改产品则重新 Save、编译和受影响验收；不把旧包当最终候选。

恢复遵循 journal/Recovery：空返回先查询原 ID；committed_postprocess_failed 仅续做后处理，awaiting_scene_restore 只做场景 child，不重发 Load；未知提交/回滚不全保留全部恢复资料。MCP 真断连执行 30 秒间隔最多 10 次，未送达编译立即请用户手动触发编译，不能用 BatchMode/dotnet/Editor.log 轮询替代。

## 4. 模块、接口与资产

### 4.1 维护源与程序集

| 目录/对象（拟新增） | 职责与依赖 |
| --- | --- |
| `Assets/Game/Module/HiddenObject/Runtime/`，`Game.HiddenObject.Runtime` | 配置 SO（继承 EmberBaseSO）、冻结定义、匹配器、队列、供给证明、布局计划、会话、道具规则、Global 进度 Module 与 codec。引用 Core/Basic、PlayerData.Runtime/Storage；不引用具体 EUI、SceneFlow 或 Editor |
| `.../HiddenObject/Scene/`，`Game.HiddenObject.Scene` | GameSceneParticipant、SpriteRenderer/PolygonCollider2D 实例、相机/指针与失焦适配。引用 Runtime、Game.SceneFlow.Runtime、Game.Input.Runtime、Camera、Cinemachine、uGUI/InputSystem；不启动第二套全局流程 |
| `.../HiddenObject/Editor/`，`Game.HiddenObject.Editor` | 独立制作窗口、缩略图/筛选、批量编辑、配置/种子预览、轮廓烘焙、诊断；Editor-only。UI 资产制作辅助仍放 `Game/UI/Editor/HiddenObject/` 并调用中心 |
| `.../HiddenObject/Tests/` | 新增定向 EditMode/PlayMode 测试隔离；纯核心、场景/输入、进度用例按职责引用 |
| `Assets/Game/UI/Runtime/Module/HiddenObject/` | 由 EUI 中心生成新 Page/Item 及用户逻辑。继承公共 UIFoundation 与 GamePages 的既有 Assembly-CSharp 接线，不从 Runtime 反向引用 UI |
| `Assets/Game/State/` | 只改子模板的 Main/Gameplay/Settings 用户钩子，保留 EmberManaged 签名与 SceneFlow 契约 |
| `Assets/GameResource/Resources/Config/HiddenObject/` | Catalog、TagCatalog、ChapterCatalog、三关 LevelDefinition、玩法/手感预设；配置直接引用运行资源 |
| `Assets/GameResource/HiddenObject/Sprites/`、`.../Prefabs/` | 中性世界物品 Sprite/共享世界 Item Prefab（配置有直接引用，未强制放 Resources）。源图/编辑器烘焙源与运行内容分开 |
| `Resources/UI/Module/HiddenObject/` | Prefabs、Atlas 固定小图、StaticTexture 固定大图、DynamicTexture 按物品/章节 ID 选择的图片；可复用世界 Sprite 引用，不重复复制 |
| `Assets/Game/Documentation/hidden-object/` | README、authoring、rules-generation、extension-lifecycle、glossary、validation；索引更新只列自身及继承内容 |

`HiddenObjectModule` 显式 `[EmberModule(ModulePhase.Gameplay, Enabled = true)]`；`HiddenObjectProgressModule` 为 Global Enabled=true。在子模板启用继承 `PlayerDataModule`、`GameInputModule`、`GuideModule`，禁用 ui-game `UiGameModule` 并替换其页面引用；中性三步演示不再进入默认运行。无需删除继承示例资产，可保留但没有有效玩法入口。

Guide 当前处于默认程序集且无 asmdef。为使新 Editor/测试能强类型引用，引入**仅子模板** `Game.Guide.Runtime.asmdef`（Ember.Basic/Core/UI、UniRx、uGUI 等实际 using 依赖）；先完成编译再制作教程资产，不把这个局部装配变更反存 base。若实施选择保留 Guide 在默认程序集，则桥接及制作入口同在默认程序集、Editor 工具不能静态引用它，必须记录替代接线；不允许形成 asmdef→Assembly-CSharp 依赖。

### 4.2 数据与扩展契约

- `HiddenObjectCatalog`：物品稳定 ID、显示名、本地化 key 可选、Sprite、字符串 Tag ID 集合、选择权重、世界尺寸/旋转范围、颜色、烘焙点击多边形及保守占位半径。重复 ID/缺 Sprite/无轮廓/非有限数值拦截。TagCatalog 是可扩展稳定字符串，显示名变更不改 ID，不复刻颜色/功能 enum 上限。
- `HiddenObjectTaskDefinition`：稳定 Task ID、标题、requiredCount>0、completionTimeReward≥0，条件为有限 AND/OR/NOT 树，叶为 ItemId/HasTag；默认新任务为指定物品，组合时清晰显示“全部/任一/排除”，拒绝空条件/未知 ID。快照编译匹配位集，纯 `Matches(item)` 为预览、生成、点击、道具共用唯一判断。
- `HiddenObjectLevelDefinition`：稳定 Level ID、物品池（ID+权重）、QueueMode、RefillSlotCount 1～3 或有序 TaskGroups（每组1～3）、初时/误点扣时、每任务奖励、目标冗余、干扰数量/比例、世界区域/密度/间距/尺寸/旋转、道具次数/效果、种子策略、教程标记。配置编辑顺序只控制展示/推进，不作存档主键。
- `HiddenObjectChapterCatalog`：稳定 Chapter ID 与有序 Level 引用，校验唯一性/空章/重复关卡。`IHiddenObjectUnlockPolicy` 读取进度/配置给出可进入与原因；默认顺序解锁，消费端可替换。此接口为项目业务扩展，不服务器权限。
- `LevelStartRequest`：LevelId、Seed、冻结配置内容摘要、导航代次；只用合法开放 Level，禁止 UI 把任意 SO 绕过选择门禁交入。
- `GenerationPlan`：算法版本、种子、配置摘要、完整 SpawnRecords（Instance ID、Item ID、变换、轮廓）、每任务 N/B/冗余报告、布局指标/诊断。计划冻结后场景才实例化。运行时扩展条件必须纯、可对每种物品预求值，不能读取随局变化状态破坏证明。
- `HiddenObjectSession`：Generation、Running/Paused/Won/Lost/Disposed、独立 Navigating、RemainingSeconds、ActiveElapsedSeconds、MisclickCount、任务状态、实例存活位集、道具余量；入口 `TryCollect(expectedGeneration, instanceId)`、`TryUseProp`、`Tick`、`SetPauseReason`、导航锁和快照查询。名称可按实施调整，语义固定。
- 收集返回结构化 delta：被移除实例、当次命中任务、完成/奖励、补位/组变化、胜负；UI/音效消费这份结果，不再次评估/推进规则。反馈动画不能延迟真正移除标记。

## 5. 任务、计时、道具及会话

### 5.1 队列与一次点击

Refill：开局按配置顺序放前 K 条；单条完成在本次收集事务结束后将后继放入空槽，其他槽进度保持。Grouped：每组配置1～3条，全部完成后一次切下一组。两个模式均禁止用同一物品的这次点击推进刚补入/下一组任务。

点击在有效运行代次内取得**事务开始时开放且未完成任务集合**，匹配后每条最多+1，上限 requiredCount；物品存活标记只由 true→false 一次。无任何当前匹配是误点：扣时间、记误点、物品仍在世界（包括仅匹配未来任务的物品）；空白不扣。各任务首次完成独立加时/反馈，一次命中两条可获得两份任务奖励；不另建产品金币经济。先求完整 delta 再发布一次 Changed，避免 UI 回调重入。

时钟在统一会话 Tick 使用非缩放 dt，但仅 Running 且无 PauseReason/Navigating/Preparing/TutorialBlocking 时递增实际用时并扣倒计时。每帧先结算自上次采样的时间；若已归零立即 Lost，之后收到的点击/道具无效。时间仍大于零的正确收集先处理全部任务奖励与完成，再判断 Won；误点扣到零立即 Lost。ActiveElapsed 不受倒计时奖惩/道具影响，不包含暂停/加载/结果/重开准备；不使用 initialTime-remainingTime 推算。

用户 Settings、应用失焦/后台、教程阻塞、导航/准备各有独立原因/句柄；只解除自己的原因。OnApplicationPause(true) 或 focus=false 立即停止时钟、指针和惯性；返回前台仍有 ResumeConfirmation 原因，显示“继续游戏”明确按钮后恢复，禁止焦点恢复自动走表。Settings 保留 Main/Gameplay 来源，关闭走 Fsm Pop，不用遮罩直接 Close；重复失焦/设置不重复 Push。导航失败只撤销本代自己的锁。

### 5.2 道具

| 道具 | 行为 |
| --- | --- |
| 提示 | 从存活且匹配当前未完成任务的实例选目标，优先可见；否则选距当前中心最近的有效实例，平移到合法边界内并高亮（颜色+轮廓/缩放）。不把未来任务标为提示；不自动收集；重复请求有导航代次，目标被收集/暂停/离开即取消 |
| 加时 | 剩余次数>0 且 Running 才加配置秒数；不改变 ActiveElapsed，不复活 Lost，不溢出非有限值 |
| 清除干扰 | 只移除不匹配**本关任何任务条件并集**的存活实例（包括未来和已经完成任务也保守保护）。可配清除数量/比例；无合格对象时不扣次数并提示原因；禁止以“非当前目标”当干扰 |

成功执行才消耗次数；重玩新会话恢复配置初值。消费端获取/补充道具经业务服务扩展，默认不做购买/广告。三道具、任务奖励及输入入口均由 Session 校验，UI 禁用只是表现。

### 5.3 场景/重玩所有权

Main 首页进入选关是同一主界面业务流程；选中已开放 Level 后 RequestTransitionTo Gameplay 携带 LevelStartRequest。Scene Participant Prepare 冻结/验证配置、生成计划、加载依赖并实例化到 inactive staging root，失败清理全部候选；不在失败后偷开空局。OnGameplayEnter 先 SceneSession.Start 交接，再 Show Play；Start 确认 Module 已激活，绑定候选并取得 input Allow。未 WhenInteractive 前仍受 transition Deny。

世界对象由 prepared participant/session 一处拥有，OnExit/Dispose 清理相机登记、实例、输入句柄、指针、异步任务、订阅；Module 不二次 Destroy 同一实例。Awake/OnEnable 只缓存引用。所有延迟回调捕获会话+代次，返回时核 IsCurrent；迟到加载仅释放自己的资源，不能开页面、解锁或写新局进度。

结果为同一 Gameplay 会话阶段。重玩必须支持 Won 和 Lost：为简化准备/回滚，结果按钮先通过正式转场返回选关/主状态并自动携带“重新进入同关同 seed”的一次请求，随后由正常入口重进 Gameplay；不并行发两个状态请求，不通过 UiGame 示例的“仅成功可重开”方法。UI 可持续显示 Loading，最终直接进入该关；新会话重置所有计数/道具/世界。返回选关则不自动重进；切换期间按钮锁定，失败可回到明确错误/选关状态。若实施采用 SceneFlow 原位替换优化，必须提供同等候选/失败/所有权测试，不能直接清空旧局后异步重建。

## 6. 整体可完成性的生成算法

### 6.1 保守库存证明

设任务 i 要求 q_i，物品种类的匹配集合 M_i 在冻结关卡池上计算。若 M_i 为空立即报 `TaskNoCandidates(levelId, taskId, field)`。两个任务的池内交集非空即有关联；不是仅按 Tag 名猜交集。对每个任务设：

`B_i = q_i + Σ(q_j, j≠i 且 M_i∩M_j≠∅)`。

开局生成后必须满足每条 `N_i = 存活生成实例中匹配 i 的数量 ≥ B_i + redundancy_i`，其中 redundancy_i=`ceil(q_i * TargetRedundancyRatio)`，默认20%。不按并发槽位减少该保证，因此对 Refill 1/2/3、各 Group、任意合法点击顺序统一有效。成本显示在制作界面；以后可有更紧的证明，但首版不以优化为由削弱保证。

证明：在 i 未完成时，已移除且匹配 i 的实例分两类：i 开放时推进 i 的实例最多 q_i-1；其余实例只能因推进某个匹配它的其他当前未完成任务 j 被收集，每次至少占用 j 一个有限需求单位，可选一条 j 计费，所以总数不超过上述关联任务 q_j 之和。故 i 未完成时剩余匹配库存始终至少 i 的剩余需求；未来任务不提前记数也不会被耗尽。错误点击不移除物品，清除干扰不碰任务并集，保证保持。任务完成后立即退出活动集合，禁止重复收集/超额推进，否则证明前提不成立。

例：先“任意圆形×2”，后“红色圆形×2”，池里有蓝圆与红圆。仅给后任务2个红圆会被前任务提前全部吃掉；本算法后任务下界为4（再加可配冗余），玩家先点红圆也仍可继续。相同条件连续任务也是必须测试的对抗配置。

供给算法按 Task ID/配置顺序计算缺口，用独立局部 PRNG 按合法正权重选择匹配种类补实例，增量更新所有 N_i，直到每条达到下界。每增加实例至少减少一个有限缺口，因此有界；不靠模拟某条“正确路线”证明任意路线安全。支持某种物品多实例，但每实例 ID 唯一。目标清单确定后才从不匹配整队列并集的池抽干扰；请求干扰但无候选为明确诊断，不静默改变目标数/规则。

### 6.2 限额、失败和复现

首版明确支持上限：每关任务≤32、总需求≤64、物品池种类≤256、生成实例总数≤512、条件树深度≤8且节点≤64。超过上限给具名错误并阻止开局，不截断任务。该限额是可配置内容协议/性能边界，三关远低于上限；实施若实测需调整须记录理由和验证，不无声下调需求。

随机使用显式固定算法的局部 PRNG（例如 xorshift32，非零种子规范化有文档），分别派生 supply/layout/cosmetic 子流，禁止污染 UnityEngine.Random 全局状态；输入排序稳定、字符串 Ordinal、权重用固定整数累计、算法版本进入内容摘要。不使用 GetHashCode/Dictionary 枚举顺序作种子。相同算法版本+有效配置摘要+seed+相同 Unity/导入轮廓环境生成相同 ID/变换；不承诺跨引擎浮点位级一致。

错误统一 `code + level/chapter/task/item ID + asset/field path + reason + suggested fix`。缺 Sprite/轮廓、重复 ID、非法权重/数值/区域/组大小、条件无候选、预算超限、空间不足均不提交局；首页/选关显示可读原因、重试/返回，原进度不写。取消生成释放部分资源。重试不无界换 seed 直到碰巧成功；变更 seed 必须显式且记录。

## 7. 布局、点击轮廓与运行边界

编辑器从 Sprite physics shape 或显式编辑点击多边形烘焙轮廓，验证非空/不自交/面积与可见图合理。共享世界 Prefab 挂 SpriteRenderer+PolygonCollider2D（无需 Rigidbody/模拟），运行填入同一轮廓；不用整张矩形覆盖透明留白。占位使用覆盖可见 Sprite 和点击多边形的保守圆半径，乘实际尺寸并加半间距，所以旋转也不会互相遮挡。视觉反馈缩放不得扩大点击尺寸或遮盖邻物，专用高亮 Renderer 不参与点击。

布局在纯数据阶段完成：

1. 从配置区域扣边缘/固定 HUD 可视条带，计算可用面积与可点击最小尺寸；物品半径、数量和目标密度初检。密度明确定义为 `Σ占位圆面积 / 可用世界区域面积`，不是屏幕画面像素占比；报告同时给每视口物品数和最小投影尺寸，避免密度数字掩盖过散。
2. 半径从大到小排序，seed 稳定打散等尺寸项；使用分层网格候选点+抖动和空间 hash 邻格检查，优先较空格，限制局部扎堆。每实例最多64个候选、最多3个完整布局尝试，失败报实例/尺寸/区域，不扩区域、不缩目标、不跳过对象。纯计划分批 Yield 时保留同一随机状态，结果不随帧率改变。
3. 无重叠/边界/间距硬校验；密度必须在配置区间，实例在最小支持横屏的有效 playfield 中投影轮廓短边至少32逻辑像素（360高参考），重点目标建议≥40，间隙至少6逻辑像素；细长/带洞轮廓看实际可点区域，不能只看 bounds。工具显示过小物品和覆盖率；配置太稀/挤明确诊断。
4. 全部通过才一次性创建/启用世界对象，避免每次尝试实例化/Physics2D.SyncTransforms。点选限定世界 Layer，使用预分配重叠查询缓冲及 Collider2D.OverlapPoint，必要时一致排序；默认物品不重叠，依然用 sortingOrder+Instance ID 确定性裁决。采集后立刻关闭 collider 再反馈；不会一帧重复扣数。

生成完成后不再补目标、不再重排未收集物品。世界静止，不每帧全库 LINQ/重算匹配/物理布局；任务最多3条仅事件刷新 HUD。提示/清除偶发遍历≤512。常规拖动仅更新 camera rig 与高亮，数据缓冲复用；不为一次生成强行引入对象池，重玩旧场景整体释放，避免池寿命交叉。

### 7.1 待测代表规模与指标

真实条件是 Unity 6000.5.4f1、URP17.5、InputSystem1.19/uGUI2.5，本机已安装 Windows 支持；CPU/GPU/RAM 未能在 D1 读取。因此以下是**首轮测量预算/质量目标，不是达标声明**：

| 样本 | 配置/比例 | 采集与判定目标 |
| --- | --- | --- |
| 教学/示例 | 三关分别约60/100/160个实例（先满足供给，再按合法密度补干扰），12种中性物品；区域约3～5个横屏视口宽 | 游戏本身玩得清楚，单关常规约1～3分钟；库存自动增长导致数量不同必须记实际数，不能删证明目标凑整数 |
| 代表生成 | 80、160、300实例，12～24种，2种队列/重叠场景，密度0.18～0.38；24个具名固定 seed 的有界集 | 记录 supply/layout/instantiate/总可交互耗时、尝试数、失败率、GC峰值；160计划目标≤100ms、进入可交互≤1s，300计划≤250ms；失败须是可定位容量错误，样例seed不得失败 |
| 运行 | Windows 包1280×720与1920×1080，16:9主验；160基准与300压力各稳定30秒拖动+收集 | 采集Player帧时P50/P95/P99、主线程、GC、draw calls/内存；目标60fps、P95≤20ms、稳态业务Tick/拖动无持续每帧分配。硬件/窗口/VSync/DevelopmentBuild条件完整记录 |
| 横屏布局 | 1280×720(16:9)、1280×800(16:10)、1600×720(20:9)，含模拟左右安全边距 | 首页/选关/设置/教程/HUD/结果无遮挡溢出；窄比例物品可点。可用GameView或UI模拟，不称手机真机 |
| 极端配置 | 512实例上限边界、高密度/大尺寸/缺池/完全重叠任务 | 有界成功或具名错误，不冻结编辑器/Player；512是支持边界，不预承诺同等帧率 |

若本机性能达不到目标，先定位计划/实例化/渲染瓶颈、调整实现或样例合法区域与美术尺寸；不得把卡顿改写为已通过。初测与优化后的同环境对比进入 implementation.md，独立验收判断手感/布局；无法达标回主对话带实际数据。定向测试先估时，超过公共规范长时阈值前说明并取得适用授权，不扩成全量。

## 8. 跟手拖动、触控与横屏 EUI

### 8.1 输入和相机

通过正式 EUI Play 页透明 `WorldInputSurface`（只覆盖 playfield，按钮/任务栏在其上方）接收 EventSystem 指针 Down/Move/Up/Cancel；它把屏幕位置、pointerId、时间转为纯指针状态机意图，再交 Scene Adapter。这样鼠标左键和触摸复用 InputSystemUIInputModule，不写 OnMouseDown，也不让 HUD 点击穿透世界。GameInput 负责游戏通道可用性；通道不可用/Session非运行/页面隐藏/失焦均取消当前手势并清惯性。UI 不需要给最小示例 Gameplay action map 假造完整触控输入；不会绕过仲裁直接 SwitchMap。

Down 时记录位置/候选 Instance ID/相机位置、停止旧惯性并捕获单一 pointer；第二根触指取消本次点击资格，忽略其拖动，最后全部释放后才能重新点击。用 Canvas 逻辑坐标距离（基准1280×720）阈值8逻辑像素，且维护整个手势最大距离而非终点距离；超过即 Dragging，拖回原点也不能点。Up 只有同 pointer、仍有效、未拖、Down/Up命中同一存活实例且在playfield内才 Collect；在空白 Down 不滑入物品收集。暂停/分辨率变化/页面关闭/指针取消清状态，恢复时必须重新按下。

拖动中采用按下锚定世界点与当前指针的差值直接驱动水平 camera rig（灵敏度默认1），避免 Lerp 滞后；位移换算依据实际 camera pixelRect/playfield。只保留X，不拖垂直。松手速度用末段约80ms移动均值、上限约1个视口宽/秒，轻惯性指数衰减：`v1=v0*exp(-λ dt)`，`dx=v0*(1-exp(-λ dt))/λ`，默认 λ≈12/s，低速阈值停。没有固定每帧乘系数；dt异常/失焦不积累大步。边界 clamp 并清朝外速度，不回弹抖动；内容比视口窄时固定中点，分辨率改变重算后立即clamp。

MainCamera 仍由 Cinemachine Brain驱动；Gameplay 的显式虚拟相机/rig 用既有 EmberCameraRegistration/Manager登记切换，不直接写实际 Camera transform与Brain竞争。Prepare校验 Lens/近远裁剪能看见Z=0物品、正交模式及唯一有效输出；Start登记、Dispose撤回本次。相机 viewport/pixelRect 覆盖安全 playfield，UI其他区域可保持完整屏幕；最小投影和拖动换算使用同一几何数据。

提示定位约0.35秒 ease-out 平移到含目标的合法中心，先清惯性；动画捕获会话/操作代次，用户新 Down 可取消定位并立即接管，取消/完成都只释放自己的定位锁。暂停冻结或取消定位（首版取消并保留高亮目标），不能完成回调解除暂停。定位后用正常 Down 拖动，抬手不误收集。

### 8.2 正式页面

拟通过 EUI 中心创建：`EUIHiddenObjectHomePage`、`EUIHiddenObjectChapterPage`、`EUIHiddenObjectPlayPage`、`EUIHiddenObjectResultPage`、`EUIHiddenObjectResumePage`；Item 为 Chapter/Level/Task/Prop 展示和轻量教程提示。首页/选关/结果复用 `EUIStandardPage` Variant、现有公共按钮/面板；Play 使用世界透明背景（Scene viewport），顶部时间/暂停、底部最多三任务卡、右侧三道具，中央是playfield。主设计参考1280×720，安全区唯一布局驱动沿EUISafeArea，不叠多个手写适配器。

继承 EUISettingPage 保留音量/设置能力和 Main/Gameplay Context；在**子模板**通过中心/Prefab API适配横屏和恢复按钮，不能重新生成丢失既有绑定。主页面背景不压到世界；Result/Resume为明确遮挡且Session锁定，设置clickMaskToClose=false，正式关闭走状态Pop。错误态复用正式 EUI 文本/按钮，不只在Console留错误。

所有目标先 TryBuildPlan 预检。SourceSkeleton来自实际公共库GUID；Prefab Contents编辑后保存、回读真实Binding、中心Set/Apply快照及TryRegenerateCode，读取生成字段再写用户逻辑。不手写Binding.cs/GamePages生成块/YAML/meta。动态 Level/Task Item用稳定ID，宿主持有EUIItemList/lease；OnClose/Dispose解订阅/释放，图标回调捕获lease/绑定代次。

轻教学复用 GuideModule/GuideDefine 的事件与顺序：进入第一关展示“拖动浏览”“松手点目标”“提示与误点”三段，可跳过；用 NotifyCustom 只在实际拖动/收集/点击提示后推进。展示用中心创建的教程 TopMost/Item，可由 Guide 的既有 OpenUI/CloseUI执行器打开/关闭独立提示页；不扩写GuideExecutor固定分发表，也不使用运行时拼装占位Overlay。模态教学仅讲解时暂停计时，操作步骤开放playfield；退出关卡StopCurrentGuide/释放自己的提示，重玩允许“查看教学”，进度使用既有Guide进度能力，关卡持久化仍只用PlayerData。

## 9. 章节与正式进度

默认解锁规则：新档仅 Chapter `chapter-01`/Level `c01-l01` 开放；通关 c01-l01 开 c01-l02，第一章全部完成开 chapter-02 的 c02-l01。重玩已通关关卡不会回锁。存 `CompletedLevelIds`、`UnlockedLevelIds/ChapterIds`（或稳定事实加版本化派生，结果必须可重算核对），按Level ID记录完成次数、最佳 ActiveElapsed、最少误点，预留 policy extras；排序/改显示名不改变记录。移除配置条目时保留未知历史ID而不挂错另一关；重复ID不运行。

进度 SO 配置独立目录 **HiddenObjectProgress**、DataTypeId **ember.hidden-object.progress**、槽0、业务版本1；实现 `IProgressCodec<HiddenObjectProgress>`，校验字段完整性、非负有限统计、版本/ID，拒绝损坏/未知版本默认覆盖。Global ProgressModule等待PlayerData WhenReady并检查 ServiceEpoch后显式Read；NotFound创建默认内存进度，首次正常提交时写；其他失败显示可重试读取/返回错误，不自动重置玩家档。

Won 一次冻结结果并使用completion/session ID防重，构造完整新候选快照，SaveAsync(...).Completion 成功后发布持久进度/解锁与“已保存”状态；UI显示“保存中”，防重复通关次数。保存失败保留候选/结果并提供重试，返回选关可见未保存警示，禁止显示“已保存”或自动覆盖旧档。CommitUncertain停止后续写，核正式服务恢复路径；重试不能重复应用统计。通关包验证必须等成功再关闭。

常规关卡切换不Reset Global PlayerData；正常退出停止生产写、Drain并处理结果/确认后StopAsync，再GameLauncher.Quit。系统关窗至少每次通关已及时提交，框架的stop-owner能收束I/O但不代替保存；强杀不承诺最新尚未成功提交的数据。设置沿既有PlayerPrefs/音频设置路径，不混入关卡codec。未完局不保存局内计数/世界，退出重进从头；最佳用时不计暂停及倒计时奖惩。

## 10. 易用制作中心的可见工作流

唯一入口 **`Ember/HiddenObject/寻物制作中心`**，独立可调宽窗口，顶部显示当前正式模板/目录/未保存草稿/问题数。左导航“物品库、关卡、章节、预览与诊断”，中间主要内容，右侧有界详情。默认窗口1280×800，较小1024×700也能滚动；不把多层Odin InlineEditor原样堆进Inspector。Inspector只提供稳定摘要和“在制作中心定位”，遵守同一身份/模块门禁。

完整可验收操作路径：

1. **物品库**：默认显示全部缩略卡（图+名+ID+标签+缺资源角标），即时名称/ID搜索，标签chips支持全部/任一，一键清空；不需先“全量刷新”才能显示。网格/列表可切换、滚动虚拟化/分页，缩略图按需缓存。选中数量与跨筛选选择明确，Shift范围/Ctrl多选/可见项全选/清选；不会清筛选就丢失选择。
2. **批量调整**：右侧只显示所选物品共同字段与混合值；标签“增加/移除”分开，尺寸/旋转/权重独立勾选才应用，展示“将修改N项”的精确预览。Undo成组、外部改动检查、显式保存所选资产；不批量自动改ID，不全局SaveAssets。点缺图/坏轮廓角标定位具体资产与字段，支持拖入自有Sprite批量建条目、自动生成稳定ID并给预览/冲突结果。
3. **加入/移出池**：顶部选目标关卡，卡片显示“在池中”；所选加入/移出有计数、去重和Undo，不用钻进关卡数组。移除影响任何任务候选/保证时立即在右侧给红色任务链接，不悄悄补别的物品。
4. **关卡任务**：可重排任务卡/分组，模式切换有数据转换预览并保留原草稿；Refill槽1/2/3按钮，Grouped每组1～3条。每任务旁边实时显示匹配缩略图、种类数、需求、生成保证下界B、实际N和冗余；点“两任务交集N种”展开交集图，不只给数字。新建默认指定物品，检测意外重叠提示“允许此重叠”标记；意图标记不改变规则/证明，未标仅警告不禁止有意组合。
5. **章节**：左侧章节→关卡树、ID/显示名分列，拖序并显示默认开放链；创建ID稳定、改ID提示存档影响且不自动迁移。点关卡直接进池/任务/参数；新增章节和引用均有唯一性校验，不靠资产文件名顺序。
6. **种子预览**：固定Seed输入、生成/下一个Seed按钮、供给清单/布局画布/任务预演三视图。画布可缩放平移，显示边界、点击轮廓、密度、最小点击尺寸和任务着色；选择实例查看匹配当前/未来任务。非Play预演可用同一Queue/Collect核心模拟任意点击推进，不改真资产、真实进度或存档。预览与Runtime共同调用同一Compile/GeneratePlan，不写第二套近似算法。
7. **定位修正**：诊断按错误/警告展示 `章节>关卡>任务>字段`，点击选中窗口对应项并Ping资产；例“任务无候选→清除标签筛选/定位池→加入物品→重新预览”应能完整操作，保留截图。错误存在时“进入试玩/构建示例”明确禁用并给原因。

窗口草稿存Library或任务外的项目本地草稿区（不进入运行配置），保存前比较原始资产指纹，检测外部修改提供重载/保留草稿/重新合并；不静默覆盖。PreviewRenderUtility/临时预览场景释放，不污染作者当前scene/Selection/Undo，不自动进Play。运行试玩从FrameworkScene完整启动，携带明确Level/Seed；若使用关卡试玩公共入口按实际adapter契约接入，不能用预览代替正式入口。

菜单用 `EmberConditionalMenu.Register(visible: IsTemplateActive("hidden-object"), enabled: 模块启用且非Play/编译...)`；非本体系隐藏，合法派生可用。每个Open/Apply/Save/Preview/试跑入口再核同一身份/模块条件；窗口身份变化立即失效，保留草稿并释放预览。通过无关/无效/消费身份解析的定向测试覆盖；本任务没有消费项目部署授权，消费现场菜单实测如实记未执行，不偷偷建消费工程。

## 11. 两章三关样例与覆盖矩阵

中性示例12种物品，形状/颜色/用途均用明确可辨标签，如红/蓝圆片、星片、钥匙、杯、叶、书、纽扣等；使用本任务自制简洁矢量导出Sprite或已有许可中性资产，保留来源/许可，不用旧图或原作截图。世界可点击轮廓与显示大小一同制作。示例不发展题材剧情/经济。

| 稳定ID/内容 | 初始设计与目标覆盖 |
| --- | --- |
| chapter-01 / c01-l01 “初次寻找” | Refill槽1，3条顺序指定物品/简单标签任务，各1～2个；约60实例，初时75s、误点扣5s、任务奖4s；三道具各1（加时15s）；轻教学，允许自然超时再重玩。展示空白不扣、误点不消物、提示和跟手拖动；通关开c01-l02 |
| chapter-01 / c01-l02 “一起找” | Refill槽3，至少5条任务，前两条故意有“红色”与“圆形”的红圆交集，可一次完成两条；包含仅未来匹配的重叠消耗情形；约100实例，90s/误点6s/任务奖5s；用清除保护未来目标。展示逐条补位不重置其余槽；完成第一章开chapter-02 |
| chapter-02 / c02-l01 “分组挑战” | Grouped三组，组大小依次2、3、1；含指定Item+AND/OR/排除Tag，当前/未来交集；约160实例，100s/误点6s/任务奖4s；展示整组推进、2条/3条/1条面板、三道具、跨章/重玩/持久统计 |

最终数量和布局/时限按正常试玩测量微调并记最终值，保持任务/队列/解锁覆盖。Refill槽2另用定向fixture/工具制作临时测试关，不新增第四个正式关或掩盖AC03。失败重玩在c01-l01自然等超时或正常误点耗时后验证，再正常完成；测试中可加速时钟边界，但Windows真玩不得用改时间/自动胜利代替。三关正常通关时不改存档、不反射调用Collect/Complete/Unlock。

## 12. 实施顺序与逐项交付门槛

1. 核写前保护及正式创建/Load/编译/scene_restore，先提交阶段操作证据；只加载新子模板一次，保护包不能缺。
2. 核心配置/匹配/队列/会话/供给证明/布局计划+定向测试；先通过反例和重复点击/未来消耗，再制作大量UI。没有全局可完成性保证就不能进入样例调参。
3. 场景准备、世界实例/相机/指针，透明Play页最小骨架；验证跟手/松手/失焦/提示恢复，然后接正式三道具。每批主动MCP编译并核本轮完成。
4. Global进度/解锁/codec/正常退出，首页→选关→玩法→设置→结果→重玩完整接线；处理存储失败、导航迟到、反复切换。
5. 制作中心完整可视流程、12物品/两章三关/教程、横屏公共组件适配；通过中心生成并保留绑定契约/回执。工具不是交付末尾的仅按钮Inspector补丁。
6. 编译/定向验证/比例和性能实测、Windows自检游玩/重启；修复后再保存正式模板、记录最终候选摘要（若保存和构建次序不同，核构建输入完全相同）。交implementation.md、逐AC证据、可执行包/校验摘要给主对话。
7. 主对话接收后派独立验收；本阶段不创建下一对话。验收问题按ID回原实施/方案，不暗降范围。无待办通过后由主对话归档/处理保护包/清理本任务目录。

## 13. 验证设计与可复核证据

### 13.1 定向自动验证

建议新增命名空间/测试类范围如下，实施以实际类名登记过滤器/用例ID，默认不执行全部框架程序集：

- `HiddenObjectQueueTests`：Refill1/2/3、Grouped1/2/3、同时完成、补位事务边界、保留未完成槽、重复实例/迟到代次、匹配条件组合、任务奖励仅一次。
- `HiddenObjectGenerationTests`：空池/缺资源/非法值/预算/密度/布局失败定位、固定seed复现、证明下界、上述红圆反例。小规模2～3任务/需求1～2枚举所有可达合法点击状态（memo化），含当前/未来重叠和清除道具，逐状态验证剩余可完成；大规模24种子记录真实耗时，不以只跑贪心路线代替证明。
- `HiddenObjectSessionTests`：时钟/实际用时、误点/空白、暂停来源组合、失焦确认、胜负同帧顺序、三道具次数/重玩、清除保护全队列、结束输入拒绝。
- `HiddenObjectPointerTests`：Mouse/Touch同意图、最大位移阈值、拖回起点、Down/Up不同目标、取消/第二触点/恢复仍按住/分辨率变化；30/60/120Hz等量轨迹的惯性停距和边界误差。
- `HiddenObjectProgressTests`：稳定ID/顺序解锁、重玩次数/最佳值、暂停剔除、codec严格校验、NotFound/损坏/Save失败/重试不重复、旧读写回调不发布；只使用独立临时档案，不清真实进度。复用PlayerData正式服务，不全量重跑后端历史用例。
- `HiddenObjectAuthoringTests`：工具选择/批量范围/去重/Undo/指纹冲突、诊断定位、预览与运行计划一致、身份/模块和已开窗口失效。与Unity菜单本身的真实显示操作证据分开。
- 小范围PlayMode/Unity操作：FrameworkScene真实启动、重复入局/返回3次、设置Push/Pop、资源/相机/Item释放、输入与场景失败清理；相关既有SceneFlow/UiGame回归仅按真正修改接口选择用例，不全跑所有模板。

C#/asmdef批次和UI生成后，MCP普通刷新（需要时）+显式请求compile=scripts，记录请求时间、编译事件/新domain/MVID、idle和Console。空Console不能单独证明代码已载入；未完成编译则相应AC待验证。纯D1文档无需编译，不能提前产生“AC15通过”。

### 13.2 Windows 包构建和真实游玩

构建在已编译且非Play的同一Unity实例通过MCP调用 `BuildPipeline.BuildPlayer(BuildPlayerOptions)` 或实际可用 manage_build 正式动作；目标 StandaloneWindows64，首版Mono（避免额外IL2CPP工具链依赖），DevelopmentBuild仅用于性能/日志证据并注明。完整场景列表来自当前正式模板映射（Framework/Main/Gameplay/Settings等实际需要场景），第一启动为FrameworkScene；不只打GameplayScene。

输出 `.utmp/ember-workflow/20261125-hidden-object-template/builds/windows-x64/HiddenObject.exe` 及Data/UnityPlayer等完整目录，另zip整个可运行目录。构建时临时具名设置公司/产品名 `EmberSamples/HiddenObjectTemplate`、默认1280×720窗口、横屏，记录并恢复非本任务的ProjectSettings/EditorBuildSettings原字节或字段guard；原QualitySettings草稿不默认改。使用BuildPlayerOptions.scenes可避免永久重写BuildSettings。保存BuildReport（scenes/target/options/时长/错误/大小）和所有文件SHA-256；构建后恢复作者设置不改已生成候选。不要用 BatchMode 编译替代已要求的 MCP 编译。

实施自检与独立验收各从同一可执行目录运行不同受控档案：**可使用本任务开发包的显式 `-hiddenObjectProfile acceptance-a1` 参数只选择 PlayerData 的持久化根/目录，不注入任务进度、seed、自动点击或胜利；校验参数为安全短ID并在日志记录真实persistent路径，默认不传仍走正式默认目录。** 每个阶段第一次运行使用此前不存在的任务档案，保留已有用户档，不删除整个persistentDataPath。设置偏好使用本任务命名空间，测试前后记录原值，重启同档案/同产品校验。

后续需要Windows操作时先读 `computer-use:computer-use` skill，优先目的工具，使用可用CUA/Win32正常鼠标键盘操作独立窗口；游戏作为需要看见并操作的前台应用启动，按skill选择真实游戏窗口。若另启后台辅助/服务，用Start-Process时加WindowStyle Hidden，不能把隐藏辅助进程误称已看见游戏界面。Unity原生模态弹窗仍按公共规则交用户，不能用桌面点击代替确认。若CUA不可用/不能得到包画面，则明确AC16待验证并回主对话恢复环境，不拿EditMode/程序化完成替代。

实际操作脚本（操作记录，不是调用规则函数的作弊脚本）：

1. 启动exe：保留标题/进程路径/窗口截图，首页进入选关，确认只开c01-l01；开始教程，真实拖动左右到边界、松手点目标，空白不扣，误点扣时，三道具按正常按钮操作。
2. c01-l01自然失败一次，结果重玩，确认次数/库存重置，按任务正常逐项完成；成功页等待“已保存”，记录关卡ID/seed/ActiveElapsed/误点/完成次数/存储commit与截图。
3. 选关看到c01-l02开放；正常玩通至少一次红圆同时推进/补位过程，记录开放任务前后和奖励；完成后观察第二章开放。
4. 进入c02-l01，记录2→3→1组及未来目标保护，正常玩通；在某关中途打开设置、切焦点至其他窗口、等待约3秒再回来，确认停表且需明确继续。另在未完成局返回后重入确认从头，不消掉已通关历史。
5. 在选关/统计查看三个稳定ID、完成次数、最佳用时/最少误点；正常退出，进程结束后再次启动**同包同profile**，核三关已通/可重玩、统计一致、音量偏好保留。重玩已通关关至少一次确认次数增长及min统计更新；证据中区分自检/独立验收profile。

日志只记录业务事件、Task/Level/Instance ID、seed、暂停原因、结果/保存状态等必要事实；正常游玩阶段不暴露所有目标坐标作自动解题，不调用Session完成/解锁/存档篡改接口。CUA可以在画面上识别目标并正常点击；需要辅助时用玩家可见提示。真实包操作证据至少保存首页、初始锁、三关关键任务/道具、失败重玩、跨章解锁、全部结果和重启截图；视频若环境可用可补充，缺视频不伪造。

统一证据路径建议：`evidence/implementation/{compile,tests,authoring,layout,performance,player}`、`evidence/acceptance/{...}`；游玩记录 `player/run-manifest.json`、`actions.jsonl`（wall UTC/会话实际时间/窗口/输入/观察）、PNG截图、Player.log/Ember日志、Save提交结果和退出后档案快照。manifest关联exe/源候选SHA-256、场景、seed、profile路径、Unity/OS/CPU/GPU/RAM、窗口尺寸、操作方式及证据文件哈希。只有日志没有可见输入/界面证据，不能宣称真玩通过。

### 13.3 R/AC全覆盖索引

| R | 对应AC | 设计/必须取得的结果 |
| --- | --- | --- |
| R01 | AC01/17 | §3/4 正式父链、注册Load/Save journal/图/hash、仅子模板归属、正式用法文档 |
| R02 | AC02 | §5/8/13 场景/会话/页面/设置/返回/重玩、三次切换无旧回调污染 |
| R03 | AC07/AC08/AC14/AC16 | §7/8/13 SpriteRenderer轮廓、水平相机、横屏比例、触控本地路径、Windows包画面 |
| R04 | AC03 | §5/11/13 两种队列及1/2/3定向用例与真实三关覆盖 |
| R05 | AC04 | §4/5/6 条件编译、事务开始活动集、一物多用/未来不计/独立奖励 |
| R06 | AC05 | §5/8 时钟/空白/误点/焦点确认/结束锁、正常包行为证据 |
| R07 | AC06/07 | §6/7 全链证明、对抗枚举、缺资源/布局失败定位、seed一致性/布局质量 |
| R08 | AC09 | §5 三道具/次数/重开恢复、保护任务并集、屏外定位/正常操作 |
| R09 | AC10 | §9/11 逐关/跨章/重玩/稳定ID与policy扩展 |
| R10 | AC11 | §9/13 正式PlayerData写读/严格codec/正常退出、实际重启核统计与设置、未完从头 |
| R11 | AC12/17 | §10 制作完整操作链截图与Undo/冲突/诊断、正式作者文档 |
| R12 | AC07/AC08 | §7/8/13 代表规模实测、阈值、指数惯性/边界、提示接管、手感观察 |
| R13 | AC13 | §8/11/13 两章三关/轻教学/收集误点与多完成反馈、自然失败重玩 |
| R14 | AC01/15/16/17 | §3/12/13 正式保存、MCP本轮编译、定向验证、完整包+编辑器外真玩/重启、扩展说明 |

AC15单列证据为主动请求→本轮编译/域重载完成→Console→相关测试/行为，不由其他AC的静态文档推定。AC16必须独立验收自己执行编辑器外正常三关操作/重启；不能只复述实施日志。AC14只声明PC和可执行的本地触控路径检查，不冒充真机。AC01不扩大到干净消费项目部署（明确排除），Save后的未封存状态如实交付。

## 14. 风险、取舍与交接状态

| ID | 风险/事实 | 处理及是否阻断 |
| --- | --- | --- |
| D1-RISK01 | 原有base字体/设置草稿、Unity内存dirty未知 | §3写前实际备份/回读/dirty门禁；备份失败阻断Load。D1未操作Unity，不能宣称现场无dirty |
| D1-RISK02 | Load后新模板未经Bump的保存内容不能再Load | 首次从父封存内容创建/Load后持续Assets开发与普通Save，验收候选按hash冻结；不擅自封存。新派生最终可消费发布另有Bump/框架发布授权，本任务不要求 |
| D1-RISK03 | 全队列保守保证在重叠多时增加实例 | 透明B/N/交集/容量报告、明确512上限，有界失败；通过合理任务池/区域/密度制作解决，不隐藏目标或改提前计数 |
| D1-RISK04 | 手感/真实布局不能只靠算法证明 | 正常拖动与包试玩定性证据+帧率轨迹/性能量化；阈值为初值，保留最终配置/实测 |
| D1-RISK05 | CIM硬件查询拒绝 | D1证据明确未知；实施在Unity/Player中采SystemInfo并量测，不需为D1扩大系统权限，不阻断方案 |
| D1-RISK06 | CUA/真实包输入能力尚未探测 | 后续按skill正常操作；环境失效仅阻断AC16，回报主对话恢复，不能降级成自动胜利/编辑器验证 |
| D1-RISK07 | Guide默认程序集、生成区保护 | 子模板明确程序集接线、用既有OpenUI/CloseUI/NotifyCustom，正式教程经中心，避免虚构扩展API |
| D1-RISK08 | 外部关窗和存储I/O | 每次Won即时等待成功；正常退出Drain。保存失败可重试/阻止声称持久解锁；不新增强杀/断电保障范围 |

本轮未发现需要改变R1范围的实质阻断。实施前置仍是安全保护及正式Load的实时门禁；硬件/运行效果和打包游玩能力尚待现场证明。所有AC仍待实施/独立验收，D1仅完成可执行方案与只读规模核对。

下一阶段由主对话核对本文后派发 `prompts/03-implementation.md`，沿用已授权范围，不重问同范围许可。本阶段不创建下一阶段、不反向发送消息、不写实现/验收通过记录。
