> 正式归档副本。记录中的 `evidence/`、`prompts/`、`player-witness/` 等相对历史路径统一映射到完整原件目录（原路径 `../../../.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/originals/`）。当前状态以 [handoff.md](handoff.md) 为准。

# D1：构建基础与 GM 隔离可执行方案

任务 `20261124-build-pipeline-gm-isolation`；2026-11-24，Asia/Shanghai。输入为 [requirements.md](requirements.md) R1（R01—R08 / AC01—AC12）。本文件是方案交付，所有新增类型、文件及行为均为待实施设计，不是已完成或已验证的能力。

## 1. 结论、授权与实际基线

采用一个包内通用构建子系统，加当前 base 维护源中的 GM 接线隔离。构建设置以 Unity 当前有效 Build Profile/平台为基础，不复制场景清单、签名、图形、质量和脚本后端设置。Environment 用项目数据扩展；Dev/Release 唯一决定开发构建及 GM 资格。编号只在构建、恢复与成功记录全部满足事务条件后提交。

沿用完整模式与当前 Ember 项目定向独立验收。主聊天 `01a20b69-199d-70a0-892d-e895004b04b7` / `local`；方案聊天 `01a20b89-e74e-7583-9af8-1a6b607096d1` / `local`。用户已选择“完整模式，按推荐方案推进。”，不重新选择模式。阶段只写本文件及 handoff.md，不创建实施聊天。

本轮核对事实：

- 项目根、分支 `codex/release-0.26.0`、HEAD `541efdd26ecf19e1cada1f64c11563ce554de2fd` 与 baseline.txt 一致。已有 9 个字体 asset、EditorBuildSettings、QualitySettings、slnx 和 scripts/__pycache__ 改动保持原状。
- manifest 实际 Ember 来源为本地 `file:com.ember`，物理目录 `Packages/com.ember`，package.json 为 `0.28.3`。Unity 为 `6000.5.4f1 (d550df8bd089)`。
- 正式 editing 记录仍为 base `0.13.1` / `fff38d81226dc2f71272b6f96503463c`，与 base metadata 的实时/封存 hash 一致；没有重新计算全树 hash。专属 glossary 不存在。
- `Assets/Game/Config/EmberExtensionDefaults.json` 的显式 enabled 为空，binding 只有 `ember.core`；ownerTemplateVersion 留有 `0.10.0`。ProjectSettings 未发现 EmberExtensions 覆盖文件。`EmberExtensionProject.Identity.PrepareConfiguration` 对 Infrastructure 不应用模板版本/hash 阻断，因此该旧版本不能直接判作 Core 失效，也不构成本任务修改扩展默认配置的理由。实施通过公共 API 只读核对有效 Core 资格，不手改 binding/hash 或借机迁移无关配置。
- 磁盘全局场景为 FrameworkScene、GameplayScene、MainScene、SettingsScene、TopdownArena。Assets 内未找到 Build Profile 资产；Library/BuildProfileContext.asset 没有已初始化 profile 列表。没有查询运行中 Editor，不能由此断言活动 Profile 为 null 或当前平台为 Windows。
- Unity 安装目录 PlaybackEngines 有 `windowsstandalonesupport` 和 `AndroidPlayer`；Android 目录含 SDK、NDK、OpenJDK。磁盘 Android 后端为 IL2CPP、架构 ARM64、bundleVersionCode=1；bundleVersion=0.1.0。目录存在不能证明许可、工具链、签名和真实构建可用。
- 既有 GM 任务 `docs/tasks/20261119-gm-control-center/`、`docs/tasks/20261120-gm-release/` 仅是历史依据，不覆盖本轮 Release Player 验证。

归属：框架 + base 模板改动，非 UnityFarm 来源。公共配置/执行/结果/构建信息归包；GM 业务留 Assets。实现不改 Templates~、ParentSnapshot~，不切模板、不保存/Bump、不提交/发布/消费升级。

## 2. 最小结构与依赖方向（R01、R08 / AC12）

推荐新增文件如下；紧密相关的简单 DTO 可合并，不机械要求一类型一文件。

| 位置 | 职责 / 程序集 |
| --- | --- |
| `Packages/com.ember/BuildPipeline/Runtime/Ember.BuildPipeline.Runtime.asmdef` | 新独立 Runtime 程序集，只引用 Ember.Basic.Runtime、UniTask；使用引擎 JSON/Networking，无 Editor/Game 引用 |
| 同目录 `EmberBuildInfo.cs`、`EmberDevelopmentPolicy.cs` | 构建信息 DTO/异步只读加载；通用开发资格属性，不是 Manager，不自动启动新服务 |
| `Packages/com.ember/BuildPipeline/Editor/Ember.BuildPipeline.Editor.asmdef` | 新 Editor-only 程序集，引用自身 Runtime、Ember.Core.Editor、Ember.Basic.Runtime/Editor；不引用任何 Game 类型 |
| 同目录 `EmberBuildSettings.cs`、`EmberBuildSettingsProvider.cs` | 共享配置加载/显式保存、SettingsProvider 和唯一菜单接线；本机偏好复用 ProjectLocalPrefs |
| 同目录 `EmberBuildRequest.cs`、`EmberBuildResult.cs` | 不可变请求快照、诊断与步骤结果；请求构造与实际执行分离 |
| 同目录 `EmberBuildPreflight.cs`、`EmberBuildPlatform.cs` | 版本/目标/路径/场景/开发选项检查；Windows64、Android 的少量投影逻辑，不建全平台插件架构 |
| 同目录 `EmberBuildRunner.cs`、`EmberBuildTransaction.cs`、`EmberBuildStateStore.cs` | 串行编排、快照恢复/恢复日志、独占锁和原子编号/结果提交 |
| 同目录 `EmberBuildPlayerProcessor.cs` | BuildPlayerProcessor + 必要的 report 守卫；核对真实 BuildPlayerOptions，附加 StreamingAssets 构建信息 |
| `Packages/com.ember/BuildPipeline/Tests/Editor/` | 独立 Editor 测试程序集，只测本次模型/预检/事务/平台与 Profile 接线；不扩大既有 UI 全套测试 |
| `Packages/com.ember/Documentation~/manual/build-pipeline.md` | 设置、支持矩阵、编号语义、恢复办法、原生入口边界和真实验证覆盖；公共 README 加导航 |
| `Assets/Game/UI/Runtime/Module/UIFoundation/` | 现有 GM 文件及必要 Release 兼容分支；新增 `SoftGlassDemoBackground.cs` 拆出普通背景职责 |
| `Assets/Game/State/GameInitState.cs` | 保留 InitializeUI，GM 调用加编译/资格门控；只改非受管业务语句 |
| `Assets/Game/Documentation/base/soft-glass-ui.md` | 增补模板 GM 资格、兼容接口与普通背景/帧率边界 |

