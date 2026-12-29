> 正式归档副本。记录中的 `evidence/`、`prompts/`、`player-witness/` 等相对历史路径统一映射到完整原件目录（原路径 `../../../.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/originals/`）。当前状态以 [handoff.md](handoff.md) 为准。

# V2：V1-001 定向独立复验

- 任务：20261124-build-pipeline-gm-isolation；2026-11-24，Asia/Shanghai。
- 验收聊天：01a20bd0-8e2e-7fa1-9dc1-9de288c37e7f / local；主聊天沿用H10。
- 输入：R1 / D1 / I1 / V1 / I2（`implementation-i2.md`）；实施本轮已结束，未并行改动同一基线。
- 范围：V1-001、AC01/AC06/AC08的确定实现缺陷及新增持久恢复适配；其他V1结论及真实Player缺口沿用。未重写历史 `acceptance.md`。
- **结论：V1-001 已解决，本轮关闭。未发现需要新增稳定问题编号的确定实现缺陷。** AC01/06/08由V1“失败”变为“原缺陷关闭，整体待真实构建/其余证据”；不将整个任务标记通过。
- 本轮未修产品；未运行Player、切平台、切模板、安装设备或全量/长时测试，未保存/Bump模板、提交、发布或归档。

## 候选、差异及编译证据

独立重算当前 `evidence/file-index.json` 84项及12项用户保护指纹。相对 `file-index-i1.json`，仅Transaction、公共构建手册两文件变化，新增Persistence helper/测试及各自meta共4文件；其余I1成果保持。复验结束最终仍84/84、12/12一致，见 `evidence/v2-protection.json`。

通过MCP确认同一工程、Windows64、无活动独立Profile，已加载Editor MVID=`e8ac808b-98dc-4946-bdf0-0e9c200598ba`，Tests=`56cc5014-7656-414b-ad33-12030234a5bd`，Runtime=`d1250cf9-98b2-41e4-a815-a103fcf1f781`。与I2最新候选一致，故复用其主动编译/域重载证据，不为纯验收再次主动重编译。Test Runner启动期间引擎另发生编译/域重载，未修改产品；最终加载MVID仍匹配。

I2最终三类job `541b5cbdda224932bdd46f5c1d6657dc` 的有效证据仅为succeeded/completed21、失败列表空，详细result=null；不把较早19/19明细当成最终21项完整NUnit明细，也不补造最终跳过/耗时汇总。

## 独立行为复验

### 原V1复现：有/无PlayerSettings覆盖均通过

独立创建两个仅本任务拥有的Windows Profile。分别无独立覆盖，以及通过Unity真实内部工厂建立PlayerSettings覆盖（仅用于fixture，未写生产私有字段）。每例按V1原复现顺序执行：Snapshot→Apply→仅SaveAssetIfDirty该fixture→Restore(true)→再次Restore(true)。没有调用全局SaveAssets。

| 观察 | 无独立PlayerSettings覆盖 | 有真实PlayerSettings覆盖 |
| --- | --- | --- |
| Apply后局部保存确实改变文件 | 是 | 是 |
| 第一次Restore错误数组 | 空 | 空 |
| 第二次Restore错误数组 | 空 | 空 |
| 内存bundleVersion | 0.1.0→1.2.3→0.1.0 | 0.1.0→1.2.3→0.1.0 |
| 独立磁盘读取的版本 | 0.1.0 | 0.1.0 |
| Profile原/结束dirty | false / false | false / false |
| GetComponent返回PlayerSettings原/结束dirty | true / true（可能为global对象，未当独立覆盖） | true / true（真实覆盖对象） |

证据 `evidence/v2-original-repro.json`，可重复的探针方法体 `v2-original-repro.cs.txt`；保存的journal在 `v2-repro-global/journal.json` 与 `v2-repro-override/journal.json`。原fixture已删除，不是待处理生产journal。

### 10项定向方法执行及其断言

先启动了仅六个具名方法/10个参数用例的EditMode job `d64a5d029a254bfc8a26a10d64c9756c`，未选整个程序集或全量测试。启动期间MCP域重载断连；按30秒间隔两次恢复后，同一job返回初始化超时、completed=0、result=null。**该job不计通过，也不计产品断言失败。** 编辑器后来有TestRunner清理告警，因此只陈述服务器没有取得用例完成结果，不据此断言Unity实际一个用例也未运行。见 `evidence/v2-tests-initialization.json`。

