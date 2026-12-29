> 正式归档副本。记录中的 `evidence/`、`prompts/`、`player-witness/` 等相对历史路径统一映射到完整原件目录（原路径 `../../../.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/originals/`）。当前状态以 [handoff.md](handoff.md) 为准。

# V3：构建管线与 GM 隔离最终独立验收

- 任务：20261124-build-pipeline-gm-isolation；R1 / D1 / I1 / I2 / I3；2026-11-24，Asia/Shanghai。
- 验收聊天：01a20bd0-8e2e-7fa1-9dc1-9de288c37e7f / local；主聊天沿用H18。V1/V2历史保留，不重写。
- 前置：原实施及交付前复核轮已结束，无并行产品修改。用户已授权Windows P1—P5及临时配置/场景/见证与原始设置恢复；明确接受“Android本轮先保留未实测的限制”。
- **结论：R01—R08 / AC01—AC12 的本轮核心范围通过独立验收，可交主聊天收束。V1-001保持关闭，I3-001本轮关闭；无待产品返工问题。** 这只签收当前本地候选和下述实际验证范围，不表示已发布、模板已保存/封存或其他平台已实测。
- 本轮没有重建Player、全量测试、改产品实现、切平台/模板、安装设备；不自行归档、提交、保存/Bump、发布或升级消费端。

## 1. 当前候选与验证方法

直接对照原requirements.md R1，而后检查当前源码、实际操作/结果、包内metadata、运行JSON/日志、截图和DLL；未将case-summary的passed字段直接当结论。

独立重算当前84项产品路径/大小/SHA-256，均匹配。相对I2只变化 `GMReleaseView.cs` 与公共构建手册；BuildPipeline Editor/Runtime/Tests保持I2候选。helper SHA-256=`b5f86493cfaf7c33459f43833f31f84c8450ee00cfc4fd0c37538fc9f0afeffa`，与冻结v2源码一致。12项原用户保护和50项I3备份路径/原不存在性最终全部匹配，见 `evidence/v3-final-protection.json`。

本轮新增离线独立检查脚本/结果（均在任务evidence，未进入Assets）：

- `v3-offline-check.ps1/json`：直接读取六份原输出的DLL，重算SHA/MVID、反汇编定向方法和Policy、核对原请求/真实包内/运行metadata、State及恢复清单。
- `v3-mirror-check.py/json`：从实际launch-normal.json获取启动短镜像，逐文件对照原输出及当时镜像索引；五份最终运行样本均0差异。长原路径用Windows扩展路径读取，避免MAX_PATH被误判缺文件。
- `v3-current-assemblies.json`：独立读取当前已编译DLL的MVID并检查见证类型已移除。
- `v3-log-review.json`：原Player日志的定向故障/原生提示检查；`v3-slnx-generated.xml` / `v3-slnx-restore.json`记录生成态差异及原字节保护。

已实际查看初次P2失败截图、修复P2的Main/普通Settings、P4/P5 Main、P1危险确认/时间1.99x/普通Settings及设置页错误截图。没有新发起桌面操作或Player。

## 2. 真实构建、产物与运行独立对账

| 样本 | 环境 / Type / 来源 | 构建结果与编号 | 实际options | 独立核对的运行结论 |
| --- | --- | --- | --- | --- |
| P1 | dev / Dev / Global四个有效base场景 | Succeeded，0→1 | 262145，Development+Lz4 | Main、Policy/Debug/编译Dev均true；注册执行1、危险确认1，GM及普通设置可用 |
| P2初次（保留历史） | dev / Release / Global | Succeeded，1→2 | 524288，Lz4HC | **运行失败**：两套GM被根CanvasGroup重新显现，4条见证错误；执行副作用仍0，不能抵消UI泄漏 |
| P3 | i3qa / Dev / Global | Succeeded，2→3 | 262145 | 新环境参数实际进包；Main、Dev/Policy均true；执行1、合成手势有效 |
| P2修复后 | dev / Release / Global | Succeeded，3→4 | 524288 | Main/Settings正常；两套GM实际图形/输入表面全0、命令/收藏/手势/时间副作用0 |
| P4 | i3qa / Release / 真正Player+Quality覆盖Profile | Succeeded，4→5 | 524288 | PC/PC_RPAsset；两套GM无可见/命中/执行能力，普通背景/帧率正常 |
| P5 | 原生非Development+GAME_DEBUG / 同Profile | 原生Succeeded；不分配Ember编号 | 536870912，DetailedBuildReport | GAME_DEBUG=true、编译Dev/Policy/Debug均false；无metadata仍隔离，普通业务有效 |