程序集和调用方向：Game（目前上述 UI/State 属于 Assembly-CSharp）→ BuildPipeline.Runtime；BuildPipeline.Editor → Core.Editor → Core.Runtime。Core 不引用新 Editor 子系统，避免环。EUI 生成 Binding 保留原类、基类、路径及 GUID；不迁移整套 UI 程序集，不为本次 GM 隔离重排目录。

公共复用入口：

- `EmberBuildSceneRegistry.GetEffectiveScenes()` / `ValidateEffectiveScenes(bootstrap)`，引导路径沿用 `Assets/Game/Scenes/FrameworkScene.unity`，不另扫并自动登记场景。
- `EmberProjectSetup.IsTemplateActive` 只用于 base 专属维护工具，构建通用入口属于 Core 基础设施，不按 base 名称硬编码显隐。
- 新菜单 `Ember/Build/构建管线` 打开 `Project/Ember/Build` SettingsProvider。通过 `EmberConditionalMenu` 按有效 `ember.core` 资格登记；打开、保存、构建均复查资格/空闲状态，旧窗口失效保留草稿。有效 Core 下跨模板通用；没有启用的玩法扩展不因此获得新入口。
- 本机路径/当前选择复用 `Ember.Basic.Editor.ProjectLocalPrefs`，其源码会吞写入错误，故仅用于非关键偏好；编号、事务日志和结果绝不能通过它持久化。
- 表格 callbackOrder=110、多语言 callbackOrder=100 保持原生 BuildPipeline 调用一次。不从新 Runner 手动再调用这些处理器，也不自动做全表导出。

不增加资源构建/热更的空步骤。Runner 保留内部有序阶段及一个确实被 Player 执行器使用的适配接口，未来接入资源步骤时扩展阶段；本轮不公开万能工作流、资源插件注册器或完整 CI API。

## 3. 设置、请求、结果与构建信息（R01、R02、R03、R05、R07）

### 3.1 数据与所有权

共享配置 `ProjectSettings/EmberBuildPipeline.json`，schemaVersion=1：

- `environments`：`{ id, displayName, parameters:[{key,value}] }[]`。初始一项 `dev / Dev`。参数只是字符串数据传递点，不解析服务器/SDK/CDN、不含凭据。
- `appVersion`、`resourceRevision`、默认 Environment ID、默认 Build Type、项目相对的默认输出根（`Builds/Ember`）。初次加载仅生成内存默认值，用户显式保存才落盘。
- 首次 AppVersion 从当前 PlayerSettings.bundleVersion 初始化；不合三段则保留原值并报错，不截断/悄悄修复。ResourceRevision 默认 0。
- 文件损坏/未知 schema 时展示原始路径和错误，禁止用默认值覆盖。外部改动按加载指纹拒绝覆盖、要求重载/合并，保存用同目录临时文件原子替换并回读验证。

本机偏好：所选环境、Dev/Release、输出根绝对覆盖、Android APK/AAB 输出选择及可选脚本调试/Profiler/Deep Profiling（全部默认关闭）。持久化只记本机选择，不共享凭据，不写 PlayerSettings 的另一套后端/签名/架构配置。

关键持久状态独立在 `ProjectSettings/EmberBuildState.json`：schemaVersion、`lastSuccessfulBuildNo`、`lastSuccessfulAttemptId` 和最近一次已提交的成功结果。文件可随项目共享，初次种子 0（首次候选 1），不存在服务端/跨克隆全局分配保证。页面只读展示已成功编号及下一候选。已有包号较高时允许在**尚无本系统成功记录时**显式设定非负初始种子；已有记录后只允许显式提高高水位，不能降低或复用旧编号。初始化/提高是用户保存配置的明确动作，不由失败构建偷偷调整。

统一全项目序列：不按环境、类型、平台分别重置。每次获得项目锁后重读状态，候选 `checked(lastSuccessfulBuildNo + 1)`；预览只供参考。失败/取消不推进；下一次尝试可复用未提交候选，但 attemptId 和输出目录始终不同。删除 Library 不重置编号。多机器并行分配、分支合并冲突和商店已用最大编号由项目自行协调，不冒充 CI 编号服务。

### 3.2 请求与结果契约

`EmberBuildRequest` 至少包含：attemptId、UTC 时间、origin=Ember、环境 ID/显示名/参数副本、BuildType、三段版本/资源修订/四段组合、候选 BuildNo、target/subtarget、活动 profile 资产 GUID/路径（null 表示全局）、场景来源及启用场景顺序快照、最终输出与本次工作路径、APK/AAB 类型、声明的调试选项。保存只读配置指纹/场景指纹/profile 身份和 Unity/Ember 版本，执行前重查关键输入漂移。

`EmberBuildResult` 包含：上述请求语义字段、开始/结束 UTC、每阶段状态/耗时、最终状态 `Succeeded / Failed / Cancelled`、独立 `playerResult`（Unity BuildResult 或未执行）、BuildReport 摘要/错误、诊断代码、候选与提交前后 BuildNo、recoveryRequired、恢复错误数组、请求/实际 BuildOptions、产物验证标记、产物和结果路径。Failed/Cancelled 的路径标明仅诊断残留，不能出现在“最近成功产物”入口。

每次点击构建在验证配置前先创建 attemptId，保存原始输入摘要，使版本非法等预检失败也有结果。记录根不可写时立即明确报错并拒绝进入任何会改 Unity 设置的阶段；可展示内存结果供复制，但不得声称已持久记录。双击/重入拒绝也生成不执行的结果，不重用正在运行的请求。

`EmberBuildInfoData` 是不可变的产物内容：schemaVersion、attemptId、Environment ID/显示名/参数、BuildType、AppVersion、ResourceRevision、ResourceVersion（BuildVersion 同义，只序列化一份）、BuildNo、平台、profile 标识、构建 UTC、Unity/Ember 版本。它不写预知的“Succeeded”；产物是否成功以外部结果为准，也不含本机绝对路径或密码。

`EmberBuildPlayerProcessor.PrepareForBuild` 在存在本次受管上下文时，把本次工作目录里的 JSON 用 `BuildPlayerContext.AddAdditionalPathToStreamingAssets(file, "Ember/build-info.json")` 带进产物。构建前检查项目和其他已声明输入没有同名目的路径，冲突就失败。无需往 Assets 生成/导入临时源码/Resources 文件。

