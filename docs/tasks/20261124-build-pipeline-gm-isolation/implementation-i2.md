> 正式归档副本。记录中的 `evidence/`、`prompts/`、`player-witness/` 等相对历史路径统一映射到完整原件目录（原路径 `../../../.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/originals/`）。当前状态以 [handoff.md](handoff.md) 为准。

# I2：V1-001 定向返工

任务 `20261124-build-pipeline-gm-isolation`，R1 / D1，输入H8及V1验收。2026-11-24，Asia/Shanghai。实施聊天沿用 `01a20b99-cf6f-7f20-bc41-9f84d306e5f2` / local；主聊天 `01a20b69-199d-70a0-892d-e895004b04b7` / local。本文件保留I1与V1历史，不替代 [implementation.md](implementation.md) / [acceptance.md](acceptance.md)，不自行宣告独立验收通过。

## 根因与修复范围

V1-001反证成立。I1只接受最初Profile文件指纹；本次临时标量被正常保存后，内存字段虽回原值，磁盘仍为合法应用态，硬比较会永久拒绝恢复，具名恢复复用相同条件也失败。当前本地化构建处理器确有SaveAssets链及common_ui_text源，不是未来假设，也不能继续记为仅P4缺证。

实际改动限定包内Editor/Tests及构建手册：

- 新增 `Editor/EmberBuildProfilePersistence.cs`，负责活动Profile与独立磁盘序列化对象的安全核对、合法保存识别及局部持久恢复。
- 更新 `EmberBuildTransaction.cs` 的Snapshot/Apply/Restore接线与journal字段；Runner成功提交规则不改，恢复仍必须全部完成。
- 新增 `Tests/Editor/EmberBuildProfilePersistenceTests.cs`，覆盖保存边界、真实PlayerSettings覆盖、重导入/反序列化journal后的具名恢复、额外数据/第三值及模拟Runner成功提交；沿用原事务/Profile相关回归。
- 更新公共构建手册。未修改GM业务、模板快照、既有本地化处理器或其合法保存流程；未调用全局SaveAssets，未修剪TopdownArena。

I2写前原字节见 `evidence/i2-before.json` / `i2-originals/<sha256>`。I1的80项指纹索引已另存 `file-index-i1.json`，保留V1核对依据；当前候选索引仍由更新后的 `file-index.json` 承接。

## 安全协调方式（D1的具体修正）

1. journal保留每个实际临时字段的原值/应用值，新增版本化Profile持久恢复基线。规范化指纹只排除这些明确字段的值，其余Profile数据完整参与哈希。
2. Unity 6000.5的EditorJsonUtility将平台设置保存为`references.RefIds` managed-reference表；实现先按rid找到真实平台数据，再只排除本事务拥有的Development/Debugger/Profiler/Deep/Wait等字段。不能把rid对象误当设置数据。
3. Profile有PlayerSettings覆盖时，检查真实覆盖对象的完整序列化数据，仅排除本次bundleVersion/AndroidCode。Profile的PlayerSettings YAML是持久缓存，由覆盖对象的完整语义指纹保护；不因为排除缓存就允许改其他Player设置。无覆盖时不清理/保存全局PlayerSettings的dirty状态。
4. 引用通过GUID/local ID规范化，避免把重载后的实例号当用户变化。读取磁盘使用公开`InternalEditorUtility.LoadSerializedFileAndForget`得到独立对象，finally销毁；不导入/切换活动Profile来探读磁盘。journal只存标量/布尔/哈希，不保存整份PlayerSettings或密码。
5. 磁盘除语义检查外还有文本不变量：仅遮蔽本次明确临时标量所在的已核验Unity YAML位置，其他文本字节参与哈希。额外注释/内容也不能被局部保存抹掉。未知布局明确拒绝，不扩大排除范围。
6. Restore先验证内存和磁盘：每个受管值只能等于原值或本次应用值，其他序列化内容与文本必须匹配基线。第三值/额外变化在写入前被拒绝，保留现场与journal。正常恢复时逐字段回原值，原有逐项异常聚合保留。
7. 磁盘仍为合法应用态时，先持久写入`PersistRestoration`阶段，核对刚读取的精确文件指纹，再只调用本次Profile的`AssetDatabase.SaveAssetIfDirty`，包括它的PlayerSettings覆盖缓存；重新读取磁盘确认原值。磁盘已为恢复态则不重放保存。最后恢复Profile及覆盖对象原dirty状态。
8. 具名Recover只读取journal中的身份、字段对和不变量，接受合法部分应用/恢复组合；不依赖原事务实例或static快照。保存前/后中断都可重新判断，不重放Player或补编号。旧I1 journal没有此安全基线时明确保留并要求人工复核，不猜测；V1导出的旧journal/已删除fixture是历史证据，本轮不改写它。

