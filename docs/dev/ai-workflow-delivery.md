# AI 分阶段工作流接入记录

当前请调用 `ember-dev-workflow`，以[公共工作流规范](../../Packages/com.ember/Documentation~/maintenance/ai-workflow.md)为准。下文旧标识仅用于追溯改名及历史验证。

初始接入日期：2026-11-11（Asia/Shanghai）；双模式更新：2026-11-17；隔离子智能体协议：2026-12-12。范围为框架公共规范、交接模板、原方案评估 Skill 改造及公共规则同步。本记录为实施自检，不冒充另一对话的独立验收。下文原接入结果和证据保留其日期及范围，当前工作方式以本次更新及公共规范为准；未提交、未生成新 bundle、未发布或升级消费项目。

## 2026-12-12：完整模式改为隔离子智能体

当前客户端（DSH）只提供子智能体能力（`subagent`、`send_message`、`wait_agent`），没有 `create_thread`、`wait_threads`、`read_thread`；原协议要求自动创建阶段对话，实际只能降级为手动提示词交接（参见 `docs/tasks/20261210-flat-font-template-migration`）。用户确认完整模式改为在当前会话内派生阶段子智能体，5 项决策全部按推荐执行：术语“阶段子智能体”；保留“完整/简化”模式名并去掉“多对话/单对话”；兜底顺序为子智能体→新对话→手动；记录强制写子智能体名称/ID；本批只改 Markdown 与元数据，C# 规则同步文案放第 2 批。

| 要求 | 实现及边界 |
| --- | --- |
| 主路径 | 完整模式＝主对话调度隔离子智能体分阶段；新上下文、只回交结果，不用继承本对话的 fork 代替隔离 |
| 授权 | 选择完整模式即授权在当前会话派生阶段子智能体及发送任务消息；只调用技能不构成授权 |
| 等待与返工 | 完成通知 + 有界等待；超时≠失败、不轮询；返工用消息发回原子智能体 |
| 新增约束 | 子智能体共享工作区、Git 和 Unity 工程：编译、测试、场景、资产、共享记录串行；同一基线不并行实施与验收 |
| 可观测性 | 读不到中间过程，必须回交文件索引与证据，主对话用消息追问 |
| 兜底 | 子智能体 → 新对话/线程 → 手动任务文本；不降级为简化模式 |
| 记录 | 阶段 / 子智能体名称/ID / 轮次 / 输入修订 / 结果 / 下一步；删除 threadId、hostId、cursor |
| 分发 | 技能源与 catalog 描述已改；`AISkills~` 已由脚本从 `91c24dfaf` 重建并通过 `-Check`；消费项目需发布并更新技能 |
| 改名 | 用户确认把技能 id 由 `ember-solution-design` 改为 `ember-dev-workflow`（显示名仍为“Ember AI 开发工作流”）；目录、catalog、安装入口与全部现行文案同步，旧 id 弃用；消费项目更新技能后需手动删除旧目录，安装器不清理不在 catalog 中的目录 |

本轮改动：`SKILL.md`、`agents/openai.yaml`、`.agents/skills/catalog.json`、`ai-workflow.md`、`ai-handoff-template.md`、`glossary.md`、`ai-skills.md`、`template-ai-skills.md`、`AGENTS.md`、`CLAUDE.md`、`EmberProjectRulesSync.cs`（第 2 批内嵌规则文案）、`CHANGELOG.md`（`[Unreleased]` 条目）、`AISkills~`（由脚本从 `56d393f48` 重建）、`documentation-maintenance.md`、`skills-reference.md`、本记录。

未改：历史任务记录、`minimumFrameworkVersion`、包版本与发布声明。已提交 `91c24dfaf`（协议）、`40823efe3`（首个 bundle）、`b2865eba2`（记录）、`56d393f48`（改名）、`ed12159d8`（改名后 bundle）；当前停留在发布前夕：未升版本、未打 tag、未推送。

验证：`scripts/check-skill-headers.py` 70 项 0 错误（改名后目录名与 `name` 一致）；catalog schema v1、14 项 ID 唯一且 `ember-dev-workflow` 生效；`git grep ember-solution-design` 仅剩历史内容；改动文件本地链接 69 条、仅 1 条既有坏链（`evidence/ai-workflow/rules-sync-tests.json`，`bb5ef9edb` 及历史均未入库）；`git diff --check` 通过。第 2 批经 MCP 实例 `ember-unity-framework@dfae45d36eab59e6` 请求 `refresh_unity`（`scope=scripts`、`compile=request`）：协议文案轮编译 `1797086012917`→`1797090089671`、域重载 `1797086048338`→`1797090100734`；改名轮编译完成 `1797091620883`、域重载完成 `1797091627682`，`ready_for_tools=true`，Console error 0 条（另有 1 条 MCP 自身 WebSocket transport warning，与代码无关）；期间编辑工具两次丢失该 .cs 的 UTF-8 BOM（仓库 5108/5110 个 .cs 带 BOM），均已补回，最终 C# diff 为单行替换。`EmberProjectRulesSyncEditTests` EditMode 20 passed / 0 failed / 0 skipped（改名后 job `86a75b79f91541d2869791cd0c5a08ca`，0.76 秒）。`build-ai-skill-bundle.ps1 -Check` 输出 `Verified 14 bundled framework skills, 38 files.`（`sourceCommit=56d393f48`）。未做全量测试、PlayMode 与真实端到端派发验收，留给后续实际任务。

