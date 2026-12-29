> 正式归档副本。记录中的 `evidence/`、`prompts/`、`player-witness/` 等相对历史路径统一映射到完整原件目录（原路径 `../../../.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/originals/`）。当前状态以 [handoff.md](handoff.md) 为准。

# I1：构建管线与 GM 隔离实施回执

任务 `20261124-build-pipeline-gm-isolation`，R1 / D1，2026-11-24，Asia/Shanghai。实施聊天 `01a20b99-cf6f-7f20-bc41-9f84d306e5f2` / local；主聊天 `01a20b69-199d-70a0-892d-e895004b04b7` / local。本轮是实施自检，不是独立验收。当前真实 Player/Android 构建均未授权、未执行，任务整体不能标为验收完成。

## 交付范围与文件

- 新增 `Packages/com.ember/BuildPipeline/Runtime/`：独立 Runtime asmdef，`EmberDevelopmentPolicy`、构建信息 DTO 与显式 StreamingAssets 异步加载；不依赖 Game/Editor，无新 Manager。
- 新增 `BuildPipeline/Editor/`：独立 Editor asmdef；共享设置/环境、请求快照、平台及预检、只读 Profile 检查、原子 State、逐字段事务/journal、Runner/Player adapter、最终 options/metadata processor 和独立设置页。
- 菜单 `Ember/Build/构建管线` → `Project/Ember/Build`，通过有效 Core 的 ConditionalMenu 登记并在操作时复查。共享配置显式保存，草稿/外部文件冲突拒绝覆盖；本机偏好仅用于非关键选择。共享配置/正式成功 State 在本轮工作区均未创建；测试使用独立临时路径，没有推进产品 BuildNo。
- 新增 `BuildPipeline/Tests/Editor/` 四个具名测试类。原生执行器实际调用 Profile 专用重载或无 Profile 的显式非空场景列表；Player adapter 包含实际平台预检和执行两项边界，故障测试替身明确模拟这两项，不能算真实场景/构建通过。
- GM 修改仅在当前 `Assets`：GameInit 保留 InitializeUI；Show/Switch、Registry、Favorites、旧/新 GM 页和相关 Item、手势/命中/HUD/拖动/布局编译隔离。Release 保留原类型、Binding、脚本 GUID、序列化字段及无副作用接口。新增 `GMPage.Release.cs`、`GMReleaseView.cs`，子 Logic 不借普通父 Page 关闭页面。
- 新增 `SoftGlassDemoBackground.cs` 承接普通视觉；Showcase、ExtensionExample、Contrast 改用它。`SoftGlassDemoActions` GM 写接口在 Release 无操作，读/动画保留兼容。普通帧率 Policy 未改，Controls 只限制 GM 宿主。
- 新增公共手册 `Packages/com.ember/Documentation~/manual/build-pipeline.md` 并在包 README 入链；更新 `Assets/Game/Documentation/base/soft-glass-ui.md`。未改 `Templates~`、`ParentSnapshot~` 或缓存，也未保存/Bump/提交/发布/升级消费端。
- 非激活见证准备稿见 player-witness/README.md（原路径 `../../../.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/originals/player-witness/README.md`），不是已编译/运行的 Player 证据。

完整文件及哈希索引由 `evidence/file-index.json` 承接。原字节备份见 `evidence/backup-manifest.json` / `evidence/originals/<sha256>`；再生成专项备份见 `evidence/regen-before.json`。

## 关键行为与边界

Environment 为稳定字符串 ID 数据；默认 dev，支持任意第二环境及参数。BuildType 独立；AppVersion 严格三段，每段0—65535，ResourceRevision非负Int32，四段资源版本不作为流水号。BuildNo全项目成功序列，种子/高水位显式只增；成功编号和完整成功结果同一次原子 State 写入。失败、取消、恢复失败、输入/状态漂移均不提交；提交后的镜像错误不能回滚或再加编号。

先创建 attempt结果，再校验配置；变更前持久化 journal 的原值/应用值，逐项应用/回读/恢复。第三值恢复冲突保留现场；一个字段失败仍恢复其他字段。重载/中断保留具名恢复入口，重新获取项目锁，不重放构建、不自动补提交。原生入口无受管上下文时不虚构metadata/Environment/编号；GM隔离仍由实际编译分支和 Debug.isDebugBuild 决定。

