# 20261214-log-icons 独立验收 r1

2026-12-14 上海，/root/acceptance。按需求 r1 和主对话确认的最终顺序验收。main b36f3fe8，Unity 6000.5.4f1，embedded com.ember 0.33.0，visual-novel 0.23.11。核对工作树与 evidence/changed.txt 的 66 项，64 项与 before 备份有差异，另新增测试和 meta。限定路径 git diff --check 通过。本轮复核已有 Unity MCP 行为证据，未重复触发测试。

| 项目 | 结果 | 核查依据 |
| --- | --- | --- |
| AC01 | 通过 | 逐项比对 EmberLogPresets、FormatMsg、配置默认值及 console-style.png。13 个符号完整，顺序为符号 [标签] 正文，符号与正文同色，标签独立，位置灰色。闪电与警告使用文本选择符。Categories_KeepTagCallerAndContext 验证关闭时无前缀空格。 |
| AC02 | 通过 | 对照原入口及 Write，核查过滤、错误例外、上下文和调用位置。检查 GameLauncher、GameplayState、InitState、TimeManager 等分类及剩余普通诊断。Filters_KeepErrorsAndOriginalException 验证父子过滤和原异常堆栈，FileFormat_IsPlain 验证文件格式。templates.txt 记录八个快照的候选调用，未纳入本次迁移。 |
| AC03 | 通过 | 编码规范与 API 速查包含分类表和调用示例。unity.json 的 s2 显示编译完成后发生域重载，编辑器空闲，finalmvid 为 2188a07b-e54c-4aac-a9cc-067e9a504fb4。finalresult 中三个 EditMode 用例均通过。lastcon 仅两条 FSM 测试 UAC1001 警告。 |

复核时可在 Unity EditMode 筛选 Ember.Basic.Editor.Tests.EmberDebugTests，再按 unity.json 的 finaloff 使用真实 FormatMsg 和 CN EntryInfo 样式离屏绘制。证据范围限 Windows Editor。未人工点击 IDE 跳转、实测文件后台写入、跨平台字体、全量测试或消费端。无阻断，无返工项。未保存模板、升版或发布。
