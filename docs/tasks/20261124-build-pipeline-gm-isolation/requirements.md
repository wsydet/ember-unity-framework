> 正式归档副本。记录中的 `evidence/`、`prompts/`、`player-witness/` 等相对历史路径统一映射到完整原件目录（原路径 `../../../.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/originals/`）。当前状态以 [handoff.md](handoff.md) 为准。

# Ember 构建管线基础、环境配置与 GM 隔离

- 任务 ID：20261124-build-pipeline-gm-isolation
- 需求修订：R1；2026-11-24，Asia/Shanghai。
- 当前阶段：需求基线已交接方案；用户选择完整模式。
- 当前入口聊天：01a20b69-199d-70a0-892d-e895004b04b7 / local。
- 来源：原入口聊天 01a20b68-039d-71a1-9595-77e7d94b545f 传入的有效需求基线；用户最新确认“可以，按照这个范围创建任务吧”。本次确认解除此前“先别创建任务”的等待状态，但不代表已选择执行模式。
- 本基线替代最初“GM 隔离及 Burner 管线调研”的较小范围，不要求用户重述已确认内容。

## 已确认需求

| ID | 内容 | 对应验收 |
| --- | --- | --- |
| R01 | 提供独立的 Ember 构建管线设置页，参考 Burner 的 Project Settings/Build 设置，集中配置及执行打包；从符合 `Ember/<业务分类>/<工具名>` 的菜单进入。复用现有项目中心、场景登记与 Unity 平台配置，避免重复状态源。 | AC01、AC06 |
| R02 | Environment 默认内置 Dev；环境有稳定 ID 和显示名，可通过项目配置新增 Test/Staging/Prod 等环境，不靠修改框架枚举扩展。本次选择传入构建流程并写入构建信息及结果记录，为项目参数扩展留合理位置。服务器、SDK、资源 URL 不强制接入。 | AC02、AC03、AC09 |
| R03 | Build Type 为 Dev / Release。环境与构建类型独立，允许 Dev 环境构建 Release。构建类型统一决定开发选项及 GM 资格，环境名称不授予 GM。 | AC03、AC04、AC07 |
| R04 | Editor 和 Dev 构建保留调试体验；Release 自动屏蔽 GM 入口和执行能力。盘点初始化、快捷键/手势、注册、执行、直接调用及非 GM 依赖，以必要代码和编译条件约束；残留自定义宏不得使 Release 开放。说明编译排除的实现、保留的无副作用接口及 GM 资源是否进入产物。本次不强制全面裁剪 GM Prefab 和资源。 | AC04、AC05、AC10 |
| R05 | AppVersion 为三段（例 1.2.3）；ResourceRevision 为非负资源修订号（例 4）；ResourceVersion/BuildVersion 自动组合为 1.2.3.4。第四段不是流水号；BuildNo 独立管理。完成校验、平台版本字段投影、构建信息和产物记录，记录无热更阶段的资源修订语义。 | AC07、AC08、AC09 |
| R06 | 提供目标平台和输出配置，复用 Unity 平台、Player 设置与场景来源。方案明确实际支持和可验证平台；受宿主、模块或工具链限制的跨平台执行如实记录，不宣称全平台已实测。 | AC06、AC11 |
| R07 | 构建前检查版本、场景、目标、调试选项及 GM 条件；临时设置应用后在结束时恢复，处理失败与取消；仅成功后按确定的编号规则持久化 BuildNo。记录环境、类型、版本、流水号、目标、状态、产物路径及错误，便于复核。 | AC06—AC09 |
| R08 | 按现有工程最小必要结构拆分配置、请求、执行步骤与结果，为资源构建/热更留接入位置，不堆空实现。 | AC12 |

## 范围外与保护边界

- 不实现热更运行时、HybridCLR、资源补丁生成、CDN 发布、母包 Baseline、资源加密/混淆或完整 Jenkins/CI 系统。
- Burner1、Burner2 仅作只读参考；不修改其工程、PackageCache 或 Git 配置。仅定向核对当前设计需要的机制，不重新开展全量调研。
- 保护所有已有工作区改动。不直接修改 `Templates~`、`ParentSnapshot~`；模板接线只在当前 `Assets` 维护源编辑。
- 模板保存、Bump、提交、发布和消费升级各自核对授权；本次创建任务的确认不授权这些操作。
- 代码实施后必须通过 Unity MCP 主动请求重编译，核实本轮编译/域重载完成并读取 Console；只进行新增/直接相关增量验证。全量或预计耗时较长的测试/实际构建另获明确授权。

