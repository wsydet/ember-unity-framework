# 项目中心无模态操作协议 v1

`Ember.Core.Editor.EmberProjectOperationService` 为 Editor-only public JSON 门面，复用项目中心正式保存、版本、加载、父同步和 Skill 事务。Core/UPM 不引用 MCP 程序集；可从现有 MCP `execute_code(action="execute")` 返回服务原 JSON，不要求专用 custom tool。

## 入口与参数

加载前分别核对目标模板的默认扩展组合与该模板的本机覆盖。存在未通过校验的显式项时，加载确认框与 `load` 预览的 `detailJson.review` 会提示受影响的扩展。项目覆盖按模板 ID 隔离。签收本机组合不会更新存储模板。修改扩展源码后，应在项目中心核对作者默认组合并普通保存涉及的模板，保留显式选择。加载不会放宽版本、依赖和内容哈希检查。

源码工程跨模板加载时，已接入的场景登记随业务文件一起切换。预览中的 `load_scene_registration` 和 `load_build_scenes` 分别对应 ProjectSettings 下的 EmberBuildScenes.asset 和 EditorBuildSettings.asset。加载前按旧模板身份核对登记和清单，用目标模板的场景配置及 meta 生成启动场景、示例角色和适用的额外场景。目标没有场景模式时撤回原接入。保留原有禁用公共场景的相对顺序。未归类的启用场景、自定义登记、失效引用或待处理的修复票据会阻止切换，先核对现场再重新预览。同模板重载不重置接入。打开哪些场景仍由 scenePolicy 和 scene_restore 决定。

原四个静态方法均返回 JSON：`GetCapabilities()`、`Preview(string requestJson)`、`Apply(string requestJson)`、`GetOperation(string operationId)`；`ProtocolVersion` 为 1。能力 `template-maintenance-v1` 同时检查这些真实签名及原维护 API。0.28.1 是公共模板版本技能的最低框架版本；仅版本号足够不代表具有 API。

对于 load、unload 和 scene_restore，先查 GetCapabilities 的 incrementalPreviewActions。支持时，MCP 优先调用以下分帧接口，原同步 Preview 保持可用。

1. 调用 BeginPreview(string requestJson)。收到 preview_pending 后保留 previewToken。预览阶段不持有写入权限。
2. 调用 GetPreview(string previewToken) 查进度和结果。仅在返回 preview 时按原授权流程继续 Apply，no_change 不需再执行。needs_decision 时先处理阻断。预览只在完成时签发凭据，中途域重载、查询返回 not_found 时可重新做只读预览。完成凭据继续使用原输入指纹和写前过期检查。
3. Apply 后按 operationId 查 GetOperation。恢复场景与加载模板均先绑定预览和授权，再按帧复核。磁盘读取和原始字节哈希在后台完成，Unity 对象、场景及未保存内容仍在主线程核对。开场景、写前复核及同步导入可能短暂停止响应。恢复场景复核时若重载，先查子 ID，明确验证尚未操作场景后才将占用退还父 Load。

分帧预览的进度时间线用 previewToken 命名，Apply 后用 operationId 命名。同步 Preview 无独立查询 ID，仍会占用主线程直至返回。

### 模板切换耗时

加载与恢复的分帧预览、加载与卸载及恢复的执行阶段，在 `.utmp/ember-project-operations/progress/<ID>.jsonl` 记录进度。每次进度会话独立计时。`elapsedMs` 为自本次进度开始以来的毫秒数。只在阶段切换时读非空的 `previousStage` 和 `previousStageMs`，同名阶段可能重复出现。最后一个阶段只在有下一个采样点时才有耗时。卸载分帧预览保持只读，在 GetPreview 返回的 progress 中查看总 elapsedMs、文件及引用扫描 unloadScanMs、GUID 和 Unity 依赖检查 unloadDependenciesMs。各值含调度等待，不能作为 CPU 用时。

卸载预览保留 `unloadDependenciesMs` 总耗时，其中 `unloadGuidMs` 记录 GUID 与路径双向核对，`unloadUnityDependenciesMs` 记录 Unity 依赖查询及筛选。旧记录缺少分项时只比较总数。执行阶段按 operationId 查看 progress，分别核对场景关闭前后复核、文件转移和导入，避免把分项与总数重复相加。

事务树读取使用防路径重解析的输入扫描。Windows 卸载复核预期文件时，在支持的快速路径上从同一文件句柄读取内容并核对身份。各检查点重新取证，预览结果不能替代写前复核。

评估整次操作时，用结果 events 的 requested 到 awaiting_compile 统计受理、复核、提交与同步刷新。恢复场景单独按 requested 到 completed 统计。同步刷新不代表编译完成，编译与域重载仍须核实本轮事件、新域和 Console。客户端等待、人工确认与查询延迟单独列出。计时仅用于观察，不参与文件指纹、授权或恢复判定。