Runtime 暴露显式 `LoadAsync`（UniTask，UnityWebRequest，桌面 file URI 与 Android jar URI 分别处理），验证 schema 并返回信息或明确缺失/无效状态；不把 Editor 设置实时读取冒充已安装包信息。GM 判定完全不读取这份 JSON。原生构建未经过 Runner 时不附加猜测的 Environment/编号，也不推进本系统编号；报告 metadata unavailable/source=UnityNative，而 GM 隔离仍有效。

### 3.3 页面布局与反馈

独立设置页顺序为环境、Build Type/开发选项、版本与编号、目标/Profile/场景来源、输出、预检/构建/结果。环境列表可新增、编辑显示名/参数及删除；选中环境删除后使选择无效并要求重新选，不默默选第一项。内置 dev ID 稳定不可改名/删除，显示名可改；第二环境通过新增数据验证扩展。

ID 规则：`^[a-z][a-z0-9_-]{0,31}$`，ordinal 唯一；显示名 Trim 后非空，参数 key 非空/唯一且长度有界。请求对传入的未知 BuildType/环境 ID 一律拒绝，不回退 Dev。选择 Environment 不修改 Build Type，也不授予 GM。

页面常显最终四段版本、下一编号、Development/GM 资格摘要、有效场景来源及列表（只读）、输出全路径；错误定位到字段。提供“打开 Unity Build Profiles / Player Settings / 最近结果”导航，不复制这些页面。保存与构建分离；构建冻结已保存配置及本机选择，脏草稿先显式保存，避免构建一套不可重现的隐藏值。

## 4. 版本、平台及 Build Profile（R05、R06 / AC06、AC07、AC11）

### 4.1 版本规则

- AppVersion 恰好三个无符号十进制段，不接受空白、正负号、前后缀、四段、前导零（单独 0 除外）。首版每段 0—65535，按 invariant culture 输出；不是用 System.Version 自动补段。
- ResourceRevision 是 0—Int32.MaxValue 的整数，按无符号十进制输入校验，越界清晰拒绝，不截断。第四段只用于构建信息/资源标识，不投影为 Windows 文件版本，不为它额外施加 Windows 16-bit 字段上限。ResourceVersion = `$AppVersion.$ResourceRevision`，BuildVersion 是它的显示别名。
- BuildNo 独立正整数（持久种子允许 0）；首版统一上限 2,100,000,000，checked 分配。Android 若启用 Split APKs by target architecture，额外要求候选 <100000，拒绝而非改平台设置。候选号未成功不提交。
- ResourceRevision 表示同一 AppVersion 下随包资源内容的人工修订；本轮不自动比较资源 hash、不自动递增，不宣称有远端资源版本、补丁或母包 Baseline。

| 平台字段 | 投影 |
| --- | --- |
| Unity `PlayerSettings.bundleVersion` / `Application.version` | 三段 AppVersion，例如 1.2.3 |
| Windows Player 文件版本 | 沿 Unity 对 bundleVersion 的规则，不写四段 ResourceVersion 到 bundleVersion，不声称 Windows 原生 revision 就是资源修订 |
| Android versionName | 三段 AppVersion |
| Android `PlayerSettings.Android.bundleVersionCode` | 独立候选 BuildNo；APK/AAB 均使用这一规则 |
| 四段 ResourceVersion 与 BuildNo | 都进入 build-info.json、外部结果及产物目录命名，互不替代 |
| iOS buildNumber/macOS 等 | 本次不支持执行和字段投影；未来接入时再加适配及宿主验收，本轮不写未验证分支 |

初始工程已有的 bundleVersion=0.1.0 和 Android code=1 不作为已提交历史；页面提示新流水状态及初始种子含义。分发到已用过更大编号的应用前应先设置高水位，本任务不实施商店查询。

### 4.2 明确支持矩阵

| 目标 | 本次实现支持 | 宿主/模式与输出 | 本轮实际状态 |
| --- | --- | --- | --- |
| StandaloneWindows64（Player 子目标） | 是，首要可验证目标 | Windows Editor；单独目录内 product.exe + Data 等。沿当前 Mono/IL2CPP，IL2CPP 另需本机 C++ 工具链 | 模块目录存在；未构建/运行 |
| Android | 是，APK / AAB | Windows 或 Unity 支持的 Android Editor 宿主，使用已有 SDK/NDK/JDK/架构/签名；不支持 Export Gradle Project、Split Application Binary 的额外发布流程 | 本机模块/工具目录存在、IL2CPP ARM64；未构建/设备运行 |
| Windows32、macOS、Linux、iOS、WebGL、Server、闭源平台、multi-target profile | 首版明确拒绝 | 页面显示未支持原因；不把 Unity 枚举所有值当本工具已支持 | 无实现/无验证承诺 |

目标是 Unity BuildTarget 值，无自造平台枚举。设置页可选择本次目标；构建前目标必须等于当前 activeBuildTarget 且为 Player 子目标。切目标走 Unity Build Profiles，由用户或后续获授权的操作显式切换，等导入/编译完成后重新冻结请求。本次 Runner 不在临时设置事务内自动切平台、切 profile，不自动恢复平台导致又一次长时导入。

### 4.3 有效 Profile 和开发选项

获取 `BuildProfile.GetActiveBuildProfile()`：

1. 非 null 时保留同一有效 Profile，不克隆、不转为另一份平台/场景配置。记录 GUID/path，使用 `BuildPipeline.BuildPlayer(BuildPlayerWithProfileOptions { buildProfile, locationPathName, options })`，以保留 Unity 的 Player/质量/图形/profile defines 等覆盖。Unity 官方明确要求 Profile 使用该重载，不能只拷贝场景再调用旧重载。
2. null 时使用 BuildPlayerOptions，target/group 来自 Unity，scenes 取 Registry 中启用的路径。空列表必须失败，不能让 Unity 回退“当前打开场景”。
3. 两种路径都用 Registry 判定有效场景；profile.overrideGlobalScenes=false 时仍为全局。验证 FrameworkScene 为首个启用场景、所有引用有效，输出同一场景快照；不写全局/独立列表，不运行 Synchronize 修补。
4. Profile 存在时 BuildPlayerWithProfileOptions.options 是附加选项，不能靠缺少 Development 位清除 Profile 的 Development。事务通过公开 EditorUserBuildSettings 的 development、allowDebugging、connectProfiler、buildWithDeepProfilingSupport、waitForManagedDebugger 等实际涉及值做快照/投影并读回；当前活动 Profile 的 PlayerSettings API 投影可能写它的覆盖值，恢复必须在相同身份下进行。不得仅恢复 ProjectSettings 而遗漏 profile。
5. Dev 设置 Development，选定时才附加 AllowDebugging、ConnectWithProfiler、EnableDeepProfilingSupport；WaitForManagedDebugger 首版不开启。Release 全部禁止，压缩使用 Lz4HC，Dev 用 Lz4。禁止 IncludeTestAssemblies、AutoRunPlayer、PatchPackage、BuildScriptsOnly、AcceptExternalModifications 等未支持额外位。普通 Build Type 切换后展示/关闭不兼容选项；外部请求显式传入矛盾值则预检失败。
6. 在 `PrepareForBuild` 取得 Unity 实际算出的 BuildPlayerOptions，逐位核对 Development/Debugger/Profiler/Deep/Wait 与请求，以及 target/subtarget/scenes。Profile 遗留位或 API 没成功投影时立刻 BuildFailedException，不放行一个实际为 Dev 的“Release”。后续 report.summary.options 再复核。不能假定 Profile 重载的附加参数能覆盖原值。