真实BuildPlayer共六次，五份最终通过运行样本；不是六个全部运行通过。初次P2已经完成构建、产物存在及恢复并提交编号2，之后单独运行才发现I3-001。Runner未将运行签收纳入构建事务，因此不回退2、不把后续运行失败伪改成构建失败；修复后新attempt正常取4。实际总原生构建秒数约435.406，非整个对话/等待时长。

对P1/P2初次/P3/P2修复/P4，逐份核对operation.resultJson与result.json：prepared/artifactVerified=true、restorationErrors=[]、recoveryRequired=false；请求目标、四场景、options、版本和编号对应实际包。AppVersion=1.2.3、ResourceRevision=7、ResourceVersion=1.2.3.7；i3qa / I3 QA 的endpoint与marker完整一致。UTC字符串仅按等价时刻规范化，未把尾零精度差异当内容不同。包内build-info与运行LoadAsync读取内容均与冻结info一致。

独立validation-state高水位5、成功attempt=`812fd1579b334204aad1de72022bc0a9`，与P4完整成功结果一致。P5前后State文件SHA相同；P5包内build-info确实不存在，运行metadata为空、报告UnityNative/404缺失，Application.version回项目原0.1.0，未虚构Ember环境/编号。P1—P4运行Application.version实际为1.2.3。

独立实读exe的PE FileVersion/ProductVersion：仍为Unity6000.5.4.13979871 / 6000.5.4f1(d550df8bd089)。手册已按实际更正；签收的是Unity bundleVersion/Application.version投影及沿Unity原生规则的Windows文件版本，不声称PE版本是1.2.3或资源修订号。

原输出及实际启动短镜像独立逐文件复核：P1 401项、P2修复232项、P3 401项、P4 231项、P5 245项，源/镜像/记录SHA均0差异。P1早期Mono加载前受限启动失败不计运行通过；最终正常启动用的是相同内容短镜像，未为启动问题重建包。

## 3. I3-001：关闭及证据复用边界

**原缺陷成立，修复已解决，本轮关闭。** 旧P2截图确有覆盖Main的旧GM图形，原记录的4条失败准确。根因是 `EUIPage.CompleteShow`恢复页面自身CanvasGroup，使只设alpha/interactable/blocksRaycasts的旧抑制失效。

当前 `GMReleaseView.Suppress(GameObject)`只向所传GM自身及其后代遍历，除了CanvasGroup，还关闭子Canvas、GraphicRaycaster、Selectable交互和Graphic.enabled/raycastTarget；没有向GetComponentInParent遍历、没有更改公共EUIPage或生成Binding。`Suppress(EUILogic,false)`使用其Item，固定子Logic回退自身ControlMap，不借普通父Page抑制整个普通页面。当前Release逻辑OnInit/OnOpen/OnShow均调用安全壳；重新Show再重置根CanvasGroup也不能重新启用被关闭的渲染/输入表面。没有发现普通兄弟/父页面误伤路径。

实际产物独立反汇编：

