# 包内 EditMode 失败修复

日期：2026-12-09（Asia/Shanghai）。接续字体补丁全量测试的 91 项失败，用户明确要求处理失败并重跑。沿用当前对话实施/自检，不创建子代理或其他阶段对话；不创建或启动嵌套 Unity/Player/消费验证工程，消费端验证留给消费端。

## 基线与约束

- 原全量作业 `6c6233cfddcc42c495565f376c943bde`：1463 项，1371 通过、91 失败、1 跳过。原始证据见 [字体任务记录](../20261208-font-patch/implementation.md)。
- 当前正式模板 base 0.13.6，包为未发布 0.30.0；保留字体补丁、原美术整改和 Patch 时序修复。禁止本轮暂存/提交/发布/包升版，不直接编辑模板快照或 hash。
- 同一对话已有包内全量及长时测试授权；先相关回归，后正式全量。现有包内目录事务夹具只是单元测试，不作为消费端验收。
- 本轮非 LFS 工作区状态和原始差异保存于 `.utmp/editmode-repair-20261209/status-before.txt`、`before.patch`。其他任务归档不覆盖。

## 修复与诊断（进行中）

1. BuildPipeline 的四项非法状态测试原本直接写工作根文件，依赖其他测试先创建目录。改为每例创建/清理自有 GUID 目录，确保测到格式拒绝而非目录异常。
2. FSM 旧测试仍借用兼容 Register 授权，或直接写配置后不刷新元数据缓存。引入仅 `UNITY_INCLUDE_TESTS` 下的内部测试 scope：使用真实 CreateConfiguration 生成身份/传递依赖 hash，建立测试前置，主动失效测试刚写的缓存，结束恢复原字节；不修改生产权限判定。
3. 关卡、对象和房间图夹具显式建立扩展前置；需要调用正式 Save 的用例先有界等待真实 Editor idle，不关闭 isUpdating/编译/播放门禁。缓存恢复测试等待实际异步恢复完成，不由用例强刷 Tilemap。
4. 并发事务在检查 Interlocked 之前调用 SessionState 门禁，导致工作线程收到 UnityException。将并发拒绝前移；进入事务后仍按原正式门禁与写前校验执行，finally 仍释放占用。
5. LoadScene 类原 OneTimeSetUp 要求最初 TestRunner bootstrap 活到全量后段；其他测试可已经恢复具名场景。现在接受当前 clean 的具名现场；若仍有 Untitled，继续严格验证 runner 归属，不认领未知或 dirty 场景。
6. Skill 回滚原失败暂未稳定复现。未修改代码的三项定位作业 `19a82023d2db4cb9b875b19a59fa0f60`：2 通过、1 失败；其中原 Skill fault=0、房间图单例通过，仅蓝图缓存前置失败。不能因一次单例通过就认定回滚问题已修复。

## 本轮验证

第一批代码经普通 AssetDatabase.Refresh + 显式 RequestScriptCompilation，确认本轮编译/域重载完成、Core Editor 新 MVID `00701ae8-2cb3-467e-b312-8d26a43780ab`、测试 scope 已加载、编辑器 idle、Console 无错误后发起相关回归。

相关作业 `06d17852b864467cb851aa789da63888`：192 项，189 通过、3 失败、0 跳过。仅剩对象 GUI 用例；场景恢复 24 项已实际执行，不再整体 SetUp 失败。GUI 直接原因：夹具只登记对象适配器，缺少工作台要求的关卡适配器，窗口提前绘制缺失提示，未绘制复制按钮。已仅为 GUI 夹具登记最小关卡适配器，不模拟真实玩法或试跑，并保留真实 GUI 点击/绘制断言。

