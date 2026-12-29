> 正式归档副本。记录中的 `evidence/`、`prompts/`、`player-witness/` 等相对历史路径统一映射到完整原件目录（原路径 `../../../.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/originals/`）。当前状态以 [handoff.md](handoff.md) 为准。

# V1：构建管线与 GM 隔离独立验收

- 任务：20261124-build-pipeline-gm-isolation；需求 R1；方案 D1；实施候选 I1。
- 日期：2026-11-24（Asia/Shanghai）；验收聊天：01a20bd0-8e2e-7fa1-9dc1-9de288c37e7f / local。性质：独立阶段直接检查实际源码、契约和证据，不是实施自检。
- 输入：handoff H6、requirements R01—R08 / AC01—AC12；实施已结束，未与实施并行修改基线。
- **结论：V1 不通过，需要先返工 V1-001（P1）**。另有真实 Player 和交互证据缺口，不把它们误记成已证实实现缺陷。任务未完成，不归档清理。
- 本轮未修改产品源码/测试/配置，未执行 Player 构建、切平台、安装设备、全量或长时测试；未保存/Bump模板、提交、发布或升级。

## 候选与证据核对

独立核对 `evidence/file-index.json` 的 80 项路径/大小/SHA-256，全部匹配；`protected-baseline.json` 的 12 项全部匹配。短时探针结束后再次核对仍为 80/80、12/12。Git HEAD/分支沿用 H6，未切换。没有修改 Templates~、ParentSnapshot~ 或 PackageCache。

通过 MCP 确认当前工程路径及唯一实例，Unity 6000.5.4f1，Core有效、Windows64、无独立活动Profile、非Play。已加载 Runtime/Editor/Tests MVID 分别为 `d1250cf9-98b2-41e4-a815-a103fcf1f781` / `ff94bf25-88ab-4ebf-9f5a-c3a9e7debb44` / `a63ba78b-f0b4-4231-a740-ec36fb499031`，与 I1 最终编译证据一致。MCP编译状态的开始/结束/域重载时间也与最终轮一致。因此复用 `final-compile-request/state/mvid/console.json`，没有为纯验收文档重复请求编译。

已审阅四类实际测试源码和 tests-02/03/05 的范围：37个不同用例有通过证据，最终dirty/managed-reference受影响部分9/9复验通过。本轮没有重跑这批用例。事务Runner测试明确用模拟平台预检和Player执行器，不能证明有效全局列表、Profile真实构建、Release编译或产物通过。

独立新增短时核验：

| 方法 | 结果 | 证据 |
| --- | --- | --- |
| 源码直审设置/请求/平台/预检/Runner/processor/State/事务；对照Unity本机托管程序集IL | Profile专用重载及场景来源正确；options是OR合成，最终严格复核具有必要性。未发现原生非Development+GAME_DEBUG授予GM路径 | `evidence/v1-unity-options-il.json`；实际源码 |
| 临时独立Profile，Snapshot→Apply→仅保存该fixture→Restore→再次Restore | **失败：合法临时字段落盘后，两次恢复都报磁盘漂移**；未执行Player | `evidence/v1-profile-save.json`；`evidence/v1-profile-save/journal.json` |
| 无Profile，真实Snapshot/Apply，模拟进程中断后按PendingPaths精确返回路径调用Recover | 通过：检测journal、恢复bundleVersion、记录Failed/NotExecuted、committedBuildNo=0、不创建State、清journal；没有执行Player | `evidence/v1-named-recovery.json` |
| 最终状态/Console/保护核对 | 无Profile/Windows64/非Play；bundleVersion=0.1.0，开发/调试/Profiler/Deep/Wait=false；pending空；共享配置/正式State仍不存在；单场景非dirty；Console错误0；80/80与12/12匹配 | `evidence/v1-final.json` |