- 修复P2/P4 DLL同SHA=`71FAC2158FDA3A8DC977039EF648D1236C5070D2361A0A5A56FD45E037032C60`，MVID=`fdc04796-6d6d-4a11-a325-a0bd46344014`；P5 MVID=`421edc39-eaf0-43f3-aee0-0a1fc83757e3`。均实际包含上述持久抑制IL。
- Release ShowGM/SwitchGM、Gesture Submit/Pointer等为ret；Register只返回NoopLease，不读provider；TryExecute/Favorites.Toggle固定false；旧ApplyTimeScale/新Time.Apply可执行私有方法不存在。Policy在P2/P4/P5为固定false，GAME_DEBUG没有绕行。Binding类型仍存在且不重建危险listener；普通背景/帧率方法保留实现。
- witness v2源码直接观察enabledGraphics、enabledRaycasters和raycastTargets，而不伪改根alpha。P2/P4/P5两套页面在实际根alpha=1、raycast=true时，三组表面计数仍全0；Button/Toggle/Slider直接回调后再次观察仍全0。provider/availability/execute/danger/gesture计数均0，time1→1，GM背景写接口无效果；普通背景0→1、target73/vSync0有效。
- 修复后P2 Main截图无GM，真实鼠标打开普通Settings、帧率选项可用；P4/P5 Main亦无GM。I3短时helper探针报告模拟CompleteShow标志重置、普通兄弟不变、幂等通过。源码及实际图形/输入表面与截图共同支持修复，未仅接受passed=true。

P1/P3确为修复前Dev DLL，两者同MVID=`30d1696e-ca2f-4e2f-91a5-0b887fbdfad2`。本轮独立扫描其程序集根类型方法的helper调用者为0，配合源码所有GMReleaseView调用均在Release壳，说明I3新增抑制代码不会进入已验证Dev路径；因此复用Dev运行证据合理，不为此重建两包。**不声称五个最终样本具有完全相同最终源码/程序集指纹。** 真实关闭再打开每个旧控件并未逐一物理重演；持久抑制、生命周期接线、幂等探针与实际CompleteShow后的表面观察支持该恢复防线，不将这些证据包装成完整物理输入矩阵。

## 4. Profile、恢复和编译

P4实际Profile GUID=`c557e4e38ba70624988aa8be8940a86e`，override四个有效base场景。用户通过正式Unity UI添加非空PlayerSettings与Quality子对象；存档Profile有973行Player YAML，Quality为PC-only/default PC，区别于全局Mobile/PC。专用BuildPlayerWithProfileOptions路径执行真实构建，运行当前质量PC、管线PC_RPAsset匹配。未借空覆盖或私有字段伪造。

P4前后Profile磁盘SHA均`58DE0DCC939661CBC21A2E8C63F57F59C8DF59607F8E5FED799E82F78193B290`，Quality JSON相同，临时版本1.2.3后回0.1.0，Localization合法SaveAssets链下无恢复错误。较早root dirty=false、较晚true，但没有Snapshot精确时点记录：**此处不判精确dirty时序完全一致，也不据此认定恢复失败**。原dirty/第三值/额外内容/跨域Recover安全契约由同一未改Editor候选的I2/V2独立定向证据承接，不拼造一条完整P4单次时间线。

50项原文件/原不存在性和12项用户保护最终独立复核全匹配。原全局五项顺序/GUID/磁盘enabled字节（含失效TopdownArena enabled1）保持；临时有效列表是已授权验证fixture。Unity对该失效项后续API读enabled=false，立即设置后的true与后续false分别留证，不声称跨时间内存状态相同。此原有坏输入仍会被预检拒绝，不是本次新增回归，也没有永久修剪。

两个原Git干净URP资产仅恢复已识别的原生派生字段，保留编码/换行；依据是I3前干净状态与HEAD字段。没有原raw SHA，**不将其计为具有原字节备份的恢复证明**。其范围与50项实际备份明确分开。

收尾I3主动普通Refresh+RequestScriptCompilation完成：finish1795522688984/domain1795522697338。本轮工具撤下前MCP独立读取到相同完成时点、idle/non-updating/non-Play/ready；external_changes_dirty=true没有冒报清除。源码84项匹配，当前DLL独立读得Assembly-CSharp=`3aeb7ee2-547f-41e0-b9a9-8628fc327a5e`且无witness/controller，Editor/Tests/Runtime沿I2 MVID。Console0错误/3告警沿I3原始证据，不清Console伪造0warning。