补齐 GUI 引用后，重新主动编译，确认新 Level 测试 MVID `a5b5ab1b-f8cf-4193-81c6-c058190ac6a4`、Core Editor MVID `1552bda0-c676-4251-be4e-c68bf04566df`，域重载完成、idle、Console 0 错误。作业 `3f5f55c757394b48a3defb6fbf104eba` 的 11 项 GUI/渲染回归全部通过。中间作业 `e29e48991f2b443994ed31dd1cfcc41d` 在存在编译错误时被错误启动，不计为有效验证；保留该问题说明，不以其结果交付。

GUI/渲染测试的输出已统一移到 `.utmp/ember-test-evidence/`，不再覆盖历史文档截图或其他任务归档。第一批回归生成的历史截图已按开工 clean 基线恢复。

已备份当前 Assets 受管根、ProjectSettings、.agents 和 SharedAssets/Fonts：14392 个文件，共 153841948 字节，包含物理目录清单与按 SHA-256 去重的原始字节，用于核对和恢复测试副作用。

第一轮全量重跑 `b53242fc3de4408bbe57027063340346` 在 803/1463 后通过 TestRunnerApi.CancelTestRun 原生取消（native guid `2cfa3a48-07f9-4171-9160-1c55d438ba1c`），不计完整验收。此前仅 LoadScene 24 项 OneTimeSetUp 失败：全量前序用例把原生 job 持有的 bootstrap 留为 dirty。只读确认实际 InitTestScene 是唯一 active Untitled，仅默认 Camera/Light，无子对象残留。

取消后核实 native running jobs=0，原 FrameworkScene 已恢复且 clean；MCP 的回调遗漏造成缓存仍显示 running，先用 clear_stuck 清理孤儿 job，再在核实原生零作业后清除插件 TestRunStatus 过期状态；不修改插件文件或测试结果。停止前快照见 `.utmp/editmode-repair-20261209/full-1-cancelled-progress.json`。

LoadScene 夹具现严格匹配 native job 场景身份；只有其中无对象或仅 Camera/Light 默认组件、无子对象且无 PrefabStage 时，才重建这个 SDK 自有临时场景，拒绝认领其他场景。具名场景及所有生产 dirty 门禁不变。重新显式编译，编译完成事件 `1796752524490`、域重载 `1796752529469`，UI 测试 MVID `01671b64-db18-4af6-93b0-5628d998c054`、idle、Console 0 错误。场景回归作业 `adbe0cacef1e45fca5408bee6226e23d` 待收取。

当前状态以文末最终结果为准；尚无完整全量通过结果，不宣称包内全绿。恢复材料及后续证据保存于 `.utmp/editmode-repair-20261209/`。

## 最新范围调整

场景回归 `adbe0cacef1e45fca5408bee6226e23d`：24/24 通过，422.53 秒，证据 `scene-related.json`。随后启动的全量 `c4017fa6653549438529bc36f3d66769` 因用户明确改为“不要全量重测，只测试失败的部分”而原生取消；停止时 64/1463，0 失败，不计全量验收。确认 native jobs=0、原 FrameworkScene clean 后清理 MCP 残留状态。首次 clear_stuck 因未附筛选被自动审批误判为全量而拒绝；附明确91项失败筛选重试后清理成功。

用户最新指令取代此前全量重跑授权。接下来仅原失败91项精确 fullName（包含 Failed/Failed:Error/Failed(Parent)，不含跳过或原通过项）。首次部分作业 `993c875aecf1454ea24dd735886b3528` 未进入原生 TestRunner（native jobs=0、completed=0），取消前轮后服务的异步锁未释放；清理孤儿任务后通过显式脚本编译/域重载恢复，不改插件。编译完成 `1796753209492`、域重载 `1796753213846`、idle、Console 0 错误。正式失败项复测作业 `51c3bdc82e5f499a9bc47fe0cafdbacc`，已确认发现恰好91项，不再启动全量。因此完整包内全绿验收留为未执行项，不能用本轮部分通过替代。

## Skill 回滚实际原因及修复