临时Profile及任务创建的空 `Assets/Settings/Build Profiles` 已通过AssetDatabase删除，未使用SaveAssets保存用户资产。保留的探针journal位于任务evidence，不在生产PendingPaths目录。具名恢复探针的临时attempt已清理。探针早期曾因重复Mono.Cecil引用及非精确路径表示被工具/guard拒绝，修正为只读反射和PendingPaths原始返回值后取得上述最终结果；这些不是产品编译或恢复失败。

## 逐项需求结论

| R | 结论 | 依据及边界 |
| --- | --- | --- |
| R01 | 失败 | 独立页、规范菜单和复用接线存在；活动Profile正常临时投影经过保存时不能完成构建事务，见V1-001。真实集中发起仍待授权 |
| R02 | 待验证 | 稳定dev及数据扩展/往返/选择契约通过；环境在真实产物及实际结果中的对应待P1—P4 |
| R03 | 待验证 | 模型四组合与不依赖环境的Policy正确；实际Dev/Release矩阵待P1—P4 |
| R04 | 待验证 | 当前执行体/壳/宏和普通依赖直审未发现新隔离缺陷；Editor有限行为有证据；P2/P4/P5真实Release及完整交互未覆盖 |
| R05 | 待验证 | 版本、资源修订、独立编号及平台投影模型通过；Application.version/manifest/包内metadata尚无真实证据 |
| R06 | 失败 | 声明Windows64/Android，场景/Profile专用路径正确，但V1-001破坏正常Profile构建及恢复；真实平台覆盖仍待验证 |
| R07 | 失败 | 原子成功State、失败/取消不推进及普通具名恢复基本契约成立；合法保存边界导致Profile不可恢复，见V1-001 |
| R08 | 通过 | Runtime/Editor分离，配置、请求、平台/预检、执行、事务/State和结果职责清楚；无热更/CI空壳或Game反向依赖 |

## AC01—AC12 逐项验收

“通过”仅覆盖本表定义的可观察标准；“待验证”包含可确认子项，不代表已观察整个AC。真实Player相关项未以源码、Editor或模拟替代。