## 验收标准（待方案细化执行方法，不预填通过）

| ID | 可观察结果 | 当前状态 |
| --- | --- | --- |
| AC01 | 独立设置页和规范菜单可进入；配置可保存、重载；必要错误清晰可见；可集中发起受支持目标的构建。 | 待实施/验证 |
| AC02 | 默认 Dev 环境有稳定 ID/显示名；可通过项目配置添加、保存、重载及选择第二个环境，无需改框架枚举；非法/重复 ID 和无效选择被明确处理。 | 待实施/验证 |
| AC03 | 至少验证 Dev 环境 × Dev/Release，以及新增环境 × Dev/Release 的选择传递和 GM 资格矩阵；环境和构建类型在请求、构建信息及结果中一致。 | 待实施/验证 |
| AC04 | Editor、Dev 保留现有相关 GM 体验；任意环境的 Release 不开放 GM 初始化、UI/手势/快捷入口、命令注册/执行及可触发 GM 副作用的直接调用。残留自定义宏无法绕过；非 Development 的原生构建入口行为也需在方案中明确并验证相关防线。 | 待实施/验证 |
| AC05 | GM 不可用时启动与普通业务无缺失类型、空引用或其他新增故障；保留接口为无副作用兼容接口；说明具体代码和资源边界，不以 UI 隐藏代替执行隔离。 | 待实施/验证 |
| AC06 | 复用有效 Unity Build Profile/全局场景来源、框架引导场景与既有检查；版本、目标/模块、输出、场景、调试选项和 GM 条件异常在构建前明确失败。避免新建另一份场景/平台真相。 | 待实施/验证 |
| AC07 | 合法三段 AppVersion + 非负 ResourceRevision 正确形成四段版本，非法值拒绝；BuildNo 单独管理；Unity bundleVersion 与受支持平台的版本字段投影符合文档，Release 拒绝矛盾的开发调试选项。 | 待实施/验证 |
| AC08 | 对成功、预检失败、执行异常、取消做定向验证；结束后恢复本次临时设置（版本/调试/宏等实际改动项）；失败/取消不推进持久 BuildNo，成功按确定规则持久化；恢复异常清晰记录，不伪报成功。 | 待实施/验证 |
| AC09 | 每次尝试有可复核结果，区分成功、失败与取消，含环境 ID/显示名、Build Type、AppVersion、ResourceRevision、四段版本、BuildNo、目标、状态、产物路径及必要错误；构建信息与实际请求一致，不将失败残留视作成功产物。 | 待实施/验证 |
| AC10 | Unity MCP 确认本轮编译/域重载、Console 与相关增量测试/行为验证；历史 GM 验收不充当本轮结果，静态分支检查不冒充真实 Player 验证。 | 待实施/验证 |
| AC11 | 文档列明实现支持、静态/模拟验证、实际构建/运行验证的平台及差异；长时构建授权、宿主/工具链限制和未覆盖项可追踪。 | 待实施/验证 |
| AC12 | 配置、请求、执行和结果职责清晰；框架不反向依赖 Game 类型；无上述范围外系统的空壳实现；工作区保护与未执行的模板/发布动作明确记录。 | 待实施/验证 |

## 行为矩阵（用户已确认）

| 运行位置 / 构建类型 | Environment | GM 资格 |
| --- | --- | --- |
| Unity Editor | 任意 | 保留现有调试体验 |
| Dev Player | Dev 或项目新增环境 | 可用 |
| Release Player | Dev 或项目新增环境 | 不可用，残留自定义宏不可绕过 |

环境不是 GM 授权开关。实际平台、编译排除策略、BuildNo 分配及恢复细节由方案给出；不得默认为已形成或已验证。

## 只读依据与继承调查

本轮已读 Ember 源码：