91项作业完成91项，仅报告 Skill `IndependentUpdate_FailureRollsBackEveryTarget(0)` 一项失败，其他90项未报告失败。MCP 在域重载后保留了 completed/失败事件，但 result 为 null，原始证据 `failed-only-1.json`；不编造该作业原生 summary 或单项通过明细。单独诊断 `ae8429d293c842cf872c42e0f61ebe54` 曾通过，不能据此消除时序问题。

增强断言以明确要求回滚完成后的异常仍为 `injected`，失败时递归记录 AggregateException、HResult 和 IO 源/目标并保留自有夹具。临时 Repeat(5) 诊断在 `2a5cfd3882364ceaa8ec75d868d6bfe0` 和 `856d39a4e3f5499daa5e221c0c04de68` 捕获失败：备份目录恢复的同卷 Directory.Move 返回 Windows 0x80070005（Access denied）。保留现场完整复制到任务证据后，用同一 EmberTemplateFileSystem.Directory.Move 重试原具名夹具，成功，5个文件逐字节一致；未改变权限，也未启动任何消费 Unity 项目。不能断言具体外部锁持有者或归因于杀毒软件。

`EmberTemplateTransaction.RestoreBackup` 仅 Windows 目录恢复捕获 5/32/33 错误，最多再试两次（25ms/75ms）。备份先捕获完整物理树，每次移动前核对原字节/目录及空目标；发现源变化、目标占位或其他错误立即停止，不删除占位、不复制代替移动、不改 ACL。耗尽仍保留备份并上报原恢复失败链。正常提交/备份动作不增加重试。原并发拒绝前移修复保留。

新增7项定向测试验证三种短暂错误、目录身份/原字节保留、备份变化、目标占位、永久失败耗尽和其他错误不重试。临时 Repeat 已移除；保留更强异常断言和失败夹具诊断。诊断批 `c7b79eb60cd84ff09dd542f0acce2454`：9/9通过（其中原 Skill fault0 连续5次通过）。最后微调仅移动操作进入重试捕获，恢复后的字节验证不误进入移动重试。

最终主动编译：完成 `1796754339938`、域重载 `1796754345339`；Core Editor MVID `e3f46679-3aea-44b2-b4db-c3ed09193330`、UI Tests MVID `b8f1ea96-c1f8-4516-b407-7a493bc1e9ba`，idle、Console 0 错误。最终作业 `e5dfb58e82fd4941af69400bab726f4c`：9项全部通过、0失败/跳过，13.109秒，包含原 Skill fault0、原 nested 失败项及新增7项保护回归。原始结果为 `final-related.json`，编译证据为 `final-compile-state.json`、`final-compile-mvid.json`。

## 最终保护核对与交付边界

已恢复测试追加调试项导致的 EmberDebugConfig 原字节；只将验证为空的测试新建 Build Profiles 目录及 meta 移入本任务备份。普通 AssetDatabase.Refresh/具名调试配置导入后，14392个备份文件 SHA-256 全部一致，目录清单无新增/缺失，包含全部源字体、原开发 Assets、ProjectSettings 和 .agents。证据 `compare-latest.json`。原 FrameworkScene 恢复为唯一活动场景且 clean，Unity idle，最终 Console 0错误。

首轮旧GUI夹具另外覆盖过四张历史截图（UTC写入时刻17:25:54，位于首轮相关回归期间）；最终独立LFS核对发现并留存生成图，从本地原始LFS对象核SHA后恢复，未覆盖原先美术删除项。最终892项LFS核对结果另见 `all-lfs-verification.json`。源码差异检查通过；没有暂存、提交、升包版本或发布。

本轮失败修复和针对性自检完成。按用户新范围不再全量重测，不能称全部包内EditMode已通过；消费端验证仍交消费端，原任务未覆盖的其他模板字体实际迁移仍保留。包仍未发布0.30.0，建议统一候选0.30.1；版本、CHANGELOG、最终合并和发布检查交统一收尾对话。本轮不改变原字体补丁和模板正式维护证据，不将夹具保存进模板。
