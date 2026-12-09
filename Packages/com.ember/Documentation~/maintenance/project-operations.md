# 项目中心无模态操作协议 v1

`Ember.Core.Editor.EmberProjectOperationService` 为 Editor-only public JSON 门面，复用项目中心正式保存、版本、加载、父同步和 Skill 事务。Core/UPM 不引用 MCP 程序集；可从现有 MCP `execute_code(action="execute")` 返回服务原 JSON，不要求专用 custom tool。

## 入口与参数

四个静态方法均返回 JSON：`GetCapabilities()`、`Preview(string requestJson)`、`Apply(string requestJson)`、`GetOperation(string operationId)`；`ProtocolVersion` 为 1。能力 `template-maintenance-v1` 同时检查这些真实签名及原维护 API。0.28.1 是公共模板版本技能的最低框架版本；仅版本号足够不代表具有 API。

请求字段：

| 字段 | 契约 |
| --- | --- |
| schemaVersion | 必须为 1 |
| action | save / load / bump / parent_sync / template_skills / general_skills_check / general_skill_install / scene_restore |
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

## dirty、并发与结果

Load的场景预览绑定完整有序SceneSetup、loaded/active、native handle（仅当前Editor session）、scene/meta原字节与GUID、PrefabStage和scene事件世代。相同路径/不同GUID与内容会明确打开目标模板的新场景，不承诺恢复旧内存。默认恢复原路径时，目标投影缺失任一原scene则scene_target_required；不得自动挑场景或遗漏原路径。open_target_setup可在已有具名授权中明确新目标。

任一用户Untitled（即使clean）、任何PrefabStage（即使clean）或dirty内容阻断Load，零关闭/零正式文件写。退出Stage/处理作者内容是具名前置步骤，之后重新预览。正常clean已保存场景在文件替换前全部移出，停在本操作拥有的内存空scene；原意指纹、业务文件指纹和停车现场指纹分别核对，自有转换不重签授权。停车不保存scene，不恢复Selection/Undo历史，不自动认领别人的Untitled。

Load文件committed后保持停车，分列sceneStatus与导入/编译；本轮主动编译和新domain事件完成后为awaiting_scene_restore。此时以scene_restore重新Preview/Apply，绑定原Load、实际新identity/hash、目标scene原字节和停车归属；该动作只开关scene，不重放文件Load。GetOperation不调用开关场景API。原Load在场景pending时继续阻止GUI/其他业务写入，只有查询/编译/具名恢复可以推进。

停车失败/完整文件回滚时，仅在原文件与现场仍可核、无新增dirty/用户scene时允许scene-only恢复原setup。文件Recovery/未知提交禁止打开混合基线场景。commit后导入/编译或重开失败保留新文件；仅重试scene child。重开回调造成dirty时记录dirtyAfterOpen，不Save或清dirty；新用户scene/dirty使恢复过期，不被原setup覆盖。跨domain可用SessionState与native handle/事件世代核归属；进程重启后不可证明停车身份则needs_decision，不按空路径或名字认领。

用户明确已在同一Editor会话手动恢复目标时，可以具名请求`scene_restore`的`sceneRestorePolicy=confirm_existing_targets`。此分支要求原Load已提交且观察到本轮编译完成、原停车scene已不存在、当前有序path/loaded/active与目标精确相同，逐scene的GUID及scene/meta原字节、业务身份/冻结业务指纹一致，无Untitled、额外scene、PrefabStage或作者dirty。Preview/Apply/排队执行均复核现场和指纹；失败保留现场。成功仅记录`scene_targets_confirmed_existing`和父子回执，通过原Gate收束，不调用scene打开/关闭/排序/激活/保存API，也不声称由服务重开。默认restore_parked不自动采用此分支，换进程或不明现场不被接管。

服务不调用DisplayDialog、全局SaveAssets或未保存场景确认。受影响dirty场景、PrefabStage、persistent资产列入blockers；具名作者持久化是独立前置步骤，完成后重新Preview。导入字体/Texture2D dirty不自动保存。仅在字体主资产clean、纹理为其非主子资产，且本动作完全不写其后备文件时，结果才逐对象列入readOnlyDirtyObjects；Save与Windows共同目录Load还须目标字体文件及meta原始字节完全一致。bump/parent_sync仅写模板快照或metadata，允许同一受限导入字体子纹理保持只读；字体主资产dirty或其他作者资产仍阻断。未知作者资产不享有该例外。描述绑定GlobalObjectId、dirty计数、纹理imageContentsHash及后备文件/meta原始字节指纹；不保存、不清dirty、不强制重导入。scene_restore只恢复场景并另核冻结业务字节。原GUI对话仍保留，GUI和服务共用操作门禁与正式事务；已accepted的操作阻止GUI或另会话进入写步骤。

Apply持久化accepted后排入Editor主线程的一次性update回调并请求PlayerLoop更新，返回operationId。相同ID/相同参数查询原状态；相同ID/不同参数operation_id_conflict。排队/活动任务不会由第二次Apply重建。结果journal在 `.utmp/ember-project-operations/operations`：首记录为`<operationId>.json`，随后在`History~/<operationId>/`追加十位有序的不可变JSON修订；每份先同卷临时写入并flush，再rename到全新路径。不会replace或删除读者持有的旧记录，也不因此重放正式事务。所有读取、门禁与跨domain查询均从首记录校验schema/工程/ID再消费最新修订；未知schema/归属/修订名保留并拒绝。该journal仅记录小型结果，不是业务文件提交器或崩溃恢复引擎。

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

importStatus、compileStatus、cleanupStatus与filesCommitted分列。编译事件与新domain只能说明观察到相应过程；客户端仍须核真实新程序集/MVID和Console。进程退出、commit与journal之间断点可为interrupted_unknown；journal不提供跨文件系统崩溃原子性。GetOperation不执行Save/Bump。域重载只观察/查询原结果，不能重放写步骤；未解决Recovery和未知备份需核所有权及原/现raw，OS拒绝时保留恢复资料。

编译按实际影响触发：实际Load、项目C#/asmdef/asmref或代码生成/源码恢复须主动MCP编译；模板metadata封存、只在Templates~/ParentSnapshot~中的父同步、纯发现副本同步、只读与no_change为not_required，不机械重编译。模板Skill独立源更新若增改删Unity代码/程序集输入则pending_verification；纯文档/资源源更新Refresh并观察导入，资源验证仍按公共规范。纯编译优先`scope=scripts, compile=request`；需要发现文件系统变化时先做不带ForceUpdate的普通AssetDatabase刷新。工具的all/assets或if_dirty不能仅凭名称视为普通刷新，先核实际实现，详见[编译规范](unity-validation.md)。not_required不替代已有源码修改必须做的本轮编译。

异常以根error和`errors[]`平面链保留，每项含index/parentIndex/referenceIndex、type/message/stack/HResult/Data；避免递归JSON字段的深度限制，不丢掉Aggregate各分支或实际移动路径。

通用检查以原下载器异步浅克隆/稀疏检出，返回固定commit与ticket。逐个general_skill_install预览/安装绑定同一缓存、catalog和本地state；分支后来推进不改变候选。重载后ticket过期，重新检查；已经安装的成功操作仍查原journal，不重装。

空返回/断连先GetOperation原ID。已知旧GUI调用仍可能有原生模态，按[Unity验证规范](unity-validation.md)提示用户检查原弹窗；不要重发Load、自动点击或假定所有Unity弹窗都消失。确认连接故障后才进入30秒×最多10次恢复。