所有生产设置值仍经既有公开PlayerSettings/EditorUserBuildSettings API；没有生产私有字段写入或调用私有Profile工厂。为建立真实覆盖fixture，测试仅对自己创建的资产调用Unity内部`CreatePlayerSettingsFromGlobal`工厂（6000.5无公开创建入口），随后使用公开设置与局部保存；该反射不进入生产恢复路径。

## 定向验证记录

仅通过Unity MCP编译/域重载/Console；新增文件普通Refresh后显式请求脚本编译，后续scope=scripts。没有dotnet、BatchMode、日志轮询或全资源ForceUpdate。定向测试只过滤新增持久恢复类及原事务/Profile类，未运行全程序集。

- 首轮新9用例在Snapshot阶段因平台managed-reference映射失败，未应用字段，见`i2-tests-01.json`。
- 第二轮18项8通过/10失败，暴露项目LitJson的JsonMapper不接受顶层标量写入；规范化键改用JsonData标量序列化，未修改公共LitJson，见`i2-tests-02.json`。
- 修正后18/18通过，0失败/跳过，25.0603秒，job `6ee171be206c49749ea4710c0e57fb9d`，见`i2-tests-03.json`。包括有/无覆盖的保存→恢复→重导入→再次恢复，具名Recover读取持久journal，Root/PlayerSettings额外数据和第三值拒绝覆盖，及模拟Runner保存后成功编号一次提交。
- 后续补磁盘原始文本保护及真正跨域重载见证，最终结果和MVID在收尾段补录；未以本段中间通过结果冒充最终候选通过。

测试的`ImportAsset(ForceUpdate)`仅指向本任务自己的临时Profile，验证从磁盘重载后的状态，不用于字体或全局资源。临时平台始终Windows64，不切目标。Player执行器是明确模拟，不是实际Player构建。

## AC与边界

本轮只处理V1-001对应AC01/06/08的确定实现缺陷与相关回归，修复结论由原验收聊天复验。其他V1待验证项保持：P1—P5、真正Player/Quality覆盖构建、Release运行/程序集/完整交互、Android IL2CPP/设备、真实取消及更完整镜像故障矩阵。原失效TopdownArena仍保留。长时Player/Android仍未授权、未执行。

不创建聊天，不归档，不自动提交/保存Bump模板/发布/升级消费端。最终记录需包含当前候选指纹、12文件保护、最新MVID和活动上下文恢复，供主聊天收取后交V1定向复验。

## 重载见证中的新反证与重启现场（历史记录）