原Player日志中没有本轮定向检索的NullReference/MissingMethod/MissingField/TypeLoad/Assertion等托管故障；witness捕获的managed errors/logs均空。原生日志另有D3D info queue与Unity云遥测连接失败，不把整份日志虚称完全无error字样，也未发现它们导致GM/普通UI功能失效。

本轮唯一工作区恢复是Unity又生成的slnx三个构建模块项目项：先保留生成态，逐行去掉三个项目项并规范结尾后与原稿一致，写前guard核对后恢复原字节，最终12/12和50/50全匹配。没有覆盖用户额外修改。

## 5. 原始R逐项结论

| R | 结论 | 判定依据 |
| --- | --- | --- |
| R01 | 通过 | 独立设置页/规范菜单、保存重载及清楚错误；同一集中Runner实际发起六次构建，复用项目身份/Registry/Unity配置，不另建场景真相 |
| R02 | 通过 | dev稳定ID与数据环境扩展；GUI new/New保存、删除草稿/显式重载，i3qa参数实际进入请求/包内/运行metadata与结果 |
| R03 | 通过 | dev与i3qa各Dev/Release四组合真实对应，Dev资格true、Releasefalse；环境名称不授予GM |
| R04 | 通过 | Editor/Dev相关体验保留；两套Release入口/注册/执行/直接回调/渲染命中隔离，P5残留宏无法绕过；类型资源保留边界明确 |
| R05 | 通过（平台范围按已接受边界） | 三段/修订/四段/独立编号模型与Windows包/运行对账；WindowsPE原生边界已纠正；Android投影仅Editor/模型，实际产物未实测 |
| R06 | 通过 | 有效Global与真实Player/Quality Profile均实际构建，明确Windows64/Mono与其他支持/拒绝/未实测平台，不宣称全平台 |
| R07 | 通过 | 预检、真实成功恢复与单次State提交；相关故障/取消/恢复冲突/跨域由I1/I2/V2定向验证承接，失败不冒充成功、不推进；结果完整可复核 |
| R08 | 通过 | 配置/请求/执行/事务/结果分工、Runtime/Editor单向程序集；无热更/CI等范围外空壳，框架不反向引用Game |

## 6. AC01—AC12最终结论