## 2026-11-17：双模式与主对话调度

用户要求新任务先判断工程量并提供完整/简化选项；完整模式由主对话统一调度各阶段和返工，简化模式在当前对话完成。消费端问题需要框架修复时，验收可回消费项目进行，不强制创建框架侧独立验收对话。

| 要求 | 实现及边界 |
| --- | --- |
| 模式选择 | 先只读评估范围、复杂度和验证成本，推荐后由用户选择；已有指定和接续沿用，无回复不代选 |
| 主对话调度 | 完整选项明确创建及任务内发送授权；主对话顺序创建全新阶段对话、等待结果、核对交付并派发后续或返工；阶段不自行接力 |
| 可恢复 | 交接模板保存 threadId/hostId、派发轮次、有效修订、结果及等待游标，恢复先核对状态，避免重复执行；不承诺关闭应用后的自动唤醒 |
| 简化执行 | 合并阶段和最小记录，保留相关验证，只记自检，无需三份提示词 |
| 消费端验收 | 验收安排独立于模式；可省略框架侧独立验收，但保留框架编译/相关回归和消费端获取修复、复现、AC、证据及反馈交接 |
| 收束条件 | 待消费端验收时不标整体完成、不清理；反馈核对实际基线及覆盖项，失败返工，通过后由主对话归档清理 |
| 一致分发 | 同步 Skill、UI 元数据、catalog、根规则、术语和包内说明，以及消费端规则同步器文案；生成 bundle 保持只读，待授权提交源后正式构建 |

修改前当前文件和完整 Git 状态备份于 `.utmp/skill-workflow-modes-20261117-181815/`。此前 Skill 和公共工作流已有未提交的阶段授权约束，本次按用户新模式调整边界，保留其整体授权、禁止完整模式入口代做下游、独立验收真实性等有效要求；柔光玻璃及其他工作区改动不纳入本次任务。

本轮验证：Skill 校验通过，43 份技能文件头检查 0 错误；9 份范围内 Markdown 本地链接缺失为 0，catalog 仍为 12 项且 ID 唯一；范围内 `git diff --check` 通过，相关锚点及模式/阶段/验收语义已自检。

通过 Unity MCP 显式请求编译，开始/结束 Unix ms 为 `1794910876280` / `1794910882599`，域重载完成为 `1794910892262`；新程序集 MVID 为 `d8d01778-57c7-41d3-a713-3171c1f1a586`，编译前为 `18af4670-80b2-431c-9dd7-e7a77b9af1f2`。反射调用实际加载的 BuildBlock 已读到双模式、主对话调度和待消费端验收文案，editor state ready，Console error 查询为 0。仅运行 `EmberProjectRulesSyncEditTests`，20 passed / 0 failed / 0 skipped，执行约 1.36 秒；见[本轮证据](evidence/ai-workflow/modes-validation-20261117.json)。未运行全量或 PlayMode。

真实多对话自动调度、返工及消费端反馈的端到端使用验收仍待首次实际任务；本轮不创建演示阶段对话，不将静态规则检查或同步器测试当作该行为已验收。维护源尚未提交，不构建或手改生成 bundle；开发仓库重新加载技能后可用，消费项目需后续正式发布并更新包与技能。

## 2026-11-11 原接入：用户需求与实现

用户要求将需求、方案、实施、独立验收拆到不同对话，通过规范传递信息；随后明确复用原 `ember-solution-design` 作为需求入口，集中临时资料和三个后续提示词，完成后回入口收束正式文档并清理临时内容。

最终入口要求：移除原独立方案评估功能，用户只需调用技能并说明需求即可启动，不再要求指定“完整工作流”。接入时沿用旧标识，当前统一调用 `ember-dev-workflow`。当时 catalog 显示名改为“Ember AI 开发工作流”，最低包基线改为 0.25.1，仍须核对实际包内协议文件。普通未调用技能的咨询或小修复不因此自动启动流程。

