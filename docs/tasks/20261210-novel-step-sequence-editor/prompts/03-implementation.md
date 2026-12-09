# 实施对话启动文本：20261210-novel-step-sequence-editor

> **状态说明（2026-12-10）**：本提示词已于当日执行完毕。用户随后提出界面改版（内嵌到小说流程、去掉持续刷新、轨道收成四列），有效需求与方案以 [requirements.md](../requirements.md) 修订 2、[design.md](../design.md) 修订 2 为准；本文件仅作历史记录，不再作为实施指令。

接续任务 `20261210-novel-step-sequence-editor`（小说节点序列视图与按句起播），本对话负责**实施**。

## 开始前核对

1. 读取项目 `AGENTS.md` / `CLAUDE.md`、实际 Ember 包内的 `Documentation~/maintenance/ai-workflow.md`、`unity-validation.md`，以及本任务目录：
   - `docs/tasks/20261210-novel-step-sequence-editor/handoff.md`
   - `docs/tasks/20261210-novel-step-sequence-editor/requirements.md`
   - `docs/tasks/20261210-novel-step-sequence-editor/design.md`
2. 核对当前工作区、Git 状态和活动模板身份。当前基线应为：
   - 项目：`G:\d.UnityProject\ember-unity-framework`
   - 活动模板：`visual-novel 0.23.5`，contentHash `9c71780e44e179d59d547c8c558e79f9`
   - 框架：`com.ember 0.30.0` 未发布候选
   - Unity：`6000.5.4f1`
3. 保留工作区已有的大量前序任务改动，不得用 `git checkout`、模板重新加载或清理脚本覆盖。
4. 只改活动 `Assets` 和必要的 `Packages/com.ember` 编辑器代码；**不要**直接修改 `Packages/com.ember/Templates~`、`ParentSnapshot~`、模板 metadata/hash。

## 本轮目标

按 `design.md` §8 的顺序实现 AC01–AC10：

1. 新建 `NarrativeStepSequenceWindow`：可从 `NarrativeGraphWindow` 选中/双击节点进入；左侧排序步骤与缩略图，中间轨道列，右侧复用原单步骤参数编辑。视觉必须参考 `NarrativeGraphWindow` + `NarrativeGraph.uss` 的 Unity GraphView 深色编辑器风格（AC11），不采用游戏内小说皮肤。
2. 抽出 `NarrativeContentGUI` 的单步骤编辑入口；不复制字段表，不改变现有列表入口行为。
3. 实现 `NarrativeStepTrackModel`：覆盖全部 `NovelCommandKind` 的轨道映射；未知类型进“其他”；顺序与 `_commands` 一致。
4. 实现静态逐步预览：正式 Reader Prefab + `PreviewRenderUtility`；累积背景/立绘/角色动作/镜头/遮罩等结束态；音频/逻辑/粒子用轨道徽标；不启动 `NovelSession`、不播放音频、不执行自定义步骤。
5. 左侧缩略图支持双击放大预览；放大预览 Esc/关闭返回，不启动播放、不写资产。
6. 详情面板增加“从这里开始播放”；只调用现有 `NovelNodePlaybackWindow`，不内嵌第二套播放器。
7. 给 `NovelNodePlaybackWindow` 增加可选 `startCommandId`（或等价起点参数），在预览专用路径实现“静默快进到所选步骤”；不改正式 `NarrativeRunner` 默认起点。
8. 起点为 `Say` 停在该句；非 `Say` 从该步继续。前置含 `CustomStep`/随机/条件等不可确定语义时，显示明确提示并回退到节点起点或最近可停留点，不能静默伪造。

## 关键约束

- 不新增剧情 SO 字段，不修改存档 Schema、语义指纹、正式运行期默认行为。
- 拖动/重排只改 `_commands` 顺序，保留 `CommandId`、`LineId`、`StepGroupId`、二级步骤分组。
- 只读资产、Play Mode 和模板不匹配时遵守现有 `NarrativeGraphModel.CanEdit` / `NarrativeEditorAvailability` 门禁。
- 缩略图只做静态完成态，不承诺动画中间帧；无法渲染时显示上一帧 + 明确徽标，不留空白假象。
- 性能：只渲染可见/相邻步骤，缓存，120ms 防抖；不要每帧重建正式阅读页。
- 不修改 `Templates~`；不保存/Bump 模板；不提交 Git；不发布；不跑全量测试。

## 验证要求

- 代码修改后通过 Unity MCP `refresh_unity(scope=scripts, compile=request)` 主动请求编译；按 `unity-validation.md` 等待 30 秒、最多 10 次重连，确认本轮编译/域重载完成、新程序集 MVID、Console error 0。
- 定向测试至少覆盖：
  - 全部 `NovelCommandKind` 轨道映射和未知类型保留；
  - 序列顺序、选中、详情编辑、Undo/Redo、稳定 ID；
  - 缩略图缓存失效和双击放大不启动播放；
  - `startCommandId` 的 Say/非 Say 行为、前置上下文、不可确定语义提示；
  - 现有 `NovelFlowEditorTests`、`NarrativeGraphTests`、`NarrativeStoryEditorTests`、`NovelNodePlaybackTests` 的直接相关用例。
- 手工检查：打开序列、切步骤、双击放大、修改参数、从 Say/背景步起播、含自定义步骤的警告。
- 记录实际测试范围，不把部分通过描述成全量通过；未跑全量需明确。

## 交付

- 写入 `docs/tasks/20261210-novel-step-sequence-editor/implementation.md`：实际改动、文件索引、方案偏差、逐项 AC 结果、编译/测试证据、未完成项。
- 更新 `handoff.md` 的当前状态、实施结果、验证证据和下一步；不要自行创建验收对话或宣称验收通过。
- 返回：任务 ID、阶段、实际改动文件、编译/MVID、测试作业与结果、手工验证范围、未完成项、模板保存/Bump/提交/发布仍未授权的状态。