实施前小范围验证公开 API 对“有独立 Profile/无 Profile”的读写与恢复；若本 Unity 版本的公开设置不能调整某一 Profile 位，页面明确提示先在 Unity 对齐该位并拒绝构建，而不是使用不稳定 private 字段反射或忽略它。Profile 复用的成功路径必须纳入真实验证，拒绝冲突不能冒充正常 Profile 已支持。

## 5. 预检、输出、事务和恢复（R07 / AC06—AC09）

### 5.1 预检边界

预检检查：配置 schema/环境 ID/参数/版本/编号；Core 正式资格；Editor 非 Play/编译/导入/已有构建；无未解决恢复；有效目标/宿主/模块（`IsBuildTargetSupported`）和 Player 子目标；与活动目标一致；有效 Profile 与只读场景验证；已有 dirty 场景或未保存 profile 明确阻断，不擅自保存；目标/格式/输出根；开发选项一致；PlayerSettings 中手工声明保留内建符号的异常；受管 metadata 路径冲突；状态/日志/输出目录可写。

不读取/打印密码，不自动改签名、不默认用 debug key 假装 Release 可分发。Android 检查 APK/AAB 与 exportAsGoogleAndroidProject 等实际模式相容；首版对导出 Gradle/Split Application Binary 明确拒绝。模块存在可做快速判断，SDK、许可证、Gradle/编译链失败仍可能只能在 Unity 构建时发现，完整错误进入结果。`GAME_DEBUG` 残留可记录警告但不授予资格，不为安全去修改它。

既有多语言 callback 会保存生成文案，表格 callback 随后校验；保留两者原顺序和行为。这些合法生成产物不属于“临时构建设置恢复”，不把整个 Assets/ProjectSettings 目录回滚。失败时记录这些既有 callback 可能的副作用并核对 diff，不把恢复版本字段误称整工程回滚。

### 5.2 输出与路径

输出根默认项目相对 `Builds/Ember`，本机可覆盖。解析绝对路径后禁止项目根本身、Assets/Packages/ProjectSettings/Library/Temp/.git 或其内目录，拒绝穿越、符号链接/junction 使受管路径逃逸。验证输出根与源树也不存在危险的父子包含关系。

每个 attempt 新建私有目录：`<root>/<target>/<environment>/<type>/<resourceVersion>-b<BuildNo>-<attemptId>/`。目录内含 `player/`（Windows exe/Data 或 Android apk/aab）、request.json、result.json 和工作日志。禁止自动覆盖已有路径，不删旧成功包；失败/取消保留目录并标诊断残留。只有最终提交的 Succeeded result 使它成为成功产物，无需移动/覆盖旧包，避免 Windows exe 被占用造成的危险替换。env ID 和固定文件名用于路径，不使用 displayName 拼路径。

权威尝试日志 `Library/EmberBuildPipeline/attempts/<attemptId>/` 在配置预检前即创建；输出路径无效时仍可保存结果。此处可能被删除，成功结果同时在共享 State 的最近成功记录与有效输出目录留存；需长期归档由任务/项目显式承接，不承诺 Library 是永久审计库。

### 5.3 串行状态机与提交点

内部阶段不开放任意用户回调，PlayerExecutor 是实际使用的接口，供 Unity 实现与定向故障测试替身使用。

| 阶段 | 操作与写前条件 | 失败/取消语义 |
| --- | --- | --- |
| Begin | 创建 attempt、原始输入记录，独占项目文件锁 FileShare.None；检查遗留 journal | 锁冲突拒绝，不碰另一个会话 |
| Freeze/Preflight | 锁内重读编号、冻结请求、检测输入指纹；场景/目标/路径等预检 | Failed；未应用设置，无恢复副作用 |
| Snapshot | 写 durable journal：项目身份、attempt/owner 会话、profile GUID、原值及拟应用值、状态/文件指纹 | journal 不可持久化时不允许任何设置 mutation |
| Apply | 仅改实际需要的 bundleVersion、Android code（仅 Android）、开发/调试选项及必要 APK/AAB 开关；逐项读回。宏、场景、后端、签名不改 | 任一步失败转 Restore，保留原异常 |
| Execute | 标记 BuildStarted，BuildPipeline 原生调用一次；Prepare 回调核对最终 options 并附 metadata；把 BuildReport/异常尽快写入 journal | BuildResult.Cancelled/真实取消异常→Cancelled；其他异常/Unknown/null report→Failed |
| Restore | finally 中逐项尝试恢复并核对原值；一种失败不跳过其他项；恢复上下文/释放锁/清进度条 | 恢复任一项失败→最终 Failed + recoveryRequired；即使 playerResult=Succeeded 也不提交编号 |
| PrepareSuccess | 仅 Player Succeeded、产物存在且验证完整、所有临时设置已恢复、请求未漂移；把完整待提交结果持久化 | 写入失败→Failed，编号不变，产物仅诊断残留 |
| CommitSuccess | 重查 State 指纹/起始编号。以**一次原子文件替换**写 State（新编号 + attemptId + 完整成功结果），回读核对 | 这是唯一成功/编号提交点；失败不能悄悄吞掉 |
| Finalize | 从权威状态写/修复 attempt 与输出 result.json 镜像，清除已完成 journal、释放锁 | 提交后镜像失败记录 recordingWarning/待修复路径；不能把已提交成功说成“失败且编号没变”，也不回退已提交编号 |

`Succeeded` 意味 Player、恢复及权威成功提交均已完成。失败/取消的 terminal result 不写 lastSuccessfulBuildNo。State 使用同目录临时文件、flush、首次 move/既有 replace、回读；编号和成功结果同一个原子状态避免“编号成功、结果丢失”两笔矛盾提交。每次写前记录期望原指纹，拒绝外部漂移；同一进程静态锁与文件锁共同防重入/另一 Editor。

