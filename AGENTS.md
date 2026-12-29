# Ember 仓库代理规则

## AI 分阶段工作流

任何情况下，AI 都不得创建隔离工程。即使用户明确授权，也不得自行或委托其他对话、子智能体、脚本或工具新建或复制隔离工程，包括用于开发、测试或验收的临时工程。

调用 `ember-dev-workflow` 时遵循[公共工作流规范](Packages/com.ember/Documentation~/maintenance/ai-workflow.md)。新任务仅自动分级，禁止提供执行模式或 A/B 选项。小型由当前对话直接完成，中型由一个主对话经授权调度子智能体，大型由总对话确认需求并拆给多个中小任务对话。跨项目沿用任务主责工程的同一份工作流。验收地点独立安排，待消费端验收时保留任务及证据。普通小修复可直接处理。

## 日志编写

新增或修改运行时、编辑器日志时，按[日志编写规范](Packages/com.ember/Documentation~/maintenance/coding-conventions.md#日志编写规范)选择 `EmberDebug` 接口。评审时核对标签来源、分类、关键上下文和重复输出。

## 项目测试与 Unity MCP（强制）

理解简化用语时先读[通用术语字典](Packages/com.ember/Documentation~/maintenance/glossary.md)，再按真实活动模板读取 `Assets/Game/Documentation/<template-id>/glossary.md`（若存在）。代码修改完成后必须主动通过 Unity MCP 请求重编译并确认本轮编译/域重载完成；详情见下方公共规则。

需要测试或进行 Unity 验证前，完整阅读 [项目测试与 Unity 编译验证规范](Packages/com.ember/Documentation~/maintenance/unity-validation.md)。该公共规则适用于所有模板：默认只运行新增或相关部分用例，全量重测或预计耗时较长须获用户明确授权；MCP 断连时先检查待编译改动并尝试触发编译，无法送达则立即提示用户手动触发编译，不盲目重复结果不明的请求；随后每隔 30 秒重试，最多 10 次，全部失败后停止并请用户确认 MCP 状态。

## UnityFarm 改动分流（强制）

在处理从 UnityFarm 发现、验证或提出的任何改动前，必须先完整阅读
[`Packages/com.ember/Documentation~/maintenance/unityfarm-change-routing.md`](Packages/com.ember/Documentation~/maintenance/unityfarm-change-routing.md)。

必须先把改动判定为“仅 UnityFarm 项目”“框架升级”“模板升级”或“框架 + 模板升级”，再开始落盘。
不得直接修改 UnityFarm 的 PackageCache，也不得把 UnityFarm 的产品业务误收进通用框架或模板。

其余架构、编码、模板保存和 Unity 验证约束见 [`CLAUDE.md`](CLAUDE.md)。