当前实现支持 Windows64 Player、Android APK/AAB；不切平台/Profile，拒绝其他目标/Server/多目标/不支持的导出模式。Profile options 是叠加值，Prepare 核对真正 options、target/subtarget、scenes、输出，report 再校验；Release拒绝实际Development/调试位。表格和多语言处理器由Unity原生流程各调用一次，Runner不重复调用。metadata只附加到StreamingAssets，无临时Assets C#/Resources。

## D1 实际 API 核验与偏差

1. Unity `6000.5.4f1` 已通过 MCP 活体确认 `BuildPlayerWithProfileOptions` 与 `BuildPlayerProcessor`。原编译触发 Script Updating Consent，用户经主聊天确认点击 “Yes, just for these files”，Unity 将 `PlayerSettings.Android.useAPKExpansionFiles` 更新为 `splitApplicationBinary`。未绕过弹窗或替用户点击。
2. 阻塞期间 UI 窗口清单未出现目标工程，被误当作可能关闭；后续用户截图证明是原生模态阻塞，已更正并暂停请求直到用户确认关闭。它不构成“工程关闭”的最终结论。原编译结果未明期间没有重复提交；恢复后核原结果，再普通 Refresh 发现新文件并显式 scripts 编译。
3. `BuildProfileQualitySettings` 实际为 internal，`CreateComponent<PlayerSettings>()` 也不是公开可用的 Player 覆盖创建途径。短时 Profile fixture 只覆盖真实独立 Profile 的场景来源、平台开发字段及恢复；Player/Quality 覆盖的真实执行仍需 P4 由 Unity 正式配置后验证，未用私有反射写字段伪造。
4. 当前 Unity 没有公开 Profile target/isMultiTarget/compression getter及压缩setter。实现增加**只读** SerializedObject 的精确字段适配，契约变化即拒绝；所有临时设置 mutation仍走公开API。源码元数据核对表明 Profile重载会把压缩位OR进options；冲突时预检要求在Unity显式对齐Dev=Lz4、Release=Lz4HC或None，不私改设置。此为D1允许“公开API无法调整时要求作者先对齐”的具体落点；成功Profile真实构建未据此提前通过。
5. 实测 Mono `File.Replace` 在本机工作目录偶发 Win32 1175。独立30次原子写探针出现4次，临时目录的12次对照未出现；不能据此断定具体占用者。实现保留原子替换并在同一候选完整、目标指纹不变且错误属于32/33/1175—1177时最多5次短重试（累计等待上限300ms）；替换已完成则以精确内容回读协调；不退回删旧文件再Move。新增40次连续原子写回读用例通过。
6. 用户既有全局场景 `Assets/Game/Scenes/TopdownArena.unity` 失效。真实预检正确拒绝，原全局列表未修剪。事务故障测试改为明确模拟平台预检+Player边界，独立Profile/全局字段测试及预检防线分别承接，不能把模拟结果当原场景可构建。
7. 额外真实Profile探针发现字段恢复后dirty仍为true；已补原Profile/平台序列化内容SHA-256、磁盘原指纹和原dirty状态守卫。仅全部恢复且完整内容/文件均未漂移时用公开ClearDirty恢复原状态；额外变化保留现场并Failed，不清用户改动。真实构建若Unity/第三方callback保存了Profile导致磁盘漂移，将保守阻断提交，需真实P4核验，不能宣称此路径已通过。
8. 设置页未保存草稿现在存于SessionState，随域重载恢复原草稿及原磁盘指纹；身份变化禁用操作但保留内容，外部文件变化仍阻止保存。显式重载或成功保存才清草稿。

## 实际验证

### 编译、域重载与 Console

- 已通过 Unity MCP 普通 `AssetDatabase.Refresh()` 发现新增源码，再显式 `CompilationPipeline.RequestScriptCompilation()`；已有脚本后续使用 `refresh_unity(scope=scripts,compile=request)`。未使用scope=all/assets强刷字体，未运行dotnet/BatchMode/日志轮询。引擎实际字体导入次数未测量，未知。
- 已确认多次本轮编译完成、域重载、idle/non-updating与新程序集MVID；`evidence/compile-state.json`、`loaded-assemblies.json`、`compile-console.json`保存其中一轮证据。最终轮状态另存 final-compile-*。
- 编译中曾因新增背景文件尚未被发现失败；普通Refresh后解决。夹具引用internal Quality类型导致的7条编译错误已删除错误用法并重编译解决，不是产品程序集错误。