输出目录里的 player 不因 Unity BuildResult.Succeeded 立即被 UI 标成功。状态提交前不得自动启动 Player；本工具首版只 Build，不 Build And Run。

取消仅在有边界可响应时承诺：预检后、应用前、调用 Unity 前检查取消；Unity 原生构建期间使用其 Cancel，读取 BuildReport.Cancelled。BuildPlayer 是同步阻塞调用，不承诺自定义窗口按钮可抢占底层编译/链接，也不终止 Editor/Gradle/编译器进程。没有真实取消结果时标失败/中断，不伪造 Cancelled。Restore/Commit 阶段不接受新的取消破坏一致性。

### 5.4 跨重载/崩溃恢复

持久 journal 在应用前建立，记录每个字段“原值 / 本次应用值 / 已恢复状态”，设置值为标量且不保存整个 PlayerSettings 的密码/无关内容；profile GUID 与文件原指纹用于识别恢复上下文。构建期间不主动改变 defines、切 target 或导入源码，以减少域重载。

`InitializeOnLoad` 只扫描本系统精确目录，发现 journal 后阻止新构建并展示“待恢复”及原尝试，不自动重放 BuildPlayer。恢复遵循：

1. owner 仍活跃或 Unity 仍在构建时不抢占；文件锁也未释放则拒绝。
2. 当前项目、profile/target 身份必须与 journal 相同；不自动切回另一个 profile。当前字段等于原值则视为已恢复；等于本次应用值才允许恢复；出现第三值/用户改动则报告冲突并保留现场，不全文件覆盖。
3. 用户从恢复页执行具名“恢复本次临时设置”；逐项恢复原值、回读，记录原异常与恢复异常。正常 finally 的即时恢复不另问确认。
4. State 已记录此 attemptId 成功时，只补结果镜像/完成清理，不再 build、不再次 +1；State 未提交时中断尝试默认 Failed，恢复完成仍不自动升级成成功。已有完整待提交结果可供人工复核，本轮不做自动补提交。
5. journal 损坏、锁 owner 不明或恢复冲突时保持 recoveryRequired；给出字段/实际路径/手工修复后重新核对入口，不删除未知文件、不借重新构建覆盖它。

保证边界是可检测、可恢复且失败不误报；不声称操作系统崩溃时多文件强原子。突然断电可能需要恢复页；外部改动无法安全判定时明确需要人工处理。

## 6. GM 调用图与隔离（R03、R04 / AC03—AC05）

### 6.1 当前实际入口与直接副作用

以下是本轮静态核对，全部当前没有 Release 门控。路径除注明外相对于 `Assets/Game/UI/Runtime/Module/UIFoundation/`。

| 入口/文件 | 当前职责、直接风险 | 实施处理 |
| --- | --- | --- |
| `GameInitState.OnEnter` → `InitializeUI` + `ShowGM` | 启动直接创建旧/新 GM；InitializeUI 同时承担普通 UI/帧率启动 | InitializeUI 无条件保留；ShowGM 调用及实现隔离 |
| `EUIAppearanceBootstrap.GM.cs` ShowGM / SwitchGM / OpenGM / SwitchAsync | 页面异步打开/切换、abort 句柄、恢复 timeScale；_samples 字段存在但当前未找到 RegisterSamples 调用 | 开发分支保留；Release public ShowGM/SwitchGM 无操作，不触碰 Config/Launcher/资源/时间；异步回调执行前重查资格/代次 |
| `Runtime/Framework/GMPage.cs` + Binding | 旧 GM 按钮、Quit、时间条/ApplyTimeScale、增强开关、状态轮询，未经过 Registry | 整体执行实现编译排除，兼容 partial 壳保留；不能只保护 Registry |
| `EUISoftGlassGMPage/Entry/Center/Time/State/Test/ActionItem` | 展开/关闭、Esc、加载动态动作、TimeScale 写入/Reset、测试开关、收藏与执行 | 开发实现编译排除；Release 同签名壳，不订阅、不加载、不写时间/偏好/引擎；NeedUpdate=false |
| `EUIGMTimeScaleItem/StateItem/EnhancedToggleItem` | 旧 GM 子控件 Changed 回调；关闭时间条本身会发送恢复 1f | Release 不读控件也不触发 Changed；避免用“禁用控件”间接改变时间 |
| `GMHudController` | 长按/右键展开 HUD、Esc、收藏动作实例化；OnEnable 即接线 | MonoBehaviour 类型/序列化字段/GUID 保留，开发 body 排除；Release Awake/OnEnable 禁用自身 GM 可视/命中宿主，不订阅 |
| `GMActionGesture` / `GMCircleHit` | 短按、右键、0.55s 长按、Submit、Cancel、快捷钮绕行委托调用 | 所有入口/委托转发均编译门控；Release 属性不保存/不返回可执行委托，事件处理无操作，Raycast 不拦截 |
| `GMPanelDragHandle` / `GMControlLayout` | 改锚点、颜色、布局、panel 交互 | 开发更新逻辑排除，Release no-op 壳，不能因残留 prefab 自行恢复 GM UI |
| `GMActionRegistry` | Register 会枚举 provider.Actions；Snapshot/TryFind 暴露 descriptor；TryExecute/确认回调调用 Action/WriteToggle | Release 在读 provider/IsAvailable 前短路，返回空/false/无操作 IDisposable；确认状态永远 false，事件 add/remove 无操作；最终 ExecuteConfirmed 再门控 |
| `GMFavorites` | PlayerPrefs 读写/修复，SetUserNamespace/Toggle 也有直接持久副作用 | Release 不读写 PlayerPrefs，不存 delegate；Snapshot 空、Contains/Toggle=false，SetUserNamespace 无操作 |
| `GMHudLayout` | 注册 Rect 所有权、求避让几何 | 保留公共签名（out 参数完整赋安全默认），Release 不保存引用；纯几何是否保留不影响执行防线，首版统一 no-op 更易审计 |
| `SoftGlassDemoActions` | Provider/verbose 为 GM；CycleBackground/SetBackground 同时被普通 showcase/extension 页面和 contrast 使用 | 按 6.3 拆分，避免整体禁用导致普通背景失效 |
| `UIFrameRateControls/Policy` | 普通设置与 GM 共用；Policy 写帧率/VSync/偏好，启动常驻 Watcher 为普通行为 | Policy 及普通设置保留；GM 宿主内 controls 接线/回调加上下文资格，不封禁普通设置 |

`GamePages.cs` 注册 GMPage，`GamePages.User.cs` 注册 EUISoftGlassGMPage，二者 EUIPageDef 常量可保留，避免改生成注册及普通调用编译失败；直接拿定义开 GM 也只能到 Release 壳。资源 ClassPath/嵌套 Binding 仍能解析合法类型。