原job状态明确终止且Editor恢复idle后，改为在MCP `execute_code` 中同步调用以下测试方法与现有NUnit断言，逐项捕获异常。这是具名方法执行/断言证据，**不是Test Runner/NUnit报告**；没有重发结果不明的测试job。10/10调用未抛断言/执行异常，总方法耗时约17.9秒：

- AppliedProfileSaveRestoresDiskMemoryAndDirty(false/true)：2项，含保存后恢复、dirty恢复、仅fixture重导入及重复恢复。
- NamedRecoveryReadsPersistedJournalAfterAppliedSave(false/true)：2项，生产Recover仅读持久journal，Failed/NotExecuted、不补编号、清journal。
- ExtraProfileChangeIsPreservedAndBlocksSave(false/true)：2项，额外内存内容/磁盘内容在写前拒绝、原文件不被覆盖。
- PlayerOverrideThirdValueOrExtraContentIsPreserved(false/true)：2项，真实覆盖第三值/其他Player字段被保留并拒绝。
- ExtraRawDiskContentCannotBeErasedByRestorationSave：1项，附加注释字节保留、恢复不覆盖。
- RunnerCommitsOnceAfterLegalProfileSave：1项，真实Runner+明确模拟Player执行器，保存后恢复成功并只提交编号1；不能证明实际Player。

逐项参数/断言结果与耗时见 `evidence/v2-direct-tests.json`。未为了取完整框架报告继续反复启动TestRunner。

## 源码与持久化契约审查

直接审阅 `EmberBuildProfilePersistence.cs` 全文、Transaction接线、回归测试、公共手册和I2原始证据。修复没有简单删除原漂移检查，关键边界如下：

| 核验点 | 实际实现及判断 |
| --- | --- |
| 受管值合法组合 | Capture/Own对每个映射值仅接受journal原值或应用值，检查后才从语义指纹中剔除；可接受部分应用/部分恢复的组合。原/应用值外的第三值拒绝 |
| managed-reference平台数据 | 按m_PlatformBuildProfile.rid在references.RefIds精确找平台data，不把rid包装当数据；其余表内容保留参与指纹。映射/结构未知则失败，未私写平台字段 |
| 真实PlayerSettings覆盖 | hasOverride由持久YAML存在性确定；有覆盖时读取真实PlayerSettings全语义，仅移除本次version/code值。YAML缓存不作为独立业务内容，但其他Player字段仍受真实对象语义及磁盘文本保护；无覆盖不清理/保存global PlayerSettings dirty |
| 引用与重载 | 对instanceID引用规范为GUID/local ID，不存实例号static快照；无法取得稳定身份时拒绝。Validate/Finish每次重新捕获内存并独立读磁盘；日志中有版本/原应用值/不变量/dirty，未存整份PlayerSettings或密码 |
| 磁盘原始文本 | 严格UTF-8读取，保留BOM；只替换已核验的明确临时标量位置，数量/布局不符拒绝。额外注释/内容/编码变化参与rawInvariant，不能通过语义等价被抹掉 |
| 非空宏派生标记 | 仅在完整m_ScriptingDefines数组非空时规范化m_HasScriptingDefines为派生true；宏数组本身始终保护，空数组时的标记也保留。只读本机IL明确OnEnable/ValidateDataConsistency的此行为；没有把任意宏变化列入忽略 |
| 写前与写后 | Transaction:147在字段恢复前Validate；Finish:223—237重新验证内存/磁盘，磁盘仍应用态时先写PersistRestoration journal，再比较刚读的精确文件指纹，只SaveAssetIfDirty本Profile；保存后独立读取并确认全原值，再检查内存 |
| dirty及幂等 | 只有所有守卫与值恢复成功后才恢复原Profile/覆盖dirty；磁盘已原态不重复保存。原dirty=true被恢复为true，不假装原本干净 |
| 旧journal | version/invariant缺失明确拒绝，保留现场。未改写V1旧journal或为已删除历史fixture猜测恢复 |
| 事务提交 | Runner和State成功提交规则未放宽，恢复失败仍不提交编号。具名Recover不重放Player、不补提交；唯一State提交点保持 |

额外宏的动态拒绝证据复用I2真实域重载中NiceVibrations新增宏的反例；没有重新改宏/编译。审阅 `i2-unity-derived-define-cache.txt`，其派生条件与当前生产规范化限制相符。最后两项宏测试只接受I2最终job的聚合状态+源码/该真实反例，不宣称有最终逐项NUnit明细。