占用检查每轮枚举并重读全部操作及修订。仅在本域内，工程、操作 ID、路径和原始字节 SHA-256 一致时复用该修订已验证的占用字段。查询完整记录及写入前验证仍解析原件。修改时间和文件长度均不作为复用凭证。

Windows 输入扫描在目录清单前后核对之外，对适用的本机小文件使用 [OBJ_DONT_REPARSE](https://learn.microsoft.com/en-us/windows/win32/api/ntdef/ns-ntdef-_object_attributes) 打开，拒绝路径重解析。原生打开失败直接阻断。其他平台、不适用的路径和大于 16 MiB 的文件仍走逐级路径检查和常规读取。Windows 小文件可使用系统 SHA-256，原有指纹格式不变。对照实测须记录操作系统、模板版本和初始场景，不直接外推到其他平台。

请求字段：

| 字段 | 契约 |
| --- | --- |
| schemaVersion | 必须为 1 |
| action | save / load / unload / bump / parent_sync / template_skills / general_skills_check / general_skill_install / scene_restore |
| projectRoot | 由当前 Unity 查询得到的真实规范绝对路径 |
| targetIds | 除通用检查外每次一个正式模板或通用 Skill ID；检查为空 |
| parameters.bumpField | 0/1/2=major/minor/patch，默认2 |
| parameters.versionPolicy | seal_changed（默认）或 explicit_target；后者须给三段 targetVersion |
| parameters.choices | `{path,choice}` 数组，冲突选择为 KeepChild/AcceptParent；无选择的真实冲突阻断 |
| parameters.protectedPaths | 预先保护的精确业务路径/目录；差异命中即阻断，不能静默带入草稿 |
| parameters.revision | 通用检查下载分支/tag，默认main；下载完成固定实际commit |
| parameters.catalogTicket | 通用安装使用检查返回的同一会话ticket；重载后缓存会话过期，重新检查 |
| parameters.scenePolicy | Load为restore_existing_paths（默认）或open_target_setup |
| parameters.sceneSetup | open_target_setup的有序`{path,loaded,active}`数组；至少一个loaded、唯一且loaded的active |
| parameters.parentOperationId | scene_restore绑定原Load ID；新恢复动作使用独立operationId/token |
| parameters.sceneRestorePolicy | scene_restore默认restore_parked；具名确认外部已经恢复的精确目标使用confirm_existing_targets，只核验，不开关/排序/激活/保存scene |
| operationId / previewToken | Apply必填；ID为N格式GUID，token来自服务预览 |
| authorization | 已有用户授权来源source、具名actions/targetIds/paths及backupSkillIds数组；paths逐一列出允许的预览增改删路径，不接受全局force |

authorization 是可审阅的授权记录，不是安全凭证，不因字段填写而产生用户授权。批次逐项操作并记录结果；通用多个安装继续沿用单技能事务，某项失败不代表之前成功项被回滚。

Preview 返回真实项目/包/源码身份、正式模板与父基线、差异O/N/C指纹、dirty对象、Skill备份要求、blockers、inputFingerprint和previewToken。token保存在本工程ignored `.utmp/ember-project-operations/previews`，不会写Assets、正式模板或安装state。Apply绑定原参数并重算原始文件/目录/meta、正式身份、父快照、Skill源/发现副本/state和dirty指纹；过期返回stale_preview，零正式目标写入。预览后父级成功会使子级token过期，必须重新预览。

Save按当前正式editing的磁盘投影保存，保持名称/完整描述，不隐式Bump或同步发现副本。Bump默认仅封存contentHash!=versionedContentHash的内容；explicit_target可表达已授权的空内容升版，同目标恢复不再递增。非当前模板只能封存已保存内容或父同步。父同步内容变化按bumpField原子封存，仅指针变化保持内容版本；reload单独Load。

Load只接受封存目标，Skill计划绑定目标封存源及previous identity，沿原同一部署事务提交，保留Windows共同目录策略。模板Skill独立同步与通用Skill独立下载/安装分别支持；二者不会混用owner。维护源、foreign owner、手工同名/未知schema、缺真实API均返回needs_decision。具名owned本地Skill可在授权backupSkillIds内先备份再同步。

维护端Save/Load/Bump/父同步要求真实embedded源码工程及正式模板身份；消费端/PackageCache拒绝。消费项目升级继续使用UPM Manager与项目中心部署/Patch，不以本协议手改manifest/lock。

## 消费端资源检查

消费端 ConsumerPlanService 在预览、计划复核和写前检查、基线清单修复与恢复、已提交操作续办时重新检查现场。首次部署、全量替换、补丁升级和补齐使用同一规则。以下规则不改变维护端 Save、Load 或 Bump。

1. 退出播放与 Prefab Stage，等待编译、导入结束，先保存需要保留的场景编辑。检查已加载的导入器 Inspector 是否有未应用设置。即使主对象干净，Assets 下的导入器 Dirty 仍会阻止操作。
2. [Unity 的外部资源说明](https://docs.unity3d.com/ScriptReference/AssetDatabase.IsForeignAsset.html)解释了源文件与 Library 序列化表示的区别。只读 Shader 须为标志恰为 NotEditable 的外部主对象，.shader 和 .meta 存在，路径回读为同一对象，ShaderImporter 干净。预览、仅修复或恢复基线、文件提交后续办均不覆盖这些文件。写入 Assets 时，受管 Dirty Shader 还须在最终候选中以原路径逐字节保留源文件和 .meta，写前再次核对。删除、改名、字节变化或候选缺失均阻断。Git 状态与 Dirty 次数不作为放行依据，外部编辑器未落盘的文本无法检测。
3. 只读预览和只操作基线时可保留 IsTransientFontAtlas 核实的动态 TrueType 字形纹理。须为实际绑定的不可读 Alpha8 子纹理，源文件和 meta 存在，主字体及导入器干净。写入 Assets 时仍阻断该 Dirty 纹理。续办仅限已提交且首步 Refresh 已完成的 schema 3 回执享有原字体例外。TMP 作者图集、其他导入产物和证据不足的对象仍按 Dirty 阻断。
4. 遇到导入设置提示时，在 Inspector 核对并应用要保留的修改。作者资源请核实并保存。若仍受阻，记录路径、对象、导入器、Dirty 计数、最近操作及当前阶段，保留现场。已提交操作按原回执续办，不重放部署。不清脏、不自动保存、不强制重导入。

## dirty、并发与结果

Load的场景预览绑定完整有序SceneSetup、loaded/active、native handle（仅当前Editor session）、scene/meta原字节与GUID、PrefabStage和scene事件世代。相同路径/不同GUID与内容会明确打开目标模板的新场景，不承诺恢复旧内存。默认恢复原路径时，目标投影缺失任一原scene则scene_target_required；不得自动挑场景或遗漏原路径。open_target_setup可在已有具名授权中明确新目标。

任一用户Untitled（即使clean）、任何PrefabStage（即使clean）或dirty内容阻断Load，零关闭/零正式文件写。退出Stage/处理作者内容是具名前置步骤，之后重新预览。正常clean已保存场景在文件替换前全部移出，停在本操作拥有的内存空scene；原意指纹、业务文件指纹和停车现场指纹分别核对，自有转换不重签授权。停车不保存scene，不恢复Selection/Undo历史，不自动认领别人的Untitled。

Load文件committed后保持停车，分列sceneStatus与导入/编译；本轮主动编译和新domain事件完成后为awaiting_scene_restore。此时以scene_restore重新Preview/Apply，绑定原Load、实际新identity/hash、目标scene原字节和停车归属；该动作只开关scene，不重放文件Load。GetOperation不调用开关场景API。原Load在场景pending时继续阻止GUI/其他业务写入，只有查询/编译/具名恢复可以推进。

停车失败/完整文件回滚时，仅在原文件与现场仍可核、无新增dirty/用户scene时允许scene-only恢复原setup。文件Recovery/未知提交禁止打开混合基线场景。commit后导入/编译或重开失败保留新文件；仅重试scene child。重开回调造成dirty时记录dirtyAfterOpen，不Save或清dirty；新用户scene/dirty使恢复过期，不被原setup覆盖。跨domain可用SessionState与native handle/事件世代核归属；进程重启后不可证明停车身份则needs_decision，不按空路径或名字认领。

用户明确已在同一Editor会话手动恢复目标时，可以具名请求`scene_restore`的`sceneRestorePolicy=confirm_existing_targets`。此分支要求原Load已提交且观察到本轮编译完成、原停车scene已不存在、当前有序path/loaded/active与目标精确相同，逐scene的GUID及scene/meta原字节、业务身份/冻结业务指纹一致，无Untitled、额外scene、PrefabStage或作者dirty。Preview/Apply/排队执行均复核现场和指纹；失败保留现场。成功仅记录`scene_targets_confirmed_existing`和父子回执，通过原Gate收束，不调用scene打开/关闭/排序/激活/保存API，也不声称由服务重开。默认restore_parked不自动采用此分支，换进程或不明现场不被接管。

服务不调用DisplayDialog、全局SaveAssets或未保存场景确认。受影响dirty场景、PrefabStage、persistent资产列入blockers；具名作者持久化是独立前置步骤，完成后重新Preview。导入字体/Texture2D dirty不自动保存。仅在字体主资产clean、纹理为其非主子资产，且本动作完全不写其后备文件时，结果才逐对象列入readOnlyDirtyObjects；Windows 共同目录 Load 要求目标字体文件及 meta 原始字节完全一致。Save 默认同样要求一致。仅对 EmberGenerated 下有源字体的动态 TMP 图集页，Save 允许已有目标字体与作者磁盘文件内容不同，meta 必须一致，文件差异仍逐项授权。bump/parent_sync仅写模板快照或metadata，允许同一受限导入字体子纹理保持只读；字体主资产dirty或其他作者资产仍阻断。未知作者资产不享有该例外。描述绑定GlobalObjectId、dirty计数、纹理imageContentsHash及后备文件/meta原始字节指纹；不保存、不清dirty、不强制重导入。scene_restore只恢复场景并另核冻结业务字节。原GUI对话仍保留，GUI和服务共用操作门禁与正式事务；已accepted的操作阻止GUI或另会话进入写步骤。

Apply 持久化 accepted 后排入 Editor 主线程 update 并请求 PlayerLoop 更新，返回 operationId。Load 与场景恢复受理只确认预览绑定、授权范围和占用。耗时复核在后续多个 update 执行，输入变化仍可返回 stale_preview。保留原 ID 查询到终态。Preview 仍同步，Load 对比文件、输入指纹等单步也可能耗时。停放场景、写前复核、提交、回滚及导入期间主线程可能暂停处理 MCP。客户端等待编译验证和具名场景恢复时进度条已关闭，分别查看 compileStatus 与 sceneStatus。

Load 和场景恢复的 events 包含 requested、accepted 和各事务阶段的 UTC 时间。GetOperation 返回 progress 最近一次进度，含 target、stage、completed、total、atUTC。total 为 0 表示等待，计数只针对当前步骤。displayedUTC 表示原生进度条调用返回时间，屏幕实际呈现需现场确认。客户端可在查询前后记录 UTC 测量往返。断连时从工程根目录读取以下两个位置，恢复后仍只查原 ID。

- 在 `.utmp/ember-project-operations/progress/<operationId>.jsonl` 查看最后一条完整 JSON，忽略未写完的末行。该时间线按阶段和进度采样，可能因写入失败缺失，停止更新不能单独证明中断或提交。
- 以 operations 的最新有效 journal 修订核对 status、filesCommitted 及导入、编译、场景状态。即使最后一次进度提示在等待，终态也以 journal 为准。

相同ID/相同参数查询原状态；相同ID/不同参数operation_id_conflict。排队/活动任务不会由第二次Apply重建。结果journal在 `.utmp/ember-project-operations/operations`：首记录为`<operationId>.json`，随后在`History~/<operationId>/`追加十位有序的不可变JSON修订；每份先同卷临时写入并flush，再rename到全新路径。不会replace或删除读者持有的旧记录，也不因此重放正式事务。所有读取、门禁与跨domain查询均从首记录校验schema/工程/ID再消费最新修订；未知schema/归属/修订名保留并拒绝。该journal仅记录小型结果，不是业务文件提交器或崩溃恢复引擎。

| 状态 | 含义和恢复 |
| --- | --- |
| accepted / validating / preparing / committing | 未证明文件提交完成；先查询原ID |
| committed | 原正式事务已返回，先记journal再Refresh；不等于导入/编译完成 |
| importing / awaiting_compile | 单列importStatus/compileStatus；客户端按Unity规范主动请求编译并核本轮事件/MVID/Console |
| completed / no_change | 动作完成或没有需要的写入；no_change不递增版本 |
| stale_preview / needs_decision | 过期或真实决策阻断，不自动覆盖 |
| failed_rolled_back | 正式事务失败并返回回滚结果；核原始字节与身份 |
| recovery_required / interrupted_unknown | 保留Recovery/journal，阻止新的依赖写入；只读核身份/实际raw，不自动恢复或重放 |
| committed_cleanup_pending | 文件已提交，保留清理资料，不能重复Bump |
| committed_postprocess_failed | 文件已提交，导入等后续失败；只续做未完成步骤 |

Load 在跨帧 validating 复核中发生域重载时，若原记录证明仍处于场景计划阶段、无停车或提交且无恢复资料，查询原 ID 将记录 stale_preview 并释放占用。preparing 及 committing 中断仍按未知写入保护。

已停放场景且文件已提交的 Load 导入失败时，先排查错误并重新导入，再主动请求编译。GetOperation 仅在观察到失败之后的新编译及新域、编辑器空闲并且编译无错误时进入 awaiting_scene_restore，保留原异常。客户端仍需核对导入、编译证据和 Console，执行获准的 scene_restore，不能重复文件加载。

importStatus、compileStatus、cleanupStatus与filesCommitted分列。编译事件与新domain只能说明观察到相应过程；客户端仍须核真实新程序集/MVID和Console。进程退出、commit与journal之间断点可为interrupted_unknown；journal不提供跨文件系统崩溃原子性。GetOperation不执行Save/Bump。域重载只观察/查询原结果，不能重放写步骤；未解决Recovery和未知备份需核所有权及原/现raw，OS拒绝时保留恢复资料。

编译按实际影响触发：实际Load、项目C#/asmdef/asmref或代码生成/源码恢复须主动MCP编译；模板metadata封存、只在Templates~/ParentSnapshot~中的父同步、纯发现副本同步、只读与no_change为not_required，不机械重编译。模板Skill独立源更新若增改删Unity代码/程序集输入则pending_verification；纯文档/资源源更新Refresh并观察导入，资源验证仍按公共规范。纯编译优先`scope=scripts, compile=request`；需要发现文件系统变化时先做不带ForceUpdate的普通AssetDatabase刷新。工具的all/assets或if_dirty不能仅凭名称视为普通刷新，先核实际实现，详见[编译规范](unity-validation.md)。not_required不替代已有源码修改必须做的本轮编译。

异常以根error和`errors[]`平面链保留，每项含index/parentIndex/referenceIndex、type/message/stack/HResult/Data；避免递归JSON字段的深度限制，不丢掉Aggregate各分支或实际移动路径。

通用检查以原下载器异步浅克隆/稀疏检出，返回固定commit与ticket。逐个general_skill_install预览/安装绑定同一缓存、catalog和本地state；分支后来推进不改变候选。重载后ticket过期，重新检查；已经安装的成功操作仍查原journal，不重装。

空返回/断连先GetOperation原ID。已知旧GUI调用仍可能有原生模态，按[Unity验证规范](unity-validation.md)提示用户检查原弹窗；不要重发Load、自动点击或假定所有Unity弹窗都消失。确认连接故障后才进入30秒×最多10次恢复。

### 双模式场景首次封存

对已保存的独立模板执行只读 bump 预览。首次引入场景迁移时，未声明会得到 EMB-2113。核对 differences 中每条 seal_added、原封存版本与哈希、工厂及迁移清单原字节、旧角色路径和补丁目标。detailJson 是候选声明的 JSON 字符串。该字符串不证明工厂行为，维护者必须先评审源码与旧设置适配。无候选时按阻断原因解决来源问题，保留原件。

批准声明后，将候选字符串作为 parameters.sceneMigrationJson 再次 Preview。仅接受同 major.minor 的前向补丁，支持 bumpField=2 或 versionPolicy=explicit_target 并指定 targetVersion。Apply 需独立授权，使用第二次请求参数、最新 token、新操作 ID，authorization.paths 覆盖该次 differences 的全部路径。新增资产路径用来核对已保存内容，封存事务仅更新模板元数据、封存清单和符合条件的编辑记录。输入漂移需重新预览，结果未知先按 ID 查询。

项目中心可显式选择「预览全量部署」，即使存在前向补丁也可独立选择。核对受管目录和 Skill 差异后，单次确认「确认全量部署」或取消。全量部署会覆盖模板管理范围内的本地内容，包括场景、代码和配置。备份和恢复修改由用户自行负责，不要求提供备份证明。旧项目及已接入项目同模板跨版本全量部署均按目标封存内容重新安装，采用目标默认场景组和登记，不继承本地关卡许可或旧组选择。失败由当前事务回滚，成功后不提供业务恢复。仅补缺只适用于相同模板、版本与内容哈希，不会升级。增量失败不自动转全量部署。

全量部署按 Git 实际交付的文件核对模板和父快照。Unity 顶层 `folderAsset: yes` 的 .meta 可以代表空目录。仅在暂存副本中补建目录，无需修改 PackageCache。

- 确认前检查受管场景、外部登记、全局 Build Settings 和活动 Profile。未保存的编辑须先处理。临时停放受管场景后从部署文件校验启动器，提交后按原路径重新打开仍存在的场景，完整回滚后恢复原路径。外部已打开的场景保留。
- 受管目录外的有效场景保留文件。未归类且已启用的条目（含 Unity 默认示例场景）在预览中列出，确认全量部署即同意禁用。若要继续启用，先取消并处理归类。已有外部所有者登记、失效路径、重复或错绑 GUID 需先核对。
- 全局清单仅启用状态尚未落盘时按已审阅的内存状态生成目标列表，并由事务同步磁盘。路径、顺序、GUID、其他设置不一致或预览后发生改动时须重新核对。独立 Build Profile 不会被改写。


首次增量升级只接受匹配声明的旧部署基线和声明指定的目标版本。正式三场与 meta 采用本地原件，入口和四状态及其 meta 有定制、工厂或示例等目标已占用时停止。新装保持示例。已接入项目继续受后续角色检查约束。派生模板未独立适配前禁止通过父同步引入该结构或升版，纯指针更新不得夹带升版。

### 派生模板首次场景适配（derived_adapt）

在框架项目中心使用 Preview、Apply、GetOperation，单目标。先 Preview 对照旧父快照、新父实树与子级旧封存。旧子可独立 Load。保留作者改动，经授权加载旧子后在作者副本内创作，按项目中心登记唯一场景配置和启动清单，保持旧三场、路径、GUID 和 meta。先处理自定义状态和入口，检查旧设置与业务身份。父工厂和声明不能直接复制。工厂须直接调用 EmberSceneModeBootstrap.RegisterFactoriesWithLegacy，首参为子级 ID 字面量，schema 为 1，源码中明确声明完整旧业务 ID。此源码检查不能证明运行行为。

使用默认 seal_changed 和 bumpField 2。预览 differences 中 kind=derived 的每个路径都需在 parameters.choices 逐个提交 path 与 choice。keep 保留旧子，parent 与父相同，manual 使用已编辑候选。选择由实际内容决定，要变更取舍需先改作者副本。审核 detailJson 后原样放入 parameters.sceneMigrationJson 再预览。按预览全部差异路径授权。未完成时取消并保留草稿，禁止普通 Save。纯指针变化走 parent_sync。已适配后父内容变化仅允许保留原声明、结构与身份。

派生适配保留 dirtyObjects，只有经逐对象取证的导入字体子纹理同时列入 readOnlyDirtyObjects。主资产须干净，作者字体、meta 与目标子级来源逐字节一致。只接受可回读的 Alpha8 单层纹理。动态 TrueType 导入器的不可读子纹理须为字体材质实际使用的空图。逻辑宽高均为零时，仅该类纹理可凭 GPU 回读的 1×1 单层、单字节、零值 Alpha8 占位像素通过。此分支不适用于 TMP。TMP 单页先核对字形和字符表的增量。无增量且像素与磁盘一致时可直接核对原页。新增一个动态字形时按原源字体独立重绘。单页新增多个字形时，要求仅有一个槽，绑定磁盘原页且无其他子纹理，复用多页的动态 SDFAA 校验，逐项验证旧映射、来源、度量、字形矩形和边距。新增非空字形的矩形内必须有墨迹，基页与重绘增量合成后须与整页 CPU、GPU 像素逐字节相同。若窗口关闭等操作已重置内存绑定，只在可打印 ASCII 非空格字符中排除已有映射，以磁盘原空闲及已用矩形独立排版，要求存在唯一一个排版与整张图集像素完全相符的候选。重建不会向字体添加字符。绑定状态发生变化也须重新预览。若 TextCore 接口、字形来源、GPU 回读或其他证明不可用，保留阻断。derived-rejected 指示拒绝原因。不得通过全局保存、清脏或重导入消除诊断。

预览冻结身份、脏代次、导入依赖、纹理更新计数、像素、作者原件与目标来源。服务在提交与写前重新判定，核对五个写入目标和暂存、备份位置不覆盖作者业务根，再核磁盘原件、备份和候选副本。图集动态扩充、资格变化或其他漂移必须停止并重审。

提交以现有模板事务写入子资产、父快照、元数据、封存和编辑记录。只查原 operationId，禁止重发。成功后的 backupPaths 指向 Library/EmberDerived 下本次五个原件，编号顺序见 destinations.txt。保持现场，核对 expected.txt 与提交后当前树及作者副本，发生漂移、已经发布或发现恢复清单时停止。成功后撤回须另授权，先保护作者副本，再按原件顺序通过多目标事务整体恢复并重新核对编辑身份。此动作不自动撤回已发布版本。清理 Library 前先妥善留存原件。

首次适配只接受旧封存可证明的标准 Game/Scenes 及 Game/State 角色、直接通过 ShowPopup 打开设置的旧业务和启用的 GameLauncher。旧设置未知、其他启动器或自定义角色需先补经核准的映射，不能类推。注册须使用 BeforeSceneLoad 静态 Register，直接传入 Create、旧身份原文或 LEGACY_ID 常量、CreateLegacy。首次父更新从旧直接父快照重建迁移摘要。后续版本仅校验历史声明格式、保留的身份、工厂与清单，不能凭当前内容重建历史树。

首次派生适配允许一个正式角色的业务迁入对应新示例。预览中的 scene_relocation 列出角色与原始字节证据。审核旧子封存、示例全新 GUID、旧场与示例逐字节相同、正式场与封存父骨架逐字节相同、正式路径及 meta 不变。任一条件不符即停止。该证明绑定现有 structureSha256，审核时仍须提交完整 sceneMigrationJson 和所有 derived 路径选择。

新安装采用封存内容。旧项目迁移和后续保留模式补丁均锁定本地三个正式场及 meta。预览显示 KeepLegacyScene，必须保留本地。旧入口、四状态、示例占位和 GUID 冲突需在继续前解决。部署基线记录上游原稿。确认后本地场、Profile 或部署身份变化，应重新预览。撤回须有完整的保护证据，后续升级或场景内容变更导致旧票据失效时保留原票据并停止。

适配完成且父链同步时，普通兼容内容走下述独立维护流程。禁止借空父变更推进版本。

另授权撤回前，核对原回执的 operationId、backupPaths、五个目的地与子级 ID。按编号 0 至 4 逐项用 EmberTemplateRawTree.Capture 读取当前目标，将 Nodes 按编号、相对路径、值以制表符连接，逐行与 expected.txt 比较，任何新增、缺失或内容变化都停止。核对留存 2 的旧版本、子哈希和父指针，0、1 的实树哈希必须分别一致，3 须与 0 的封存及身份对应，4 须与 2 的旧编辑身份一致。恢复时原件留存，复制到事务暂存，beforeWrite 再核对整树与作者稿，按相同目标顺序 CommitPreparedTargets。恢复后逐目标与原件执行 RawTree.Verify，重新核对旧子封存和父快照。作者副本仍是草稿，须另授权重新加载。

派生首次适配要求目标父版本恰为 introducedIn，旧父版本和实树须分别对应 fromVersion、fromSealHash。已经适配后，父发生真实内容更新时，仅当旧快照直接对应首次封存、目标是紧接的补丁、结构及 GUID 不变、旧快照和当前父的迁移清单与工厂均与保留声明一致时接受。更远历史缺少可信封存证据，停止并回总控。

### 模块脚本和场景标识的结构迁移

已接入场景模式且有独立封存的模板，可在项目中心选择「预览结构迁移」。无模态入口使用 `action=save` 和 `parameters.structureMigration=true`。沿用普通保存的身份核对、差异逐路径授权、预览凭据和事务回滚。首次适配仍走 `derived_adapt`。执行前处理已有草稿，勿混入其他改动。

- 允许把 `Game/Module/<模块>` 直属脚本与原 meta 同名移动到同模块一级普通职责目录。保持内容、GUID 和程序集边界。新目录只容纳移动的脚本及配对文件，目录 meta 必须使用标准空配置。
- 允许在 `Game/Scenes` 下追加符合 `EmberHierarchyMigration` 完整格式的 Rainbow Hierarchy V2 编辑器规则根。只接受固定组件、标识、规则及根列表末项。删除新增块后须还原封存哈希。任意手工配色、重排对象或重序列化不在白名单内。
- 原作者默认扩展须单独核对签收。只接受选择与契约不变的绑定更新，保存时记录可与旧封存核对的来源。

保存后逐项核对实际路径、编辑记录及 `structureDraftHash`。此时仍是作者草稿，可回载，禁止消费。父结构草稿经过反向校验后，子模板仍按独立父快照和原封存核验，不推进父指针。

结构草稿可再次使用「预览结构迁移」修正随迁脚本的文档引用。范围限于已有的 Game/Documentation 下的 Markdown 文件和 TemplateSkills 下的 test_*.py 路径。项目中心按实际移动清单反向还原，整份文件必须匹配封存哈希。不得增删文件、修改 GUID 或夹带脚本与场景改动。其他内容修改前应另行授权下一补丁封存。封存前重新核验迁移，保留原场景迁移声明。

### 派生模板独立内容维护

已接入且所有祖先均已同步时，先保存编辑器中的业务资产，再用项目中心普通 save 预览并按路径授权。核对模板 ID、各级父指针、父封存、快照、子级旧 seal、当前存储和作者身份。首次适配仍须 derived_adapt。纯指针更新只更新元数据，不能混入内容或版本变化。父内容有更新时，先保护作者副本，按前述证据要求适配。若草稿期间上游已改变，保留草稿并回总控，不得伪造历史。

可改已存在的 UI、文案、普通配置和非契约业务实现。自 0.36.1 起，已接入的派生模板可在原有目录中新增文件，资源与 .meta 必须成对且使用唯一的新 GUID。封存预览逐项列出新增路径，保留首次场景迁移声明。目录变化、删除、换名、换 GUID、改已有 meta 仍需另定迁移方案。迁移清单、模式配置、工厂、启动器、六角色场景和四个状态文件均受保护。静态检查不能证明脚本的任意运行行为。

save 仅更新子级内容、当前哈希与编辑记录。可连续保存草稿，未改变版本、父快照、指针、声明和旧 seal。重新打开作者草稿也要通过维护核验。无变化无需写入。未封存内容不得部署或消费。核对存储后另行授权 bump，仅支持本子级下一补丁，封存已保存内容，保留首次声明。后续版本可核对当前 seal、历史声明格式、清单和工厂，不能从当前文件还原已不在仓中的旧版本字节。发布前仍需真实消费和运行验收。

身份核验先检查父字段和 ParentSnapshot~ 是否一致。缺少 parentId 仍有父指针或快照时请恢复原件。作者确认期间投影改变须重新预览。项目中心只对已适配的派生内容开放下一补丁，不能通过手动版本改写区间。

### 已接入派生模板的示例场景同址 GUID 修复

Unity 6000.5.4f1 Windows 的全局场景列表赋值会在路径与开关均未变化时跳过仅 GUID 的变化。此修复和对应撤销只改全局对象 m_Scenes 中已核准三行的 guid 字段，并核对序列化内容与全局清单读回。独立 Profile 不写。不得临时清空列表、切换开关或强制全局保存。

出现异常时先停止，不重试。保留完整异常、原票与恢复目录，按方向、阶段、attempted 和首个差异核对。attempted 是已尝试步数，首差索引从 0 开始。“仍为前像”表示本次检查未看到目标写入，不能单凭此认定外部编辑。“未知第三态”须保护当前内容。其他设置仅显示长度与指纹。查看逆序回滚和终验结果，再分别核对设置、原件和活动票。即使菜单返回成功也不代表修复完成，缺后像或票据时禁止继续结束、切换或撤回。

仅适用于旧子首次适配，旧子和旧父快照原本没有三个示例场景，封存直接父级的三个示例 GUID 留在已接入的全局清单，子级在相同路径创建了独立场景。普通导入不会替换这些引用。新接入会检查场景路径和 GUID 往返映射，有失效行时先核对原始清单。

在“Ember / 场景清单 / 预览修复示例场景同址 GUID”核对三行索引、路径、开关及旧新 GUID。取消不会创建凭据。确认前应保存作者设置并核对独立 Profile。只有旧子封存、直接父级、示例角色、原始登记、两份设置和当前编辑身份一致才可确认。仅替换三项 GUID 及对应登记和来源，保留清单顺序、开关、其他行和独立 Profile。无法核对磁盘格式或发现漂移时停止。

修复后请在切换模式、改动清单或变更作者稿之前，在“Ember / 场景清单”选择一种处理方式。

- 要继续使用有效的子级 GUID，打开“保留示例场景同址 GUID 修复并结束票据”。核对工程、模板、原 ID 目录、三行和开关，明确确认“保留修复并结束”。取消不写。结束后仅同址票据被释放，保留新登记与来源，两份设置及 Profile 均不重写，不能再从原同址票撤销。之后才切换模式或另行撤回编辑接入。旧单项修复票始终独立，其撤销仍要求自己的后像匹配。
- 要恢复原失效行，选择“撤销示例场景同址 GUID 修复”，确认前核对原始登记。此分支会恢复旧父级引用，不能保证此后可撤接入。

原件、后像和已确认保留决定在 Library/EmberSceneGuidRepairs/原ID 下，分别为 before.json、after.json、keep.json。异常时保留整个目录与票据，用“按原目录诊断同址修复票据”选择原 ID 目录。决定尚未发布且原票仍在时可重新审核。决定已发布且原票仍在时只能在后像一致后重新确认保留并结束，不得再撤销。决定已发布且原票已释放即已结束，之后的设置变化不要求重建票据。遇其他票、备份缺损、模式或映射变化、无法核对原 ID 等情况停止操作并留存现场，不要手删键、清理 Library 或用旧版本绕过。关闭其他同工程写入端，跨进程并发不保证原子性。

同址修复的前后像分别覆盖登记内存、全局清单内存和两份磁盘原件。任一步发生异常，仅当该项已进入本次写入且仍与预期后像一致时才回退。未知第三种内容原地保留，若无法完整恢复请保留异常信息、设置、票据及恢复目录，停止操作。撤销会再次核对直接父子封存、Profile 和全部清单映射。存在同址修复票据时禁止直接撤回编辑接入。撤销修复会重新出现原失效行，无法按常规流程撤接入时保留现场单独核对，勿删除凭据或强行撤回。