| AC | 结论 | 必需可观察结果及证据 | 明确保留的边界 |
| --- | --- | --- | --- |
| AC01 | 通过 | settings-menu及I3设置页截图/保存JSON/草稿重入/显式重载/未保存Profile错误；SettingsProvider按钮接同一真实Runner，已完成受支持目标集中执行 | 没有为鼠标点击Build按钮再开第七次构建；不要求重复等价执行 |
| AC02 | 通过 | dev规则及非法/重复/无效选择相关测试；GUI数据增删保存重载；第二环境实际被选择入四组合 | 未用全身份视觉矩阵替代正式身份判定，也未伪造身份 |
| AC03 | 通过 | P1、修复P2、P3、P4请求/结果/包内/运行四组合一致；Dev=true/Release=false，与Environment独立 | Dev证据在I3前后修复范围内复用，非五份相同源声明 |
| AC04 | 通过 | Editor本轮相关行为、Dev注册/时间/右键/确认；P2/P4/P5直接定义/回调、provider/执行/手势计数、实际IL与渲染命中观察；I3-001已关闭 | 合成事件不称物理长按/触屏；未逐个重测所有旧控件，这些扩展建议不作为新增功能任务 |
| AC05 | 通过 | 真实Main无新增托管故障；Release类型/Binding兼容壳存在、普通Settings不被挡、背景/帧率可用；执行体被排除 | GM资源保留，未要求或声称全面资源裁除 |
| AC06 | 通过 | Registry及真实Global/Profile专用路径、实际四场景/目标/options；异常版本/模块/场景/输出/调试位有预检门禁与相关测试；正常Profile覆盖实构建 | 原失效TopdownArena输入已原字节恢复，后续构建仍须作者修正或授权fixture，不能自动修剪 |
| AC07 | 通过（接受平台实测限制） | 版本合法/非法边界、独立BuildNo；Windows bundleVersion/Application.version及metadata实证，Release实际无调试位 | PE保留引擎版本；AndroidAPK/AAB实际manifest未测，用户明确接受本轮边界 |
| AC08 | 通过 | I1真实Runner+模拟外部边界覆盖成功/预检失败/执行异常/Cancelled；I2/V2部分恢复/第三值/持久保存/跨域；I3真实成功API/磁盘恢复、顺序提交1—5、P5不推进 | 原生Unity Cancel按钮未观察，不把模拟当原生；P4 Snapshot精确dirty时点未保存，单列边界 |
| AC09 | 通过 | 六次真实尝试记录、原非法输入/故障测试结果、请求/包内/运行info、最后完整State及P5无metadata对账；初次P2构建成功与运行失败区分 | 这些是带见证的验证包，不是发布包；提交后镜像故障新增动态注入未执行，见下节 |
| AC10 | 通过 | I3主动MCP编译/域重载、匹配源码/MVID与Console；I1/I2/V2相关增量证据，I3真实Player与helper短探针 | V3工具撤下后不再调用、未冒用dotnet/BatchMode/桌面编译；没有全量通过声明 |
| AC11 | 通过 | 手册/回执分列实现、模型/模拟、Editor、WindowsMono实际构建运行；Android/WindowsIL2CPP/其他平台及预算/许可可追踪 | Android本轮未实测是用户明确接受的限制，不掩盖为平台通过 |
| AC12 | 通过 | 单向asmdef、职责分离、无范围外空壳；当前84候选/12保护/50恢复核对；模板快照、Binding/GUID与未执行动作记录 | 当前Assets维护源未正式保存/Bump/发布/部署，不称已分发 |

## 7. 必需标准、扩展建议与工具边界

原R1要求成功、预检失败、执行异常和取消的**定向验证**，没有限定必须以真实Player分别制造所有终态；这些四类已有实际Runner的明确模拟边界测试，且现有真实成功构建补齐实际投影/恢复。D1也允许真实取消时机不可控时区分模拟覆盖与真实观察。因此不为凑全矩阵再打包或制造长时取消。

提交后镜像写故障/修复、完整物理长按/触屏、全旧GM控件及完整身份视觉矩阵是D1的增强验证项，不是新增业务需求。本轮未新增其动态覆盖：审阅Runner最终Mirror失败后保留journal/recordingWarning、State权威成功点不回退，Recover对已提交attempt只修镜像不+1的源码；**只记静态核对，不记故障注入通过**。这不使R1已完成的四类终态验证失效。若将来改此路径，再做具名相关故障探针；本次没有据此新增阻断任务。

V3开始时Unity MCP存在且成功读取当前编译状态；随后开发者显式移除命名空间，ALL_TOOLS中Unity工具为0，主聊天亦确认。没有把工具撤下当普通域重载盲重试。此后仅静态/离线产物/图片/文件核对；未用dotnet、BatchMode、Editor.log轮询或桌面编译替代MCP。本轮没有产品代码修改，也没有未完成的新编译请求，I3匹配候选主动编译证据可复用。

## 8. 交回与收束边界

- V1-001保持关闭；I3-001关闭；无新V3-xxx产品返工项。核心范围通过，主聊天可按公共流程做正式归档及清理核对。
- `v3-final-protection.json`：84/84候选、12/12用户保护、50/50备份路径/原不存在性；正式State/config仍不存在，witness/Profile目录不存在，当前Get-Process无Player。任务实际输出/短镜像/隔离AppData保留。
- 最后可用MCP与I3收尾记录为Windows64/no Profile/FrameworkScene单场景非dirty/非Play、原版本/开发位/宏/偏好/草稿恢复、pending空；本轮只读核对后没有再次改Unity设置。磁盘pending扫描亦空。
- 正式归档与临时资料清理由主聊天完成；本轮不自行归档、删除构建证据、提交、模板保存/Bump、发布或升级。