本轮未发现当前运行源中独立全局 F 键开 GM 的入口；已找到 Esc 收起、FloatingEntry 短按/长按/右键、ActionGesture Submit、GMCircleHit 委托绕行。实施搜索应覆盖新的引用差异，不能把“没找到 F 键”写成不存在其他未来入口。

### 6.2 唯一资格与编译边界

通用 `EmberDevelopmentPolicy.IsEnabled` 只读：Editor 分支 true；Player 只有 `DEVELOPMENT_BUILD` 编译分支且 `UnityEngine.Debug.isDebugBuild` 为 true 时可用；其余 false。不读环境名、配置 JSON、PlayerPrefs、反射开关，也无公开 setter。不把 GAME_DEBUG 或其他项目自定义符号放进 OR 条件。

所有 GM 执行 body 使用 `#if UNITY_EDITOR || DEVELOPMENT_BUILD` 编译条件；对应 Release `#else` 保留必要签名/类型/元数据。开发分支入口与最终副作用前再检查 Policy。普通三方环境名或残留 GAME_DEBUG 都不能改变这条分支。新管线预检拒绝手工注入 Unity 保留内建符号（UNITY_EDITOR、DEVELOPMENT_BUILD 等）这类不受支持配置；不把抵抗修改二进制/任意恶意业务代码作为本次 GM 门控承诺。

| 运行位置 | 编译执行 body | Runtime 资格 | 行为 |
| --- | --- | --- | --- |
| Editor，页面当前选 Dev 或 Release，任意环境 | 有 | true | 保留原 GM；Editor 中选择 Release 不关闭 Editor 调试 |
| 实际 Development Player，任意环境 | 有 | Debug.isDebugBuild=true | Show/Switch、旧/新页面、手势、注册执行正常 |
| 实际非 Development Player，任意环境，含 GAME_DEBUG | 无 | false | public 兼容调用无副作用；不读 provider/偏好，不初始化 GM |

Unity 原生 Build/Build And Run 或第三方脚本绕开新页面，只要最终非 Development，内建 DEVELOPMENT_BUILD 不存在，仍编译为 Release 壳；不依赖新页面写过宏或 metadata。原生 Development 包按 Dev 对待，不能称其 Release。历史环境选择/metadata 缺失不能打开 GM。

旧 GMPage 具有 `[EmberManaged]` 代码块。不要逐行手改该受管块：在原文件受管区域之外加整文件编译包装，保持受管块原字节；Release 的同名 partial 覆写写入 `GMPage.Release.cs`，与未改 Binding 拼接，避免重复方法。本轮定向读到 `CSharpLogicImplementationData.TryGenerateCode` 约530—584行：既有逻辑骨架不重建，只更新 prefab name 注释，Binding 单独重写；这为外围包装的保持提供静态依据。实施仍做一次中心再生成的定向保持验证；若可选成员/过渡同步出现反证，应通过中心生成策略的正式能力解决并回报设计偏差，不能偷偷编辑生成块。开发分支的旧 GM 兼容逻辑若需额外入口门控，优先利用现有 User hook/外围接线；本次发布场景的最终安全性来自非 Development 分支不编译旧回调。

对旧/新 Release 页，保留 OnInit/OnOpen/OnShow 的安全抑制壳：不接普通 GM 事件；按现有 Page/Item 生命周期关闭/禁用自身 GM 可视及命中区域，重新 Show 仍保持不可交互。必要时请求框架关闭自己的页，但不得销毁/重置普通 UI。子 Logic 的页/Item ownership 使用实际 BindingBridge 语义核对，不能拿父 Page 当成自己的根去误关普通页面。无需改生成 Binding；如需增加组件/绑定只经 EUI 中心，保持 GUID。

编译排除的是执行体、私有运行集合、provider、订阅、时间修改、Quit 和偏好 I/O；保留 DTO/interface、public facade、Binding partial、序列化 MonoBehaviour 壳和必要事件签名。No-op Register 在 Release 不访问传入 provider.Actions，连 IsAvailable 这种“读回调”也不执行。公开直接调用、延迟确认与指针/Submit 转发都需覆盖，不能只给 ShowGM 加 if。

任意业务自行 new 一个 Action 并直接调用其自身业务方法，无法由 Registry 统一拦截；已登记动作的拥有者必须保护本身的 GM 专用副作用。本次现存 provider/控件均在上表内处理，不将任意业务 Action 的安全授权提升成框架承诺。

### 6.3 普通依赖和资源边界

`SoftGlassDemoBackground` 接管背景模式、Cycle/Set/Animate；showcase、extension example、contrast 直接使用它，三种模式与动画行为保留。旧 `SoftGlassDemoActions` 保留 GM facade：RegisterSamples/provider/verbose、旧 CycleBackground/SetBackground 的 GM 调用在 Release 无操作；BackgroundMode 与 AnimateBackground 作为普通视觉兼容转发可保留并明确注释。这样外部沿旧 GM 控制 API 的写调用被阻断，普通背景从新非 GM 接口工作。

帧率 Policy、PlayerPrefsModule、InitializeUI/视口/背景安装仍运行。共享 `UIFrameRateControls` 根据已有 `GMControlLayout`/GM 宿主组件判定是否在 GM 视图（兼容壳类型保留），只对 GM 宿主上下文禁用注册、刷新、点击与自定义输入回调；普通 EUISettingPage 继续使用同一 Policy。运行门控仅依赖资格与真实所属视图，不根据名称包含 GM 猜业务所有权。若采用新的显式序列化标记，则必须通过中心更新 GM prefab 的唯一实例/维护制作入口，普通设置保持默认；这一小偏差记入实施，不跑完整 GM 重制流程。

资源首版不裁剪：`Resources/UI/Common/Prefabs/GMPage.prefab`、`Resources/UI/Module/UIFoundation/Prefabs/EUISoftGlassGM*.prefab`、其图片/字体/配置及部分通用组件可能仍进 Player。保留原 GUID/ClassPath 和兼容类型，避免 Missing Script；无法以隐藏入口宣称减小包体或去掉 GM 资源。原始 Instantiate 残留资源不能取得 GM 副作用，通用图形组件存在并非 GM 授权。验收需记录实际 payload 边界，全面剥离资源为范围外。

## 7. 实施顺序与回退