未发现可确认的放宽导致第三值/额外内容被覆盖，也未发现本轮已验证的合法保存/重复恢复路径仍被误拒绝。未知Unity布局、无法稳定标识的引用仍会保守拒绝；此结论不扩大为其他Unity版本或所有Profile覆盖类型已验证。

## 真正跨域恢复证据核验

复用并核对I2同一候选的 `i2-reload-manifest.json`、`i2-reload-journal-before-success.json`、`i2-reload-success-request-and-before.json`、`i2-reload-success-after.json` 和 `i2-reload-success-result.json`：

- manifest/应用态journal时间05:30:45 UTC之前；明确MCP脚本编译请求之后，编译完成1795498260508、域重载完成1795498265413，晚于manifest。
- 重载后生产Recover输入只有journal路径；恢复前内存版本1.2.3，之后内存/独立磁盘均0.1.0，Profile dirty=false、覆盖PlayerSettings dirty=true，与journal原值一致。
- Failed/NotExecuted，restorationErrors空，recoveryRequired=false、committedBuildNo=0，State不存在，pending空且journal删除。
- 当前源码只由journal数据重建安全基线，未发现依赖重载前transaction/static对象的隐藏路径。故该证据可用于跨真实域重载签收；本轮未为相同候选再请求一次重编译重复见证。

第一次额外宏冲突fixture的手动清理与此成功Recover明确区分；Unity闪退原因不作推断，也未把用户重启当恢复成功。

## 问题与AC增量结论

| 项目 | V2结论 | 尚需 |
| --- | --- | --- |
| V1-001 | **关闭**：原复现独立通过，有/无真实覆盖均两次Restore无错误；合法落盘已纳入安全恢复 | 实际Profile Player构建仍属于P矩阵 |
| 新问题 | 无新确认实现缺陷，无V2-xxx编号 | 未覆盖项保留为缺口，不猜测为缺陷 |
| AC01 | 原失败原因关闭，整体待验证 | 完整GUI与集中真实构建发起/结果 |
| AC06 | 原失败原因关闭，整体待验证 | 有效无Profile/独立Profile真实构建，实际Player/Quality覆盖与实际options；原TopdownArena输入处置 |
| AC08 | 原失败原因关闭，整体待验证 | 至少一次真实成功/恢复，真实取消、提交后镜像故障等V1保留项 |
| AC02/11/12 | 沿用V1通过 | 本轮未改变其结论 |
| AC03/04/05/07/09/10 | 沿用V1待验证 | P1—P5、Release运行/程序集、真实产物字段/metadata及剩余交互等 |

额外Quality夹具探针没有建立出可签收的真实覆盖，其工具代码遇到NullReference后已清理专属fixture；未把这次探针错误认作产品缺陷，也未用私有字段写入强造通过。真实Quality覆盖仍必须随P4验证，见 `evidence/v2-quality-probe.json`。一个早期探针因误引用未声明的诊断类型而在执行前编译失败，已改正后取得原复现结果；不是产品程序集编译失败。

## 最终现场与交回

最终 `v2-final-context.json`：Windows64、no Profile、非Play/非编译/非更新，FrameworkScene单场景非dirty；bundleVersion=0.1.0、AndroidCode=1，AAB/Dev/Debugger/Profiler/Deep/Wait均false；pending空，正式配置/State均未创建。专属fixture与空Build Profiles目录/meta已删除。

Console错误0，保留3条告警：MCP WebSocket重载连接、TestJob初始化超时、TestRunner发现空Build Profiles目录未清理。目录已在收尾安全清理；没有清Console冒报warning0。原始堆栈见 `evidence/v2-console.json`。

TestRunner启动重新生成slnx。逐行去除三个Ember.BuildPipeline项目项并规范结尾换行后与原稿一致，先保存生成态证据，再校验当前指纹后恢复原字节；最终12/12保护一致。见 `v2-slnx-generated.xml`、`v2-slnx-restore.json`、`v2-protection.json`。未修改产品实现，未覆盖任何用户新编辑。

主聊天可据此收取V2：当前没有新增确定源码阻断，下一步在候选可审查后统一处理原失效全局场景的明确决定及真实构建授权；P1—P5、Android和设备动作仍未授权/未执行。任务仍未完成，不归档、不发布。