| AC | 结论 | 实际核对与证据 | 未完成/问题 |
| --- | --- | --- | --- |
| AC01 | 失败 | SettingsProvider PAGE=`Project/Ember/Build`；ConditionalMenu=`Ember/Build/构建管线`；I1 `settings-menu.json`确认实际打开。Load/Save指纹guard、SessionState草稿及具名错误存在，模型保存重载通过 | V1-001影响从此页正常完成Profile构建。完整GUI编辑/增删及真实构建发起/结果待验证 |
| AC02 | 通过 | Settings.Validate要求保留dev、ID格式/ordinal唯一/显示名/参数；实际文件往返测试覆盖prod参数和默认Type。Freeze未知选择明确失败，页面删除选中环境后只显示占位、不自动回退 | 依据源码+候选匹配的模型/持久层证据签收；未宣称做完所有GUI点击矩阵 |
| AC03 | 待验证 | EnvironmentTypeMatrixRoundTrips四用例直接冻结四组合并验证info/参数/options，Policy在Editor始终true | P1—P4实际包内环境/Type/GM与结果对账未执行 |
| AC04 | 待验证 | 启动ShowGM及旧GMPage整体执行体以UNITY_EDITOR/DEVELOPMENT_BUILD隔离；Policy还查真实Debug.isDebugBuild；新旧页、Registry、确认、Favorites、Gesture/CircleHit、HUD/拖动/布局及SoftGlassDemoActions写入口均有Release壳。GAME_DEBUG未参与资格。I1 Editor展开/时间/Registry/Submit有有限行为证据 | 没有非Development Player执行证明；P2/P4/P5、真实550ms长按/右键/危险确认全链仍待。未发现需另立缺陷的静态绕行 |
| AC05 | 待验证 | Binding partial/同名类型/MonoBehaviour序列化字段和原GUID保留；Release Register不访问provider.Actions，事件不存回调，写接口无操作。普通背景拆到SoftGlassDemoBackground，普通帧率Policy/InitializeUI保留。Editor普通设置/启动有证据 | Release残留Prefab、Binding装配、普通设置/背景/帧率与启动需P2/P4实际运行；GM资源明确保留，不声称已裁剪 |
| AC06 | 失败 | Registry有效来源被复用；有Profile使用专用重载，无Profile传显式启用场景；预检检查目标/模块/Server/dirty/场景/路径/保留宏，Prepare复核实际options。独立Profile场景来源已有Editor探针 | V1-001：与既有必经Localization保存边界不兼容。Player/Quality覆盖P4未测。原TopdownArena失效预检拒绝正确，不是新增问题 |
| AC07 | 待验证 | 三段各0—65535、无前导零；ResourceRevision非负Int32；四段自动组合；BuildNo全项目独立上限和Android分架构边界；bundleVersion=三段、AndroidCode=BuildNo。模型边界/Release矛盾位通过，Android字段无切平台恢复通过 | 真实Windows版本字段、Application.version、APK/AAB manifest、build-info和Release flags待产物；Android字段探针不是Android执行 |
| AC08 | 失败 | Runner用单次State提交成功结果及编号；预检失败、模拟成功/异常/取消/状态漂移，部分Apply/Restore及第三值测试已覆盖。V1补具名中断恢复通过。恢复错误不会伪报成功 | V1-001：临时字段被合法保存后无法恢复完成。真实成功/原生取消、已提交镜像故障修复/崩溃重启、完整Profile覆盖仍未验证 |
| AC09 | 待验证 | attempt先写初始result，再冻结；原始非法输入保留；request含环境/Type/版本/编号/目标/路径；BuildReport步骤/错误被收集；唯一State权威成功点和result镜像、Failed/Cancelled语义成立 | 尚无真实成功产物对账；metadata同名冲突完整链及提交后镜像故障恢复未动态覆盖。不能把模拟小文本文件当可用产物 |
| AC10 | 待验证 | I1主动编译请求、完成/域重载及新MVID经V1复核匹配；Console错误0；37个相关用例有通过证据，最后9/9为受影响复验；旧GM再生成字节保持有证据 | D1要求的Player签收未完成；没有重复全量/长时测试，也未借历史GM任务证明本轮Release |
| AC11 | 通过 | 公共手册、I1及player-witness README清楚分列实现支持/模拟/Editor/真实构建运行；Windows64、Android、其他拒绝目标有边界，P1—P5及Android未授权和预算可追踪 | 签收文档诚实说明限制；不代表Windows或Android已构建通过。后续实际执行仍须回交结果 |
| AC12 | 通过 | asmdef方向正确，Runtime无Editor/Game，Editor独立；Runner/事务/State/请求分工，无资源热更或CI空实现。候选80/80、保护12/12；绑定/GUID专项证据仍匹配；仅Assets维护源接线 | 模板保存/Bump、提交、发布、消费升级均未执行；不得因此宣称模板已分发 |

## V1-001（P1）：合法保存临时 Profile 字段使构建事务持续停在恢复冲突