1. 重核工作区/正式模板/有效 Core 资格、活动 profile/目标及本轮许可；完整阅读编码规范/API 速查、Unity 验证和 unity-mcp-orchestrator。只备份拟修改的原字节与 GUID，不复制整个项目。
2. 先实现 Runtime Policy/metadata DTO，配置/请求/校验/平台投影与 StateStore；新 Editor 程序集保持单向依赖。
3. 实现 Runner/事务/journal/实际 BuildPlayerProcessor 适配，先用新增测试的执行器替身验证异常/恢复，不发生 Player 构建。
4. 接 SettingsProvider、菜单及配置读写；做有/无独立 Profile 的真实 Editor 只读/临时字段恢复验证。Profile fixture 仅使用本任务拥有的最小资产，备份并恢复原活动配置与场景列表；跨平台切换不得暗中执行。
5. GM 按表逐文件处理，拆普通背景和保留普通帧率；Binding/注册/资源无必要不动。旧受管块只外围包装。补模板/公共文档。
6. 每批代码/asmdef 完成后通过 Unity MCP 普通发现新文件、显式请求 scripts 编译、确认本轮编译/域重载与 Console；修复后同样做。新文件不使用全资源 ForceUpdate。
7. 定向 EditMode、Editor 行为与事务故障验证通过后，主聊天取得长时真实 Player 验证授权，再运行 8.2 的矩阵；缺授权时保留待验证，不标 AC04/AC10 全通过。主聊天后续派独立验收。

回退仅限本任务生产文件/本任务生成与配置；恢复前比较原字节及并行变化，不执行 git reset/checkout 覆盖整个工作区。构建产生的用户新包、已有模板草稿和字体不清理。模板正式保存/Bump/分发由后续独立授权处理，本轮完成只代表当前 Assets 维护源。

## 8. 验证计划与必要授权（全部待执行）

### 8.1 默认可进行的相关增量验证

新增测试过滤建议 `EmberBuildConfigurationTests`、`EmberBuildPreflightTests`、`EmberBuildTransactionTests`、`EmberBuildProfileIntegrationTests`，不默认整程序集或全部 UI 用例。测试重点是可观察契约：

- 环境新增/重载、重复/非法 ID、缺失选择；dev/第二环境 × Dev/Release 四个请求，metadata/结果字段及 GM 资格不依环境改变。
- 版本有效边界和拒绝：1.2.3 + 4→1.2.3.4；负数/四段/溢出/前导零；BuildNo checked、Android 分架构限制及独立投影。
- 全局/独立 overrideGlobalScenes=false/true 的场景来源、FrameworkScene 顺序/失效项；不得改已有 EditorBuildSettings。Profile 自定义 defines、Player/质量覆盖保留，最终 options 严格对应 BuildType。
- 预检失败不调用 PlayerExecutor；成功/异常/取消恢复字段；Apply 中途失败；一项 Restore 失败仍恢复其他项且不提交；磁盘只读/替换失败；编号状态外部漂移；重复执行/重入；重载 journal 及第三值冲突；已提交 attempt 不重复 +1；提交后镜像失败能修复。
- 真实 Editor 行为：新设置页/唯一菜单、脏草稿/重载、按模板有效 Core 隐显/旧窗口失效；Editor 选 Release 仍能使用 GM；两套 GM 的展开/时间/确认/收藏/手势定向回归；普通设置帧率、showcase 背景、InitializeUI 正常。
- GM 测试用反射桥接 Assembly-CSharp 的现有类型，或具名 Editor 执行探针，不为测试把包反向引用 Game。Editor 的 Policy 永远允许，不能通过改常量/造假宏“模拟 Release 编译”冒充 Player。

事务替身和故障注入只在测试程序集/internal adapter 内，不新增可在正式 Player 打开 GM 的开关。新增过滤预计合计 2—10 分钟，首次导入/编译另计；若实际估计变成长时，仍先取得授权。

### 8.2 真实 Player 的最小完整签收集合

建议在当前 Windows Editor 以 Windows64 完成以下 **5 次构建及运行**，用相同实际 base 场景与模板来源，避免替换为空壳演示项目：

| 编号 | 构建入口与组合 | 关键观察 |
| --- | --- | --- |
| P1 | 新管线 dev × Dev | metadata=dev/Dev；真实 Development/GM 可用，两套页、时间/注册执行/收藏与普通业务正常 |
| P2 | 新管线 dev × Release | 四段版本/BuildNo 正确；GM 不初始化，旧/新直接调用/控件事件/注册回调均无副作用；普通 UI/背景/帧率正常 |
| P3 | 新管线第二环境 × Dev | 新环境 ID/显示名/参数随请求入包，GM 不受环境名限制 |
| P4 | 新管线第二环境 × Release | 同环境能 Release；无调试位，直接调用仍无效；与实际独立 Profile 覆盖复用结合 |
| P5 | 原生 BuildPipeline（非新 Runner）非 Development + 残留 GAME_DEBUG | 不依赖新页/metadata，GM 仍隔离；不推进 Ember 编号。GAME_DEBUG 放在可恢复的临时 Profile 自定义 defines 中，不改共享宏后马上无域重载就 build |

P5 通过 Unity MCP 调用 Unity 公开原生构建 API；不要求自动点击原生 UI。它必须是真实 Player 编译/运行，不能只读源文件条件分支。P1—P4 至少一例无 profile、一例真正独立 profile（并含不同场景 override 与正常 Player 配置覆盖），每例保存请求/最终 options/metadata/实际行为/恢复快照。结果记录不把验证样本当可发布产品。

为直接执行防线，使用本任务拥有的临时 Player witness（普通编译条件，不能强制 UNITY_EDITOR/DEVELOPMENT_BUILD），运行时从明确参数启动：注册含副作用计数器的 Provider（Release 连 Actions getter 都不能调用）、ShowGM/SwitchGM、旧/新页面与 TimeScale 回调、确认路径、Favorites、Gesture Submit/指针、直接 SoftGlassDemoActions 写接口；记录时间、计数、偏好前后值及无异常。调用正常帧率/背景接口证明普通依赖仍可用。见证代码按实际运行声明放入临时 Assets 路径并通过 Unity 编译，完成后恢复/清理再编译；不进入模板、正式发行或包 API。不以 witness 自身的断言报告取代必要截图/可见 GM 与普通 UI 观察。

Release 产物增加静态程序集检查：GM 可执行体不存在或为无操作分支、类型/Binding 壳仍有效、无 GAME_DEBUG 绕行。该检查作为 Player 证据补充，不能替代上述运行。

Android 实现最少做 APK/AAB 配置、目标/版本投影、恢复的定向检查；建议在工具链可用且另获授权时加一次真实 Release APK 构建，检查 manifest versionName/versionCode 与 packaged build-info.json、编译边界。无设备时运行/触屏一律待验证，不称 Android Player 已实测。若不能实际构建，最终支持表写“实现支持，未完成 Android 实际构建/运行验证”，由独立验收依 AC11 明确签收这项限制，不能伪报已验证或悄悄删 Android 支持。