- 原始文本保护加入后，19/19定向用例通过，job `3d79be9325a441dba84a2e939754f0fb`，29.6289秒，见`i2-tests-04.json`。随后严格UTF-8字节解码/保留BOM的小调整尚需最终主动编译验证，不能把上一轮结果作为最新候选通过。
- 第一次真实域重载已完成（完成时间戳见持久化资源证据）；具名Recover安全拒绝了重载中新增的宏：现有`Assets/ThirdParty/Feel/NiceVibrations/Define/NiceVibrationsDefineSymbols.cs`的InitializeOnLoad为活动Profile加入MOREMOUNTAINS_NICEVIBRATIONS_INSTALLED。磁盘语义/原始文本仍匹配journal，内存宏数组变化，属于明确额外内容，不能忽略。拒绝证据见`i2-reload-external-define-rejection.json`。该任务自有冲突fixture在证据复制后已退出并删除，任务自有pending文件同步清理；不是生产Recover成功，未计成功见证。
- 第二次专属fixture预置宏并保存时Snapshot发现另一真实Unity差异：本机`BuildProfile.ValidateDataConsistency`在scriptingDefines非空时把m_HasScriptingDefines从false派生为true；独立磁盘加载运行此校验，故内存/独立对象的缓存位可能不同。规范化需仅针对非空宏数组的此派生标记；宏数组本身必须完整保护，空数组下标记也不能泛化忽略。只读本机Mono.Cecil证据`i2-unity-derived-define-cache.txt`。修正尚待继续，本轮尚未交付为可验收候选。
- 一次运行时反射IL探读请求返回success=false、无错误细节，随后MCP失去会话；尚不能据此认定崩溃原因。用户经主聊天反馈“刚才闪退了，我重启了”。主聊天要求等待澄清重启对象，已暂停新的编译/Apply/Recover/切Profile。没有重放该结果不明请求，后续IL改为进程外只读本机程序集元数据，不再在Editor枚举GetMethodBody。
- `i2-restart-snapshot.json`记录持久pending为空、剩余未应用fixture `EmberBuildI2-9a8404dbced64dabb06eebac929fa259`及原字节副本。该fixture的Snapshot在写journal/Apply前被拒绝，版本仍0.1.0。保护11/12一致，slnx差异待核对是否仅Unity生成的三个程序集条目；未在等待时覆盖它。后续只读资源已重新连接同项目实例、fresh session，idle非Play；重启不算恢复成功，当前Profile/字段仍待获准后核对。

## 最终候选与自检结果

I2本轮实施已结束，候选供原V1聊天复验；不自行改变独立验收结论。上节进行时状态已由以下证据闭合：主聊天转达用户确认重启对象为Unity Editor；新进程160596、启动UTC05:19:29，重新连接同一工程。实际上下文/owner/活动fixture/无pending已只读核对后按既有授权继续。旧owner179312不再存在，但当时没有待恢复生产journal；未因重启猜测操作成功。

派生缓存修正已经实现：只有宏数组非空时，将用于指纹的m_HasScriptingDefines规范为true，并同等规范原始YAML标记；真实宏数组及空数组时的标记仍保护。不是生产字段写入。额外宏仍拒绝，已有NiceVibrations源码未改。严格UTF-8字节解码保留BOM，未知布局/无效编码明确失败。此为D1持久恢复细节的必要适配，R1范围不变。

### 最终定向测试

过滤仅以下三类：

- `Ember.BuildPipeline.Editor.Tests.EmberBuildProfilePersistenceTests`：最终12项。
- `Ember.BuildPipeline.Editor.Tests.EmberBuildTransactionTests`：7项。
- `Ember.BuildPipeline.Editor.Tests.EmberBuildProfileIntegrationTests`：2项。

最终job `541b5cbdda224932bdd46f5c1d6657dc`为`succeeded`，completed=21/total=21、failures_so_far为空，服务器起止差42.126秒，见`evidence/i2-tests-06-final.json`。宏用例结束后的原生域重载导致MCP详细result=null；最终证据不提供NUnit逐项耗时/跳过汇总，不能补造“0 skipped”或完整明细。此前原始磁盘保护版本19/19 Passed、0 failed/skipped、29.6289秒的完整明细在`i2-tests-04.json`；最终新增两项分别验证非空宏的派生缓存不会误拒绝、真正额外宏应保留并拒绝。原V1可按同一三类过滤复验，默认不扩大到程序集。

`7d1eb63dab974f7782fa2ad50b297b65`启动初始化超时，0项开始，不计通过。原因时间线显示任务fixture退出后又发生Unity编译/域重载；已查询原job确认failed，再恢复测试前唯一干净FrameworkScene后启动上述新job，没有重放结果不明的测试请求。结束查询也曾TimeoutError；30秒后恢复、按原jobId取得succeeded，不重新跑测试。中间超时原样保存在`i2-tests-05-initialization-timeout.json`和`i2-tests-06.json`。