### 定向 EditMode

首轮job `86fc95f57c85425da17a24396d74f642`：30项，23通过/7失败，2.27秒；失败链及堆栈见 `evidence/tests-01.json`。修复后job `df8d384bd6e042ab877524ca29639e50`：31/31通过、0失败、0跳过，7.7905秒，见 `tests-02.json`。

过滤仅四类 `EmberBuildConfigurationTests`、`EmberBuildPreflightTests`、`EmberBuildTransactionTests`、`EmberBuildProfileIntegrationTests`。覆盖环境文件/JSON往返及四组合、非法/重复/缺失选择、版本边界、Android编号边界、实际options矛盾、保留宏、危险输出、原子State/漂移/连续写入、部分Apply/Restore故障、第三值恢复、Runner模拟成功/执行异常/取消/外部编号漂移、预检失败记录、真实有/无独立Profile字段投影和恢复、场景override/global来源及原活动状态恢复。最终存储格式补强后的相关复验job `5c8b5b31489341ab8fee0995702b981e`（配置/事务/Profile三类31/31，6.1872秒）见 tests-03；它与tests-02的六项Preflight合计37个独立用例全部通过。dirty状态修复首轮相关复验tests-04为8通过/1失败（5.182秒），暴露Profile平台设置为managed reference、不是Unity对象引用。已修正只读适配，根Profile内容hash覆盖其托管设置，不再把managed reference读为pptr；最终复验job `1c9fecf80f4141ab88ac15db3db6656b` 为事务/Profile两类9/9通过、0失败/跳过、5.0697秒，见tests-05；原dirty状态在真实临时Profile中已断言恢复。不把未跑的真实Unity取消当已观察。

### Editor 行为与再生成

- 菜单执行返回true，打开Project Settings；原FrameworkScene为唯一已打开场景且dirty=false。见 `settings-menu.json`。MCP静态菜单资源未列出动态菜单不能据此判菜单不存在，实际ExecuteMenuItem成功为本轮入口证据。尚未完成所有身份/模块变化的实际菜单视觉矩阵。
- 普通Play启动：GameLauncher已初始化，状态Main，Policy=true；柔光GM opened/展开，时间0.75→原值同步恢复，Registry样本2项与执行成功，普通背景写接口正常，Submit回调1次。
- 切到Legacy（只换运行期presentation、不改Config），面板可展开，时间0.8→原值恢复；普通设置Popup打开，非GM帧率控件active/subscribed=true。收藏在本任务唯一命名空间Toggle/Contains成功，结束删除该测试偏好并恢复原命名空间。Console错误0；已退出Play。
- 截图 `editor-soft-gm.png`、`editor-legacy-settings.png`；探针JSON见editor-*.json。未进行真实指针550ms长按、右键、危险确认全链或退出按钮点击；这些仍是待补行为，不因Submit/Registry通过而归为全手势通过。
- 旧GMPage通过 `EUIBindingCodeGenUtility.TryRegenerateCode` 成功，ClassPath=Framework、Framework模式、12绑定；逻辑/外围包装/受管块/Prefab/GamePages原字节保持。Binding仅更新时间，核对差异后恢复生成噪声的原字节，无手改绑定字段。证据见regen-before/result与diff。

## AC 覆盖与未覆盖

