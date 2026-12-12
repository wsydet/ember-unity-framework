# 20261212-solution-design-subagent-protocol：完整模式改为隔离子智能体

- 完成日期：2026-12-12（Asia/Shanghai）
- 仓库基线：`ember-unity-framework` `main` @ `bb5ef9edb`；Unity 6000.5.4f1；`Packages/com.ember` 0.32.1
- 任务性质：公共工作流协议、技能文案与规则同步文案维护，不启动业务任务的完整/简化模式选择
- 执行方式：当前对话实施；同一对话自检，不冒充独立验收
- 当前状态：第 1、2 批完成并验证；**停留在发布前夕**——未提交、未打 tag、未重建 bundle
- 正式记录：本文件；实施记录：[ai-workflow-delivery.md](../../dev/ai-workflow-delivery.md)

## 1. 目标与背景

`ember-solution-design` 的完整模式仍按 `create_thread` / `wait_threads` / `read_thread` / `threadId` / `hostId` / `cursor` 描述“多对话”调度，而当前客户端只提供子智能体能力。20261210 任务因此直接降级为简化模式，20261212 的完整模式任务实际由隔离子代理跑完（[README.md#L6](../20261212-terrain-sprite-lifecycle/README.md#L6)、[#L81](../20261212-terrain-sprite-lifecycle/README.md#L81)）。

用户确认：完整模式改为**主对话在当前会话调度隔离子智能体分阶段**；5 项决策按推荐执行（术语“阶段子智能体”；保留完整/简化模式名、去掉多对话/单对话；兜底顺序 子智能体→新对话→手动；记录强制写子智能体名称/ID；C# 规则同步文案放第 2 批）。

## 2. 改动清单

| 文件 | 改动 |
| --- | --- |
| [.agents/skills/ember-solution-design/SKILL.md](../../../.agents/skills/ember-solution-design/SKILL.md) | description、模式表、授权语句、完整模式调度小节整体改写；新增串行与可观测性约束、兜底顺序 |
| [agents/openai.yaml](../../../.agents/skills/ember-solution-design/agents/openai.yaml) | short_description 同步 |
| [.agents/skills/catalog.json](../../../.agents/skills/catalog.json) | `ember-solution-design` description 同步；`minimumFrameworkVersion` 未动 |
| [ai-workflow.md](../../../Packages/com.ember/Documentation~/maintenance/ai-workflow.md) | 模式表、授权、调度与恢复 5 条、恢复/兜底、隔离层级、记录与 prompts 说明、验收独立性表述 |
| [ai-handoff-template.md](../../../Packages/com.ember/Documentation~/maintenance/ai-handoff-template.md) | 执行模式、调度小节标题、身份/授权/派发字段、阶段表列（子智能体名称/ID）、恢复说明、任务文本与验收性质 |
| [glossary.md](../../../Packages/com.ember/Documentation~/maintenance/glossary.md) | 完整/简化模式释义、新增“阶段子智能体、隔离子智能体”条目、消费端验收 |
| [ai-skills.md](../../../Packages/com.ember/Documentation~/maintenance/ai-skills.md) | 当前协议描述 + “0.26.0 创建阶段对话仅作历史” |
| [template-ai-skills.md](../../../Packages/com.ember/Documentation~/maintenance/template-ai-skills.md) | 分发描述同步 |
| [AGENTS.md](../../../AGENTS.md) / [CLAUDE.md](../../../CLAUDE.md) | 入口规则同步 |
| [EmberProjectRulesSync.cs](../../../Packages/com.ember/UPMManager/Editor/EmberProjectRulesSync.cs) | L44 同步到消费项目的内嵌规则文案改为“完整模式（主对话调度隔离子智能体分阶段）/简化模式（当前对话完成）”，派发/收取/返工表述同步 |
| [ai-workflow-delivery.md](../../dev/ai-workflow-delivery.md) | 新增 2026-12-12 章节，旧章节保留为历史 |
| 本记录 | 新增正式任务记录 |

## 3. 验收标准与结果

| ID | 验收标准 | 结果 | 依据 |
| --- | --- | --- | --- |
| AC01 | 完整模式主路径为“当前会话派生阶段子智能体”，覆盖派发、等待、返工、恢复 | 通过 | SKILL.md L19/L35-L42；ai-workflow.md L33-L37 |
| AC02 | 授权语义改为“选择完整模式即授权在当前会话派生及发送任务消息”，保留“只调用技能不授权” | 通过 | SKILL.md L22；ai-workflow.md L16 |
| AC03 | 新增串行/单写者/同基线不并行验收约束 | 通过 | SKILL.md L40；ai-workflow.md L43 |
| AC04 | 兜底顺序 子智能体 → 新对话/线程 → 手动任务文本，不降级为简化模式 | 通过 | SKILL.md L42；ai-workflow.md L41 |
| AC05 | 交接模板字段改为阶段/子智能体名称/ID/轮次/修订/结果/下一步，去除 threadId、hostId、cursor | 通过 | ai-handoff-template.md L24-L34 |
| AC06 | 元数据与入口文案一致（catalog、openai.yaml、AGENTS、CLAUDE、glossary、ai-skills、template-ai-skills） | 通过 | 上述文件 diff |
| AC07 | 改动范围内无旧机制残留词（历史记录与待重建 bundle 除外） | 通过 | 见第 4 节 |
| AC08 | 不手改 `AISkills~`、不升 `minimumFrameworkVersion`、不改历史任务记录 | 通过 | `git status` 无 `AISkills~` 改动；catalog 版本未动 |
| AC09 | 技能头、catalog、链接、diff 检查通过 | 通过（1 项既有坏链） | 见第 4 节 |
| AC10 | C# 内嵌规则文案同步，并通过 Unity 编译/域重载与相关 EditMode 用例 | 通过 | 第 4 节编译与测试记录 |

## 4. 本轮验证

- `python scripts/check-skill-headers.py`：Checked 70 skill headers; 0 errors。
- `catalog.json`：schemaVersion 1、14 项、ID 唯一、description/displayName 非空；会话技能目录已刷新为新描述。
- 本地链接检查：改动文件 69 条本地链接，缺失 1 条为**既有**问题（`docs/dev/ai-workflow-delivery.md` → `evidence/ai-workflow/rules-sync-tests.json`，`bb5ef9edb` 及历史均未入库），未扩范围修复。
- `git diff --check`：通过。
- 旧词扫描：`git grep -E "多对话|单对话|创建阶段对话"` 仅命中 `AISkills~` 生成物（待第 3 批重建）、`CHANGELOG.md` 与 `docs/dev/release-0.26.0.md` 历史发布记录、`ai-skills.md` 的历史说明段。
- Unity 编译（第 2 批）：MCP 实例 `ember-unity-framework@dfae45d36eab59e6`，`refresh_unity`（`scope=scripts`、`compile=request`）共两轮。首轮（改文案后）：编译 `1797086012917`→`1797090089671`、域重载 `1797086048338`→`1797090100734`。随后发现编辑工具写回时丢失该文件原有 UTF-8 BOM（仓库 5108/5110 个 .cs 带 BOM），补回后第二轮：编译完成 `1797090663912`、域重载完成 `1797090673046`，`ready_for_tools=true`，无编译/域重载挂起，`read_console` error/warning 0 条；最终 diff 为 1 行替换。
- 相关测试：`Ember.UPMManager.Editor.Tests.EmberProjectRulesSyncEditTests` EditMode 20 passed / 0 failed / 0 skipped，约 0.80 秒（补回 BOM 后 job `48907480df1941bf8ff56f327da005a5`；首轮 job `647df99d61b94e97b67606922c964b7d` 同为 20/20）。首次以短类名过滤匹配到 0 个用例，改用完整类名后执行。
- 未做：全量测试、PlayMode、真实完整模式端到端派发验收。

## 5. 未完成与后续批次

1. **第 3 批（发布前夕，未执行）**：技能源提交 → `scripts/build-ai-skill-bundle.ps1` 重建 `Packages/com.ember/AISkills~`（当前仍为旧文案）→ `-Check` → 版本/CHANGELOG/发布声明 → 打 tag。用户计划先做另一项工作后再合并发布；该工作将由另一对话使用本次新流程执行。
2. 发布时在 CHANGELOG 记录本次协议变更（当前未改 CHANGELOG，避免与发布准备冲突）。
3. 消费项目需在发布后升级并显式更新技能，才可见新描述。
4. 真实完整模式端到端派发验收留给后续实际任务。

## 6. 授权边界

- 已授权：两批文案改动（含 C# 规则同步文案）、Unity 编译与相关测试、检查与记录。
- 未授权且未执行：提交、发布/打 tag、bundle 重建、升级消费项目、全量测试。
- 保留：工作区既有两处 `EUISoftGlass*` prefab 改动未触碰。