- **状态：已确认实现缺陷，未修复。受影响 R01/R06/R07；AC01/AC06/AC08。** 应先返工，再进行真实Player授权和P矩阵，避免明知正常路径存在问题仍消耗长时构建。
- 主路径：`Packages/com.ember/BuildPipeline/Editor/EmberBuildTransaction.cs:174`—179（特别是175行硬比较原Profile文件指纹）；同文件106—111、126—136应用临时字段，209—212具名恢复复用相同判断；Runner在恢复错误后拒绝成功提交。
- 既有真实构建触发链：`UIExtension/Editor/Localization/EmberLocalizationBuildProcessor.cs:14`调用每个source的Save；`EmberLocalizationEditorService.cs:130`调用`AssetDatabase.SaveAssets()`。当前工程确有`Assets/Ember/Editor/Localization/common_ui_text.asset`（V1 MCP确认），不是仅假设未来三方插件会保存。
- **预期：** 同一活动Profile内，由本次事务引入的标量临时设置，即使经过正常Unity保存/既有构建callback，也应能安全恢复原持久值/dirty状态；真正额外修改仍应保留并拒绝覆盖。成功构建应可完成恢复并提交编号，失败构建也应能从具名入口恢复。
- **实际：** Snapshot只记原文件指纹，Apply通过公开API置Profile dirty；保存把本次应用值写入Profile文件。Restore把标量恢复到原内存值后，文件指纹仍是应用态，因此175行持续失败。再次Restore仍失败，具名Recover也走相同分支。真实Runner将result设recoveryRequired/Failed、不推进BuildNo且保留journal，后续构建被PendingPaths阻止；用户Profile磁盘仍可能留着本次临时值。不能将本系统正常副作用当未知用户漂移长期挂起。
- **最小无Player复现（V1已执行）：** 用公开CreateBuildProfile创建仅本任务拥有的Windows Profile并保存/设活动；Freeze dev×Dev、AppVersion=1.2.3；Snapshot/Apply；仅对fixture调用公开SaveAssetIfDirty（避免全局SaveAssets碰用户资产）；Restore(true)两次。`dirtyAfterApply=true`、`diskChangedOnSave=true`，两次均在177行报磁盘漂移，尽管bundleVersion已恢复0.1.0。最后恢复原活动Profile并删除fixture，保留journal证据。
- **证据：** `evidence/v1-profile-save.json`（两次异常及路径）、`evidence/v1-profile-save/journal.json`（原值/应用值/恢复标记、原Profile指纹）、`evidence/v1-final.json`（当前本地化源及保护结果）。没有执行真实Player；“既有callback会触发相同保存边界”由实际源码及当前source存在性得出。
- **返工要求：** 协调临时Profile值与既有构建保存生命周期，识别本事务合法的应用态/恢复态持久变更并安全恢复，同时保留第三值/用户额外变化保护；不得简单删掉指纹/dirty门禁或清理未知journal。补无Player的“Apply→保存→恢复”和具名中断恢复回归；核对有PlayerSettings覆盖的对象/磁盘/dirty状态，然后交P4真实构建复验。修复方式由实施选择，验收不修改产品。

## 证据缺口（不作为实现缺陷编号）与后续顺序

1. 主聊天把V1-001交回原实施聊天；修复后交本验收阶段定向复验，更新候选指纹和主动编译/域重载/Console证据。事务/存储/平台只复跑受影响部分，不默认全量。
2. 保留用户原全局Build Settings，包括失效TopdownArena引用。主聊天统一取得具体处理决定，或有效全局场景fixture及原字节恢复的明确授权。不得偷偷删除场景以便构建。
3. Windows P1—P5（dev/第二环境×Dev/Release，以及原生非Development+GAME_DEBUG），至少一例无Profile、一例实际独立Profile且含Player/Quality覆盖；保存真实options/版本/包内metadata/编号/恢复/运行/程序集及截图证据。当前全部未执行；仍按D1预算单独授权。
4. 补Editor/Dev真实指针长按/右键/危险确认、完整设置GUI及正式身份变化下可见性/草稿保持。不要伪造正式身份或切模板破坏草稿。已有草稿SessionState探针不等于完整页面交互通过。
5. Android APK/AAB配置模型和无切平台字段恢复已有证据；真实IL2CPP Release APK、manifest/metadata、设备安装/运行均未完成。切平台、长时构建及设备动作等待主聊天具体授权；无设备时触屏/运行保持待验证。
6. 已提交成功State后的镜像写失败/修复、恢复冲突解除后的完整链、真实Unity取消，仍缺定向动态覆盖。普通未提交中断恢复现已补证，不称整个恢复矩阵已完成。

本轮结束仅表示V1独立核验及记录完成。任务仍需返工且有待验证项，未签收为完成；不创建下一聊天、不自动保存/Bump/提交/发布/升级或归档。