### 真正跨域的持久恢复见证

`i2-reload-manifest.json` / `i2-reload-journal-before-success.json`记录独立fixture含真实PlayerSettings覆盖与预置NiceVibrations宏：Snapshot→Apply→仅SaveAssetIfDirty本fixture，内存和磁盘临时版本1.2.3。随后显式MCP请求脚本编译，确认编译结束1795498260508、域重载完成1795498265413、idle/非更新；该时间晚于manifest，不是仅重新创建transaction实例。

重载后直接调用生产`Recover(journalPath)`，没有原transaction/fixture实例输入；成功恢复内存与独立磁盘版本0.1.0、Profile dirty=false、覆盖PlayerSettings dirty=true（journal原值即true），pending为空且journal删除。结果Failed/NotExecuted、restorationErrors空、recoveryRequired=false、committedBuildNo=0，正式State仍不存在。证据`i2-reload-success-after.json` / `i2-reload-success-result.json`。并未执行Player。原始冲突fixture的手动测试清理与此次真正生产Recover成功明确分开记录。

成功后退出并删除专属fixture及空Build Profiles目录/meta。最终无Profile、Windows64、FrameworkScene单场景且非dirty、非Play，bundleVersion0.1.0、AndroidCode1、AAB/Dev/Debugger/Profiler/Deep/Wait全false；正式共享配置和State均未创建。

### 编译、文件与保护

最终代码批次主动MCP scripts/request编译完成，证据`i2-compile-final-request-and-state.json`；跨域见证又取得完整请求/完成状态。最新加载MVID：

| 程序集 | MVID |
| --- | --- |
| Ember.BuildPipeline.Editor | `e8ac808b-98dc-4946-bdf0-0e9c200598ba` |
| Ember.BuildPipeline.Editor.Tests | `56cc5014-7656-414b-ad33-12030234a5bd` |
| Ember.BuildPipeline.Runtime | `d1250cf9-98b2-41e4-a815-a103fcf1f781` |

最终Console error/warning查询0条，见`i2-final-console.json`；最终状态/字段/MVID见`i2-final-editor-state.json` / `i2-final-context.json`。曾出现的既有GameTables CS0436警告只记中间状态，未因本任务修改其源码。引擎实际字体导入次数未测量，不宣称零；未主动强刷字体。

I2实际产品改动共6文件：修改Transaction及构建手册；新增Persistence helper/测试及各自meta。相对I1只有两个既有候选文件变更、四个新文件，其他I1成果保持。当前`evidence/file-index.json`共84项，历史`file-index-i1.json`仍保留80项。`i2-final-protection.json`确认84项候选0漂移、12项用户保护0漂移。slnx仅Unity新增三个本模块csproj条目及结尾换行；逐行核对无其他差异后从原字节恢复，生成态副本保留`i2-slnx-unity-generated.xml`。git diff --check通过。未改快照/既有GUID/Binding或原TopdownArena。

### 交回与剩余边界

V1-001 / AC01、AC06、AC08的合法保存永久恢复失败根因已修复并完成上述定向自检，仍须原独立验收聊天复验后判断。第三值、额外Profile/覆盖PlayerSettings、额外原始文本与额外宏仍拒绝覆盖；不依赖静态快照、不全局SaveAssets、不为旧缺基线journal猜测安全性。

真实P1—P5 Windows Player构建/运行（约15—60分钟或更长）、Android IL2CPP APK（约15—60+分钟）、设备与实际Quality覆盖/Release交互仍未授权且未执行。剩余AC证据缺口沿用V1：AC03/04/05/07/09/10及实际产物路径，AC01/06/08尚需独立确认本次修复；不以Editor/模拟执行器证明Player。原失效全局场景的处置仍由主聊天取得具体决策。本轮不请求/消耗长时授权，不自行验收通过、创建下一阶段或归档。