| AC | I1 实际覆盖 | 当前结论/仍需 |
| --- | --- | --- |
| AC01 | 独立页/菜单打开、模型保存重载与错误、Runner集中入口 | 部分覆盖；最终真实受支持目标发起/结果及完整UI操作验收待做 |
| AC02 | dev稳定ID、第二环境与参数、重复/非法/缺失选择测试 | 模型/持久层覆盖；GUI完整增删交互待独立验收 |
| AC03 | 四个Environment×Type请求/metadata模型一致，Editor Policy不受Release选项影响 | P1—P4真实产物/运行待验证 |
| AC04 | 当前GM执行体/直接写接口编译隔离，Editor相关行为通过 | Release/原生GAME_DEBUG实际P2/P4/P5及完整手势/确认待验证 |
| AC05 | 壳/Binding/GUID保留，普通背景/设置/启动Editor通过；资源保留已说明 | Release启动、残留Prefab与普通业务实际运行待验证 |
| AC06 | 复用Registry、Profile专用重载、真实Profile场景来源/字段恢复、预检与实际options防线 | 全局失效TopdownArena需处置；正常Profile专用真实构建/覆盖待验证 |
| AC07 | 版本边界、四段版本独立编号、Android编号校验、Releaseflags测试 | Application.version/manifest/build-info真实产物待验证 |
| AC08 | 真实Runner+模拟外部边界成功/异常/取消、部分Apply/Restore/第三值、编号漂移；有/无Profile恢复 | 至少一次真实成功投影/恢复、原生取消及更完整恢复/镜像故障验收待补 |
| AC09 | 每attempt日志、原始失败输入、模拟结果字段、成功编号+完整结果一次提交 | 真实产物对账/metadata冲突及镜像修复路径待验证 |
| AC10 | 本轮MCP编译/域重载/Console、定向EditMode和短Play | Player验证未覆盖，不能整体通过 |
| AC11 | 支持/模型/模拟/Editor/真实Player分列，预算/未授权/场景与API限制记录 | Windows/Android实际构建运行均待授权 |
| AC12 | 单向程序集、配置请求执行结果分工、Assets限定、原字节保护 | 静态/工作区自检；未执行模板保存Bump提交发布升级 |

## 真实构建授权与主聊天后续

1. 先核对本候选及独立验收范围；全局失效TopdownArena由用户决定如何处理，或显式授权临时有效全局列表并按原字节/原活动配置恢复。不要为了“预检通过”删除原用户修改。
2. Windows P1—P4为dev/第二环境×Dev/Release；P5为原生非Development+临时Profile残留GAME_DEBUG，共5次真实构建**及运行**，约15—60分钟或更长。至少一例无Profile、一例真实独立Profile且含Player/Quality覆盖；签收实际options、metadata、编号/恢复、普通UI与GM直接防线、截图及程序集。未覆盖AC03—AC10需要这些证据；不能用当前模拟产物替代。
3. Android APK/AAB模型与字段恢复检查不等于Android构建。另授权一次IL2CPP ARM64 Release APK约15—60+分钟；切平台、SDK/Gradle许可证/网络/签名、设备安装运行单列。没有设备则实际触屏/运行继续待验证，保持“实现支持，未完成实际构建运行”。
4. 按见证README导入/编译本任务独有witness，复核并补齐缺失行为；完成后清理witness并再次编译。当前准备稿未激活。
5. 主聊天安排独立验收及必要返工。本轮不创建下一阶段、不反向发消息、不提交。所有Task/evidence保留，未归档清理。

## 最终保护与运行状态（收尾核对）

原字体9项、EditorBuildSettings、QualitySettings与slnx共12文件最终逐字节/哈希核对见protected-final.json。Unity生成的slnx新增三条项目项已单独留diff，只有证实去除这三条后仍与原稿一致才恢复原字节。GM原有Binding均保留；正式再生成的唯一时间戳噪声已经回退。当前无活动独立Profile、目标Windows64、非Play，bundleVersion及开发位恢复原值；临时Profile资产已删除，仅本任务创建且空的Build Profiles目录可清理。具体最终状态见final-runtime-state.json。

最终补充：设置草稿加载探针从SessionState恢复AppVersion=2.3.4，并恢复所有原SessionState键（draft-recovery-probe.json）；最终候选Editor程序集MVID=`ff94bf25-88ab-4ebf-9f5a-c3a9e7debb44`，Tests=`a63ba78b-f0b4-4231-a740-ec36fb499031`，Runtime=`d1250cf9-98b2-41e4-a815-a103fcf1f781`。任务文件索引共80项（含46个C#与3个asmdef及其meta/文档），保护12/12一致，既有GM meta31/31一致。最终增量测试37个独立用例均有通过证据（tests-02/03，相关变更再由tests-05复验），没有全量测试或Player通过声明。所有临时Profile已移除，任务创建的空Build Profiles目录已通过AssetDatabase删除；source/Binding无待生成差异，Git diff --check未发现空白错误。

I1本轮结束：当前Assets/包源码候选、已授权短时自检及交接完成；整体仍待主聊天收取、独立验收与真实构建授权。尚未完成的AC与实际Player/平台事项保持原表，不标通过或归档清理。