- `Packages/com.ember/Core/Editor/EmberBuildSceneRegistry.cs`：有效场景读取优先活动 Build Profile 的 overrideGlobalScenes，其他情况使用全局列表；已有引导场景与失效引用检查，可复用。
- `Packages/com.ember/Core/Editor/EmberProjectSetup.Identity.cs`：embedded 开发端以正式 editing 记录为身份来源，消费端以正式部署记录为来源。
- `Packages/com.ember/Table/Editor/Bake/EmberTableBuildProcessor.cs`、`Packages/com.ember/UIExtension/Editor/Localization/EmberLocalizationBuildProcessor.cs`：现有构建前表格及多语言处理需纳入协调，避免绕过/重复执行。
- `Assets/Game/State/GameInitState.cs`：OnEnter 调用 InitializeUI 后直接 ShowGM。
- `Assets/Game/UI/Runtime/Module/UIFoundation/EUIAppearanceBootstrap.GM.cs`：ShowGM / SwitchGM 无构建类型限制。
- `Assets/Game/UI/Runtime/Module/UIFoundation/GMActionRegistry.cs`：注册、查找、快照、确认及执行未有构建类型限制。
- `Assets/Game/UI/Runtime/Module/UIFoundation/SoftGlassDemoActions.cs`：注册及直接调用、普通背景使用间存在需要区分的依赖；本轮未做完整 GM 调用图审计。
- 在包及当前 Game/Editor 的非快照 C# 中定向检索未发现通用 BuildPlayer 执行管线或独立 BuildNo/ResourceRevision 配置；此为初步规模判断，方案阶段继续定向核查。
- 历史 `docs/tasks/20261119-gm-control-center/` 和 `docs/tasks/20261120-gm-release/` 的交接记录已读；它们是历史功能和发布成果，不是本轮隔离验证。

Burner 参考根：

- Burner2：`C:/Users/wuyu/Project/burner2/burner/client/game`。
- Burner1：`C:/Users/wuyu/Project/burner1/burner/client/game`。
- 参考包相对根均为 `Library/PackageCache/com.burner.buildpipline@2.0.0-preview.45`。以下绝对机器路径仅定位参考工程，正式交付应保留清楚的参考根说明与相对源码索引。

本轮定向重新读过 Burner2：

- `Editor/Configuration/BurnerBuildPipelineProjectSettings.cs:147` 起：三段 appVersion、独立 resourceRevision、buildType 和四段 BuildVersion。
- `Editor/Core/BuildTargetUtility.cs:16` 起：Dev 使用 Development；Release 使用 CompressWithLz4HC；Deep Profiling 仅允许 Development。
- 工程 `Assets/Game/Core/Common/Utils/Debugger.cs:14` 起：资格包含 DEVELOPMENT_BUILD / UNITY_EDITOR / GAME_DEBUG；SetGMOpen 同时检查资格。只证明该门控，不能据此认定全部 GM 实现/资源已裁掉；Ember Release 不直接照搬 GAME_DEBUG 绕行条件。

以下来自原入口只读调查，尚未在本轮重新逐一核验，方案采用时按需核对：

- 两 Burner 工程 manifest 均为上述参考包版本；抽查设置源码、PrepareBuildStep、PlayerBuildStep 和说明内容一致。
- `Editor/Configuration/BurnerBuildPipelineSettingsProvider.cs:41` 起及 `:192`、`:287`、`:783`：设置页及版本展示；Burner Build Profile 与 Build Type 是独立字段。
- `Editor/Player/PlayerBuildStep.cs:222` 起：bundleVersion 为 AppVersion，Android/iOS 编号为独立 BuildNo，后部有字段快照恢复。
- `Editor/Commands/BurnerBuildMenu.cs:77` 起：本地候选 BuildNo 默认持久值 + 1。
- `Editor/Player/BuildNumberState.cs`、`Editor/Core/BuildLifecycleUtility.cs`、`BuildPipelineRunner.cs`：编号校验/事务、临时设置恢复、预检及分步结果。
- `Documentation~/打包与热更新说明.md:230` 起及 `:302` 起：共享/本机设置、相对路径和四段版本语义。
- 工程 `Assets/Game/Logic/GameManagers/GameState/Procedures/LoginProcedure.cs:38` 起：GM 页面入口由 UNITY_EDITOR / GAME_DEBUG 控制。

## 模式建议与待定事项

推荐完整模式：涉及新构建配置/执行生命周期、跨框架与 base 的 GM 隔离、Unity Build Profile、平台版本投影、成功/异常/取消恢复及 Player 验证，适合分离方案、实施与定向独立验收。

- 完整模式：当前聊天为主入口，创建方案、实施及所需独立验收聊天，向这些聊天派发本任务后续/返工消息，核对结果后依次推进并收束。
- 简化模式：当前聊天完成方案、实施、定向验证及归档，验收性质为自检。

用户在当前入口明确选择“完整模式，按推荐方案推进。”，授权主聊天创建阶段聊天并派发本任务后续/返工消息。采用当前 Ember 工程定向独立验收，未指定任何消费项目为必需验收地点；不自动授权全量/长时构建、模板保存/Bump、提交或发布。实际目标平台、BuildNo 边界、共享/本机设置职责及安全恢复策略留给方案细化。