### 8.3 长时授权点与不确定性

本 D1 不触发任何编译/测试/构建。用户的完整模式及功能授权不自动授权本节长时构建。实施完成可编译的候选后，由主聊天给用户具体范围再取得明确授权：

- Windows64 五例首次 URP/脚本/资源构建单次粗估 5—20 分钟，后续约 1—10 分钟，总计约 15—60 分钟或更长；若当前 IL2CPP/着色器/字体导入/外部工具链导致超出此范围如实更新，不拆成五次规避长时授权。
- Android IL2CPP ARM64 首次可能 15—60+ 分钟，Gradle 网络/SDK license/签名/驱动不确定；单列构建与设备运行许可，不自动切平台或安装工具链。
- 当前无真实构建耗时基线，以上仅预算。无需为 D1 提前询问用户。缺授权/模块/设备时完成独立可做部分，明确待验证状态与恢复入口。

成功/失败/取消事务用例多数可由实际 Runner + 测试执行器快速验证；至少一次真实 Unity 构建成功验证完整投影/恢复。真实原生取消若触发时机不可控，记录真实观察范围；模拟取消覆盖只能称事务测试，不冒充已观察 Unity 原生取消。

### 8.4 R/AC 追踪与验收证据要求

| AC | 实施/验证入口 | 必要证据，未覆盖不得通过 |
| --- | --- | --- |
| AC01 | 设置页、菜单、配置 | 页面/菜单真实状态、保存重载、具名错误、受支持目标发起结果 |
| AC02 | Environment 数据模型/页 | dev + 第二环境往返、非法/重复/删除当前选择 |
| AC03 | 请求/metadata/Policy | 四个组合的模型及 P1—P4 产物和行为对应 |
| AC04 | 本节 GM 审计、P1—P5 | 初始化/入口/直接执行/控件/残留宏、原生非 Development 的真实 Player 证据 |
| AC05 | Release 壳/普通依赖 | 启动无新增错误，Binding 类型有效、普通背景/帧率/设置正常；资源保留说明 |
| AC06 | Registry/Profile/预检 | 有/无有效 Profile 的真实执行与场景一致；目标/模块/输出/调试等失败前置检查 |
| AC07 | 版本/平台投影 | 边界测试、manifest/Application.version/build-info，Release 真实 flags |
| AC08 | 事务/恢复 | 四类终态、恢复逐字段快照/故障、编号提交/漂移/断点恢复；模拟与真实明确区分 |
| AC09 | Result/BuildInfo/State | 每次 attempt（含预检失败）、编号前后、成功权威状态及失败残留标记、错误链 |
| AC10 | Unity MCP/增量测试/Player | 本轮编译及域重载新鲜证据、Console、过滤范围与实际 Player 验证，不借历史报告 |
| AC11 | 平台支持表/耗时/许可 | 实现/静态/事务替身/真实构建/真实运行分列；Windows、Android 与未支持平台差异 |
| AC12 | 文件/程序集/工作区 | 单向依赖、最小阶段结构、无范围外空壳、保护文件指纹与未执行的模板/发布动作 |

## 9. 只读来源、API 核验与开放项

已读本仓库 AGENTS/CLAUDE、实际包内公共 ai-workflow/ai-handoff-template、架构/目录/通用字典/Unity 验证规则；设计参照编码规范和 API 速查相关入口。实施编写 C# 前仍须按规则完整阅读编码规范/API 速查。没有调用 Unity MCP，故没有必要读取 orchestrator 后再查询；本方案不以 MCP 不可用为阻断。

本轮在 requirements.md 索引基础上只定向核对 Burner2 的 BuildNumberState.Complete（约199起）与 PlayerBuildStep（约224、280起）的成功提交/版本快照机制，及 BuildLifecycleUtility 的锁/恢复结构；不复用其完整 Baseline、加密或发布框架。Burner1 沿用需求中的参考，不重扫、不修改两个工程/缓存。

Unity API 证据有两层：

- 本机 `6000.5.4f1/Editor/Data/Managed/UnityEngine/UnityEditor.CoreModule.xml` 确认 BuildPlayerWithProfileOptions.buildProfile/locationPathName/options（没有新版本才有的 extraScriptingDefines 字段），BuildPlayerProcessor.PrepareForBuild、BuildPlayerContext.BuildPlayerOptions 和 AddAdditionalPathToStreamingAssets(string,string)。本轮只读 XML，另以 Mono.Cecil 只读 UnityEditor/CoreModule 元数据确认实际成员/原生 Profile setting 路由结构；没有加载/执行 Unity 产品逻辑，没有向 Editor 发运行时探针。这不证明实际 Editor 状态或写设置恢复成功。
- [Unity 6.5 BuildPipeline.BuildPlayer](https://docs.unity.com/en-us/engine/6000.5/script-reference/unityeditor/buildpipeline/buildplayer) 要求 Profile 使用专用重载，且提醒符号变更需域重载后生效；本方案依此避免运行前直接 SetDefines 的错误时序。
- [BuildPlayerWithProfileOptions 6.5](https://docs.unity.com/en-us/engine/6000.5/script-reference/unityeditor/buildplayerwithprofileoptions) 与本机 XML 的字段一致；不按 6.7 API 设计 6.5 的额外宏注入。
- [Build Profiles window reference 6.5](https://docs.unity.com/en-us/engine/6000.5/manual/building-and-publishing/build-settings/build-profiles-reference) 说明活动 Profile 的 PlayerSettings API 与覆盖值关联，以及 profile defines 为叠加；恢复必须覆盖实际活动对象。
- [Android bundleVersionCode 6.5](https://docs.unity.com/en-us/engine/6000.5/script-reference/unityeditor/playersettings/android/bundleversioncode) 的分架构限制进入版本预检。
- [Debug.isDebugBuild 6.5](https://docs.unity.com/en-us/engine/6000.5/script-reference/unityengine/debug/isdebugbuild) 是运行门控依据，仍须真实 Player 验证。

无阻断 D1 交付的需求缺口。以下实施/验收项保留，不能提前当已完成：有效 Core 配置解析；活动 profile/target 与公开开发设置 API 的实际投影/恢复；旧 GM 受管块外围包装在中心再生成后的保持；真正独立 Profile 与普通业务的 Player 路径；Windows 五例长时许可；Android 工具链/真实构建及设备限制。若 API/生成器行为与上述假设不符，实施记录具体反证后回交主聊天安排 D1 定向返工，不自行降低 AC。