| ID | 验收标准 | 实现位置与本轮结论 |
| --- | --- | --- |
| AC01 | 所有模板及未部署模板的新项目可发现公共流程 | [公共规范](../../Packages/com.ember/Documentation~/maintenance/ai-workflow.md)、包 README、开发仓库 AGENTS/CLAUDE，以及既有规则同步器入口；消费端临时目录测试通过 |
| AC02 | 复用现有技能，不新增重复入口；调用并说明需求即启动流程 | [原技能源](../../.agents/skills/ember-dev-workflow/SKILL.md)与原 catalog ID；仍为 11 项公共技能，文件头和技能校验通过 |
| AC03 | 入口负责需求，集中临时文档与三个提示词 | 规范与技能要求 `.utmp/ember-workflow/<task-id>/`，需求交接时生成方案、实施、验收提示词；模板提供每阶段职责与前置条件 |
| AC04 | 接手核对真实基线、需求变更与已有授权 | [交接模板](../../Packages/com.ember/Documentation~/maintenance/ai-handoff-template.md)包含身份、需求/AC、授权、实际变化、证据与返工记录；未决事项不转为已确认 |
| AC05 | 独立验收后回入口，归档成功才清理 | 规范与技能规定核对验收后工作区、承接正式资料及证据、标记完成、验证精确路径后清理；失败/待验证时保留任务材料 |
| AC06 | 公共规则同步保留项目自定义内容和包路径变化能力 | 修改原同步器；20 项 EditMode 定向测试通过，含入口创建、编码/内容保护、幂等、包路径变更和正文缺失时不写入口 |
| AC07 | Skill 继续走既有分发，不能假装旧包已更新 | catalog 原条目描述更新；旧包缺少协议时报告缺失，保留需求且不退回旧功能；正式打包仍受 sourceCommit 前置约束，当前待提交后构建 |

## 实际基线与验证

- Unity：6000.5.4f1；MCP 精确目标 `ember-unity-framework@b23e9b768e85ed30`，projectRoot 为本仓库。未在 Windward 运行编译或测试。
- Ember：工作区 package.json 为 0.25.1；本次能力未进入旧 tag。正式编辑身份为 topdown-2d 0.1.1，本次没有切换、保存或 Bump 模板。
- 修改前完整 Git 状态与受影响文件原始备份保存在 `.utmp/ai-workflow/before/`；既有大量业务、模板和发现副本变动均保留，不混入本次交付。
- 本轮通过 MCP 显式 `refresh_unity compile=request`，编译开始/结束时间为 Unix ms `1794368885366` / `1794368894876`，域重载完成为 `1794368902011`。随后 editor state 非编译/非更新；新程序集 MVID 从 `ec3256f4-3771-4c50-ae43-3b950dc6bba8` 变为 `ab42f070-6e0b-45ef-b30c-119c7888ed9d`，反射可读到新 WORKFLOW_PATH，Console error 查询为 0。
- Unity 仅运行 `Ember.UPMManager.Editor.Tests.EmberProjectRulesSyncEditTests`：20 passed / 0 failed / 0 skipped，测试执行约 1.51 秒。完整结果见测试证据（原路径 `evidence/ai-workflow/rules-sync-tests.json`）。没有执行全量测试或 PlayMode。
- `python -X utf8 .../skill-creator/scripts/quick_validate.py .agents/skills/ember-solution-design` 通过；需显式 UTF-8，因为本机默认 GBK。`python scripts/check-skill-headers.py` 检查 41 项头部，0 错误。
- 文档维护脚本 framework 模式严格检查前后均为 67 项既有坏链接，新增问题为 0；本次范围逐项核对本地目标及标题锚点。历史问题未扩张修复范围。
- 本次范围 `git diff --check` 通过。

入口收窄后的本轮验证：Skill 校验通过，41 项文件头检查 0 错误，10 份相关文档本地链接 0 缺失。Unity MCP 再次显式请求编译，开始/结束 Unix ms 为 `1794369543878` / `1794369549220`，域重载完成为 `1794369554928`；程序集 MVID 为 `26e23223-74ae-4285-b216-c9e3ac3e3d80`。反射生成的实际规则区块包含“调用并说明需求即启动流程”，已移除旧模式说明，Console error 为 0。此次仅改技能/文档及同步文案，未重复运行上一批 20 项测试，以上测试证据属于前一批同步器结构改动验证。

## 待交付边界

`scripts/build-ai-skill-bundle.ps1 -Check` 当前按预期拒绝：`Commit generic skill source changes before generating a traceable release bundle.` 现有 [bundle 规则](../../Packages/com.ember/Documentation~/maintenance/template-ai-skills.md#框架随包分发)要求先提交技能源。本轮未擅自提交，也未修改生成 bundle 或伪造 sourceCommit；工作区此前还有模板发现副本删除状态，发布打包前同样需核对该脚本的整个技能源状态检查。

本次修改可在开发仓库重新加载 AI 会话后使用。后续正式交付需按已授权发布范围处理源提交、bundle 构建及 `-Check`，再发布包含本次改动的框架版本。新消费项目首次安装对应包，已有项目通过 UPM Manager 升级并显式更新原 Skill；不需重部署业务模板。

四个真实对话贯穿创建任务、生成三个提示词、返工、归档与临时目录删除尚未做人工端到端验收。现有证据证明规则同步及文件结构接入，不证明模型在所有客户端都会正确执行完整流程；首次实际任务可作为独立使用验收。清理约定不由常驻进程自动执行，也不会在未验收时清除当前任务证据。
