# 20261212-solution-design-subagent-protocol：完整模式改为隔离子智能体并改名 ember-dev-workflow

- 完成日期：2026-12-12（Asia/Shanghai）
- 仓库基线：`ember-unity-framework` `main` @ `bb5ef9edb`；Unity 6000.5.4f1；`Packages/com.ember` 0.32.1
- 任务性质：公共工作流协议、技能改名、规则同步文案与 bundle/CHANGELOG 准备，不启动业务任务的完整/简化模式选择
- 执行方式：当前对话实施；同一对话自检，不冒充独立验收
- 当前状态：协议改造、C# 规则文案、技能改名与 bundle/CHANGELOG 准备完成并验证；已提交 `91c24dfaf`、`40823efe3`、`b2865eba2`、`56d393f48`、`ed12159d8`。**停留在发布前夕**：未升版本、未写发布声明、未打 tag、未推送
- 正式记录：本文件；实施记录：[ai-workflow-delivery.md](../../dev/ai-workflow-delivery.md)

## 1. 目标与背景

`ember-solution-design` 的完整模式仍按 `create_thread` / `wait_threads` / `read_thread` / `threadId` / `hostId` / `cursor` 描述“多对话”调度，而当前客户端只提供子智能体能力。20261210 任务因此直接降级为简化模式，20261212 的完整模式任务实际由隔离子代理跑完（[README.md#L6](../20261212-terrain-sprite-lifecycle/README.md#L6)、[#L81](../20261212-terrain-sprite-lifecycle/README.md#L81)）。

用户确认：完整模式改为**主对话在当前会话调度隔离子智能体分阶段**；5 项决策按推荐执行（术语“阶段子智能体”；保留完整/简化模式名、去掉多对话/单对话；兜底顺序 子智能体→新对话→手动；记录强制写子智能体名称/ID；C# 规则同步文案放第 2 批）。随后用户确认把技能 id 从 `ember-solution-design` 改为 `ember-dev-workflow`（显示名仍“Ember AI 开发工作流”），接受消费端需手动删除旧目录。

## 2. 改动清单

| 文件 | 改动 |
| --- | --- |
| [.agents/skills/ember-dev-workflow/SKILL.md](../../../.agents/skills/ember-dev-workflow/SKILL.md) | 目录与 frontmatter 改名；description、模式表、授权语句、调度小节改写；新增串行与可观测性约束、兜底顺序 |
| [agents/openai.yaml](../../../.agents/skills/ember-dev-workflow/agents/openai.yaml) | 默认提示与 short_description 同步新名 |
| [.agents/skills/catalog.json](../../../.agents/skills/catalog.json) | id 改 `ember-dev-workflow`，description 同步；`minimumFrameworkVersion` 未动 |
| [ai-workflow.md](../../../Packages/com.ember/Documentation~/maintenance/ai-workflow.md) | 模式表、授权、调度与恢复 5 条、恢复/兜底、隔离层级、记录与 prompts 说明、验收独立性表述、入口技能名 |
| [ai-handoff-template.md](../../../Packages/com.ember/Documentation~/maintenance/ai-handoff-template.md) | 执行模式、调度小节标题、身份/授权/派发字段、阶段表列（子智能体名称/ID）、恢复说明、任务文本与验收性质 |
| [glossary.md](../../../Packages/com.ember/Documentation~/maintenance/glossary.md) | 完整/简化模式释义、新增“阶段子智能体”条目、消费端验收、入口技能名 |
| [ai-skills.md](../../../Packages/com.ember/Documentation~/maintenance/ai-skills.md) | 当前协议描述（含改名）、0.26.0 旧描述仅作历史 |
| [template-ai-skills.md](../../../Packages/com.ember/Documentation~/maintenance/template-ai-skills.md) | 分发描述与技能名同步 |
| [AGENTS.md](../../../AGENTS.md) / [CLAUDE.md](../../../CLAUDE.md) | 入口规则与技能名同步 |
| [EmberProjectRulesSync.cs](../../../Packages/com.ember/UPMManager/Editor/EmberProjectRulesSync.cs) | 内嵌规则文案改为隔离子智能体协议与新技能名 |
| [CHANGELOG.md](../../../Packages/com.ember/CHANGELOG.md) | `[Unreleased]` 记录协议变更、改名与旧 id 弃用；版本号未改 |
| [AISkills~](../../../Packages/com.ember/AISkills~/) | 由 `build-ai-skill-bundle.ps1` 从 `56d393f48` 重建（14 技能 / 38 文件）；生成物，不手改 |
| [ai-workflow-delivery.md](../../dev/ai-workflow-delivery.md) · [documentation-maintenance.md](../../dev/documentation-maintenance.md) · [skills-reference.md](../../dev/skills-reference.md) | 接入记录新增章节；技能路径与简介同步 |
| 本记录 | 新增正式任务记录 |

## 3. 验收标准与结果

| ID | 验收标准 | 结果 | 依据 |
| --- | --- | --- | --- |
| AC01 | 完整模式主路径为“当前会话派生阶段子智能体”，覆盖派发、等待、返工、恢复 | 通过 | SKILL.md L19/L35-L42；ai-workflow.md L33-L37 |
| AC02 | 授权语义改为“选择完整模式即授权在当前会话派生及发送任务消息”，保留“只调用技能不授权” | 通过 | SKILL.md L22；ai-workflow.md L16 |
| AC03 | 新增串行/单写者/同基线不并行验收约束 | 通过 | SKILL.md L40；ai-workflow.md L43 |
| AC04 | 兜底顺序 子智能体 → 新对话/线程 → 手动任务文本，不降级为简化模式 | 通过 | SKILL.md L42；ai-workflow.md L41 |
| AC05 | 交接模板字段改为阶段/子智能体名称/ID/轮次/修订/结果/下一步，去除 threadId、hostId、cursor | 通过 | ai-handoff-template.md L24-L34 |
| AC06 | 元数据与入口文案一致（catalog、openai.yaml、AGENTS、CLAUDE、glossary、ai-skills、template-ai-skills） | 通过 | 提交 `91c24dfaf`、`56d393f48` |
| AC07 | 改动范围内无旧机制残留词（历史记录除外） | 通过 | 见第 4 节 |
| AC08 | `AISkills~` 仅由脚本重建、不手改；`minimumFrameworkVersion` 与包版本未动 | 通过 | bundle `sourceCommit=56d393f48`；`package.json` 仍 0.32.1 |
| AC09 | 技能头、catalog、链接、diff 检查通过 | 通过（1 项既有坏链） | 见第 4 节 |
| AC10 | C# 内嵌规则文案同步，并通过 Unity 编译/域重载与相关 EditMode 用例 | 通过 | 第 4 节两轮编译与测试记录 |
| AC11 | bundle 与 CHANGELOG 达到可发布状态 | 通过 | `-Check` 通过；`[Unreleased]` 已写；工作区仅剩两处无关 prefab 改动 |
| AC12 | 改名后目录、frontmatter、catalog、安装提示、全部现行文案一致；旧 id 无现行引用 | 通过 | 见第 4 节改名核对 |

## 4. 本轮验证

- `python scripts/check-skill-headers.py`：Checked 70 skill headers; 0 errors（改名后目录名与 `name` 一致）。
- `catalog.json`：schemaVersion 1、14 项、ID 唯一；`ember-dev-workflow` 存在、`ember-solution-design` 不再出现；会话技能目录已刷新为新 id。
- 改名核对：`git grep ember-solution-design` 仅剩历史内容——`CHANGELOG` 的两个改名说明、`ai-skills.md` 0.13.1 历史目录表、`ai-workflow`/`template-ai-skills` 的“原 id”说明、`docs/dev/ai-workflow-delivery.md` 历史章节、历史任务记录与 evidence、`Dependencies~/release-*.json`。
- 本地链接检查：改动文件 69 条本地链接，缺失 1 条为**既有**问题（`docs/dev/ai-workflow-delivery.md` → `evidence/ai-workflow/rules-sync-tests.json`，历史未入库），未扩范围修复。
- `git diff --check`：通过。
- Unity 编译（两轮）：MCP 实例 `ember-unity-framework@dfae45d36eab59e6`，`refresh_unity`（`scope=scripts`、`compile=request`）。
  - 协议文案轮：编译 `1797086012917`→`1797090089671`、域重载 `1797086048338`→`1797090100734`。
  - 改名轮：编译完成 `1797091620883`、域重载完成 `1797091627682`，`ready_for_tools=true`；Console error 0 条（有 1 条 MCP 自身 WebSocket transport warning，与代码无关）。
  - 期间发现编辑工具写回时去掉该文件 UTF-8 BOM（仓库 5108/5110 个 .cs 带 BOM），两次均已补回；最终 C# diff 为单行替换。
- 相关测试：`Ember.UPMManager.Editor.Tests.EmberProjectRulesSyncEditTests` EditMode 20 passed / 0 failed / 0 skipped（改名后 job `86a75b79f91541d2869791cd0c5a08ca`，0.76 秒；协议轮 job `48907480df1941bf8ff56f327da005a5` 同为 20/20）。
- bundle：`scripts/build-ai-skill-bundle.ps1` 生成 14 技能 / 38 文件，`sourceCommit=56d393f4892452d566a77c7de73474b2a4caa420`；`-Check` 输出 `Verified 14 bundled framework skills, 38 files.`；bundle 内目录已改名为 `ember-dev-workflow`。
- 未做：全量测试、PlayMode、真实完整模式端到端派发验收。

## 5. 未完成与后续

1. **发布（用户另行执行）**：选择版本号 → 更新 `package.json` 与发布声明 → 把 `[Unreleased]` 改为该版本标题 → 打 tag → 推送；发布前另一项工作由另一对话使用本次新流程执行。
2. 消费项目升级后需显式安装 `ember-dev-workflow` 并**手动删除旧的 `ember-solution-design` 目录**（安装器不清理不在 catalog 中的目录），发布说明应写明。
3. 真实完整模式的端到端派发验收留给后续实际任务。

## 6. 授权边界

- 已授权：协议与改名文案、C# 规则同步文案、提交（5 个）、bundle 重建与 `-Check`、Unity 编译与相关测试、文档记录。
- 未授权且未执行：版本号提升、发布声明、打 tag、推送、升级消费项目、全量测试。
- 保留：工作区既有两处 `EUISoftGlass*` prefab 改动未触碰。
