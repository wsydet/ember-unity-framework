# 20261210-novel-step-sequence-editor：小说节点序列视图与按句起播

## 身份、阶段与有效资料

- 记录修订 / 更新日期 / 时区：8 / 2026-12-10 / Asia/Shanghai
- 入口对话定位 / 临时目录所有者：当前入口对话；本任务正式记录在 `docs/tasks/20261210-novel-step-sequence-editor/`，不使用自动调度临时目录
- 执行模式 / 选择来源：完整模式；用户已指定由当前对话实施、另一个对话独立验收
- 验收安排：实施对话已完成编译/域重载/Console/MVID 与定向测试；剩余人工界面签收 + 另一个对话独立验收
- 正式交接和验收记录：本文件、[requirements.md](requirements.md)、[design.md](design.md)、[implementation.md](implementation.md)、[prompts/03-implementation.md](prompts/03-implementation.md)、[prompts/04-acceptance.md](prompts/04-acceptance.md)
- 完整证据包：未建立；编译/测试证据以时间戳、MVID 和测试 job id 记录在 `implementation.md` §6
- 项目 / 当前阶段 / 下一阶段：`ember-unity-framework` / 实施完成（编译 + 定向测试通过，待人工界面签收） / 独立验收
- 本轮目标与范围：把节点整段执行列表改为**内嵌在小说流程窗口**的**竖排节点卡片**序列，保留原有单步骤参数编辑，支持双击缩略图放大，从所选步骤唤起现有节点试播；不改变剧情 SO/存档/正式运行期默认行为
- 当前状态：**已发布 Ember 0.30.1 / visual-novel 0.23.6**（2026-12-10）。步骤序列视图为表格 + 白键/黑键布局，操作块为节点小框，持续操作同列色带；缩略图 74/74 有图、无重建闪烁、21/21 定向用例通过；模板经项目中心 save+bump 封存。人工界面签收与消费端验收仍未做。

## 发布记录（2026-12-10）

| 项目 | 结果 |
| --- | --- |
| 模板保存 | `b3374d87a9754f7bac1266ec34ebf64d`，`completed`，31 个差异落盘 |
| 模板封存 | `09b447598ee144bd8c1102be4396db30`，visual-novel **0.23.5 → 0.23.6**（patch），contentHash = versionedContentHash = `3fa8ce37755a9faa6084c143d5a706ba` |
| 框架版本 | `Packages/com.ember/package.json` **0.30.0 → 0.30.1**；release/manifest 声明 `release-0.30.1.json`、`manifest-0.30.1.json` 已生成 |
| 发布文档 | `docs/dev/release-0.30.1.md`、CHANGELOG、包 README、Dependencies README、framework-progress、upm-migration-plan 指针 |
| 提交 | `dab646623fe332c3109efd169ad356e1c2bef862`（79 文件） |
| 标签 | annotated `v0.30.1`（tag 对象 `549c816e…`，peeled = `dab646623…`） |
| 推送 | `git push --atomic origin HEAD:refs/heads/main refs/tags/v0.30.1` 成功；`ls-remote` 核对 main 与 peeled tag 均为 `dab646623…` |
| 后续 1 | 投影同步提交 `f6fffacb397b07d07bc1dc5c8538ff3f5a6d1f37`（959 个 Assets 文件，模板内容未变，保存预览为 `no_change`），已推送；`v0.30.1` tag 仍指向发布提交 |
| 后续 2 | 框架 **0.30.2**（`3dc11cbc488b78d6e79585e19de973522fc7f2ed`，annotated tag `v0.30.2` peeled 同值）：修复无人值守测试进入 Play Mode 被原生保存场景弹窗阻塞；模板内容/版本仍为 0.23.6；远端 main 与 peeled tag 已核对一致 |
| 检查 | 字体配置检查在 working tree 与 HEAD 均 PASS；技能 bundle 检查因 `.agents/skills/ember-vn-generate-save/` 未跟踪目录（前序任务遗留，非本次改动）拒绝；`check-shared-binaries.py` 因沙箱禁止临时目录写入失败（未取得结果） |
| 注意 | 本次提交包含两个 TMP 字体图集变化（DingTalk 2.1MB→19.1MB、NotoSansSymbols2 7.7KB→2.1MB），来自工作区既有预览渲染的图集膨胀；如不希望入库，可另做还原 + 重新封存 |

任务记录与发布内容的差异：发布提交包含 `docs/tasks/20261210-novel-step-sequence-editor/` 与本记录；发布后再更新本节不会改动已推送的 tag。
- 有效需求：[requirements.md](requirements.md) 修订 1，R01–R10、AC01–AC11
- 有效方案：[design.md](design.md) 修订 1
- 实施 / 验收 / 证据索引：[implementation.md](implementation.md)；验收待另一对话执行

## 环境与实际基线

| 项目 | 实际值及证据 |
| --- | --- |
| 项目定位 | `G:\d.UnityProject\ember-unity-framework`；仓库 `ember-unity-framework` |
| Git 分支 / 提交 | `main` / `f2e7d9e3a`（本轮未提交） |
| 未提交改动 | 639 条；本轮新增/修改的编辑器与测试文件都在未跟踪的 `Assets/Game/Module/Narrative/`、`Assets/Game/UI/Editor/Narrative/` 模板投影内。前序 UI/模板/字体改动全部保留，未做任何 `git checkout` 或清理 |
| Unity / Ember | Unity `6000.5.4f1`；`com.ember` `0.30.0` 未发布候选；UPM 来源 embedded `Packages/com.ember` |
| 正式模板 / 扩展 / 模块 | 活动模板 `visual-novel 0.23.5`，contentHash `9c71780e44e179d59d547c8c558e79f9`（`Assets/Editor/EmberEditingTemplate.json`）；父级 `base 0.13.6`；`NarrativeModule` 必须启用 |
| 模板或消费升级基线 | 本任务不保存/Bump/部署模板；base 0.13.6 已保存过，切回 base 由后续操作负责 |
| Unity 编辑器 / MCP | 编辑器运行中，实例 `ember-unity-framework@dfae45d36eab59e6`；MCP HTTP 桥 `http://127.0.0.1:8080/mcp`（`mcp-for-unity-server 3.4.13`，配置在项目根 `.mcp.json`） |

本阶段实际动作：在当前对话实现 AC01–AC11 全部代码与定向测试；按用户反馈两次修订界面形态（内嵌“步骤”行、四列轨道、事件驱动刷新 + 主动刷新按钮、缩略图默认不含 TMP 台词）并删除第一版独立窗口；修掉 `ScrollViewScope` 重载误用（第一次编译 CS1503）与“预览渲染 TMP 文本 → 字体重导入 → `projectChanged` → 清缓存 → 再渲染”的刷新循环；每次改动后都重新编译并跑定向测试（最近 21/21 通过），连续渲染验证后 `inconsistent` 警告为 0。仍缺人工界面签收。详细清单与证据见 [implementation.md](implementation.md)。

## 需求、决策与变更

| ID | 有效内容 | 性质与来源 | 对应验收 / 影响 |
| --- | --- | --- | --- |
| R01–R06 | 独立序列/轨道视图、左侧缩略图、右侧原参数、从步骤起播、现有播放工具、轨道分列 | 用户确认（2026-12-10） | AC01–AC06 |
| R07 | 任意一句起播 | 用户确认；范围按推荐默认限定当前节点 | AC07–AC08 |
| R08 | 不改 SO/Schema/指纹/正式运行期默认行为 | 方案约束 | AC09、设计 §1/§6 |
| R09 | 不直接改模板快照；保存/Bump 另授权 | 项目规则 | 交接边界 |
| R10 | 新界面参考当前小说流程窗口/GraphView 的深色编辑器风格 | 用户确认（2026-12-10） | AC11、设计 §3.4 |
| D01 | ~~新建独立 `NarrativeStepSequenceWindow`~~ → 改为内嵌在 `NarrativeGraphWindow` 的步骤序列模式 | 用户 2026-12-10 改定：不要另开界面，像剧情/章节/段落一样在小说流程里打开 | AC01、界面形态 |
| D02 | 轨道由 Kind/目标类型推导，不序列化 | 方案提议 | AC05 |
| D03 | 详情复用现有单步骤编辑器 | 方案提议 | AC04 |
| D04 | 缩略图用正式 Reader Prefab + 静态预览，不启动 Session | 方案提议 | AC02/AC03 |
| D05 | 起播复用 `NovelNodePlaybackWindow` | 用户确认 | AC06 |
| D06 | 前置状态默认静默快进 | 方案推荐；用户“按你的来” | AC07 |
| D07 | 自定义/随机/条件不可确定时提示/降级 | 方案提议 | AC07 |
| D08 | 第一版任意句限定当前节点 | 方案推荐 | AC08 |
| D09 | 视觉风格复用 `NarrativeGraphWindow` + `NarrativeGraph.uss` 的 Unity GraphView 深色体系；不采用游戏内小说皮肤 | 用户确认 | AC11 |
| D10 | 轨道收成 4 列（台词 / 立绘·舞台 / 音频 / 效果·逻辑），未知类型才追加“其他”列 | 用户 2026-12-10 给出界面草图 | AC02/AC05、界面形态 |
| D12 | 在“章节”行下面新增“步骤”行：未进入时显示节点与“步骤序列”，进入后同一行变成返回/从这里试播/校验/刷新预览/缩略图含台词 | 用户 2026-12-10 要求与剧情/章节层级一致 |
| D13 | 缩略图默认只画舞台画面（不绘制 TMP 台词）；`projectChanged` 不再失效预览缓存 | 修复 `Importer(NativeFormatImporter) generated inconsistent result` 警告与无限刷新循环 | 性能、交互 |

## 实际成果与未完成项

| 文件 / 接口 / 资产 | 实际变化与用途 | 状态 / 方案偏差 |
| --- | --- | --- |
| `docs/tasks/20261210-novel-step-sequence-editor/*` | 需求、方案、实施记录、交接、提示词 | 已建立 |
| `NarrativeStepTrackModel.cs` | 轨道映射（35 个 `NovelCommandKind` × 5 个目标类型）、行模型、Move/Duplicate/Delete/风险判定 | 已实现；编译通过，映射/序列用例通过 |
| `NarrativeStepSequenceView.cs` | **内嵌**在小说流程窗口的序列视图：左侧步骤 + 缩略图、四列轨道（固定视口宽高）、右栏原参数编辑；事件驱动刷新 + “刷新预览”；缩略图默认不画 TMP 台词 | 已实现；编译通过，界面待签收 |
| `NarrativeStepPreview.cs` / `.Stage.cs` | 静态完成态求值、正式 Prefab 渲染舞台、64 条纹理缓存 | 已实现；IMGUI + 共享导表（偏差 E01/E02） |
| `NarrativeStepPreviewWindow.cs` | 双击放大预览（Esc/关闭、1280×720 重渲染） | 已实现 |
| `NarrativeContentGUI.cs` | `DrawStepDetail` / `Describe` / `KindLabel`；接管提示抽成共用方法 | 已实现，列表入口行为不变 |
| `NarrativeGraphWindow.cs` / `NarrativeFlowGraphView.cs` | 步骤序列模式、面包屑与返回/试播/校验/刷新、节点双击进入 | 已实现 |
| `NovelPlaybackSeek.cs` / `NovelPlaybackStory.cs` / `NovelNodePlaybackWindow.cs` | `startCommandId` 静默快进、Say/非 Say 语义、前置自定义节点阻断提示；旧调用保持兼容 | 已实现 |
| 文档 | `Assets/Game/Documentation/visual-novel/Glossary.md`（新增术语字典：白键/黑键/操作轨道/持续色带）、`Documentation/README.md`（索引链接）、`Authoring.md`（步骤序列用法小节） | 已写入活动模板文档；**模板保存未授权**，未进入模板封存内容 |
| `NarrativeStepSequenceTests.cs` / `NovelPlaybackStartTests.cs` | 轨道映射（四列 + 其他）/序列/预览/缓存/起点用例 | **12/12 通过**（最终 job `d03711997dd74bdea4491d6fa8ffbc5f`） |
| 已删除 `NarrativeStepSequenceWindow.cs` | 第一版独立窗口，按用户要求改为内嵌 | 已删除（Unity 回收站） |

未决问题与阻断：无。编译/域重载/MVID/Console 与定向测试都已完成；剩余人工界面签收（AC01–AC04、AC06、AC08、AC09、AC11）与独立验收，见 `implementation.md` §8。

## 验证与验收证据

| AC / 问题 ID | 检查方法、范围和环境 | 结果 / 日期 | 可复核证据与限制 |
| --- | --- | --- | --- |
| 编译 / 域重载 / Console | `refresh_unity(scope=scripts, compile=request)`，Unity 6000.5.4f1 | 第 1 次编译报 `CS1503` ×4 → 修复后 Console error 0；改版后 `1796835135595/1796835138944`；最终 `1796837150292/1796837157495`、`reloadAfter=1796837176809`，Console error/warning **0** | `implementation.md` §6；当前 MVID：`Game.Narrative.Editor=ba3d95a9-6f9e-42ce-ab52-41e2c8b1882c`、`Game.UI.Editor=9ba6b839-4fca-446a-9444-92910fae91f8` |
| 黑缩略图（用户第 3、4 次报告） | 逐命令检查 + 卡片探测 | **两个真因**：① `CH01_intro` 第 0 步是黑色不透明 `Cover`（黑场淡入），第 19 步才淡出；② 缩略图缓存上限 64 < 74 步，最早的 10 张纹理被淘汰销毁 → 卡片 `Image.image` 为 null（黑）。修复：遮罩不画进缩略图 + 上限改 512。实测 **74/74 卡片有图**，第 3 步起 50278/57600 非黑，第 1–2 步为真实“空舞台” | `implementation.md` §4.9、E13/E16 |
| 闪烁（用户第 3、4 次报告） | 真实窗口计数 | 序列视图已整体改为 UIElements 卡片，无 IMGUI 重绘链；`BuildCount` 连续采样恒为 1，缩略图按需渲染、队列空即停 | MVID `ebfdc8d9-6792-4c42-8c5f-734ec9c992d1` |
| 卡片布局（用户第 4 次要求） | 真实窗口几何 | 已改为**表格 + 钢琴键**：74 步节点 = **29 条台词行 + 45 个操作框**；台词行距恒定 **74px**（y=136、210、284…）；操作框（**122×30**，类型色标题条 + 一行摘要）按边界错位画在两条台词行之间（y=136、269、343…）；持续操作同列色带（89/453px），瞬时操作 30px；`BuildCount` 恒为 1 | `implementation.md` §4.11；MVID `d6cead6a-db65-45d0-8cd9-2c2ec4d5b816` |
| 最终代码编译 / 测试 | `refresh_unity` + `run_tests` | Console error 0、`inconsistent` 0；用例 job `159fa2bfb44e4ac7ab229ad7eb5655ef` **21/21 通过**；MVID `ebfdc8d9-6792-4c42-8c5f-734ec9c992d1` |
| 最终代码编译 / 测试 | `refresh_unity` + `run_tests` | `compileStart/End=1796841938184/1796841942758`、`reloadAfter=1796841951936`，Console error 0；job `23ce833b6c574d8eba592ab230f565f4` **21/21 通过**；MVID `Game.Narrative.Editor=9971b349-b122-4eb1-abc1-3ddd9e87e771`、`Game.UI.Editor=9ba6b839-4fca-446a-9444-92910fae91f8` |
| 四列轨道可见性 | 反射读取真实窗口几何 | 重建 UI 后 `_sequenceHost` 可见（1102×940），`rows=74`，`canvasRect` 742 宽 → 4 列每列 185.5px；左列 348 宽 | `implementation.md` §6；此前的窗口实例是旧 UI 树（无步骤行/host），需重开窗口 |
| AC05、AC07、AC04 的模型/Undo 部分 | `run_tests(EditMode)` job `41686be4a9e04b2fb8f601b56cb57831`（最终代码） | **21/21 通过**，0 失败（新增 12 + `NovelFlowEditorTests` 9） | 新增 `NarrativeStepSequenceTests` + `NovelPlaybackStartTests` |
| 既有相关用例 | `run_tests(EditMode)` job `93e830036f6a411ab33334178bda5e81`（改版后） | **32/32 通过**，0 失败，105.40 秒 | `NovelFlowEditorTests`、`NarrativeGraphTests`、`NarrativeStoryEditorTests`、`NarrativeGraphInteractionTests`、`NovelSessionTests` 的 6 个 `EditorPlayback*` |
| AC01 数据路径 | 真实资产只读冒烟（`execute_code`）+ 内嵌视图冒烟 | 示例剧情 `Story`：`rows == Commands`、顺序一致；末步 `exact=false/badge=变量`；`NarrativeStepSequenceView` 建行/刷新/释放无异常 | `implementation.md` §6；示例无背景/立绘/自定义节点 |
| AC01–AC04、AC06、AC08、AC09、AC11 | 人工界面检查（“步骤”行进入序列、四列轨道可见、切步骤、双击放大、改字段/Undo、Say/背景起播、只读门禁、深色风格、无刷新闪烁） | **未做** | 需有 GUI 的会话签收；验收对话负责 |
| AC09 | 未新增 SO 字段、未改存档 Schema/指纹、正式 runner 默认起点未变 | 代码核对 | `implementation.md` §4.8 |

验收性质：实施自检（编译 + 定向测试 + 真实资产冒烟）+ 另一对话独立验收（人工界面签收 + 逐项 AC 复核）。完整证据包未建立；如需归档再按 `unity-validation.md` 保存到 `.utmp/ember-task-archives/20261210-novel-step-sequence-editor/`。

## 授权与下一步

- 已有授权与来源：用户确认需求与推荐方案，并要求当前对话实施、另一个对话验收；允许在活动 `Assets` 与编辑器代码中实现本任务，允许定向编译和相关测试。
- 尚未授权的必要操作：模板保存/Bump、Git 提交、发布、消费项目升级、全量或长时测试；均需另行授权。
- 适用阶段提示词：[prompts/04-acceptance.md](prompts/04-acceptance.md)（实施提示词 [prompts/03-implementation.md](prompts/03-implementation.md) 已执行）
- 下一阶段具体任务：验收对话在有 GUI 的 Unity 会话里做人工界面签收——从小说流程进入内嵌步骤序列（章节工具栏/右栏按钮/节点双击）、切步骤、缩略图与阅读页一致性、双击放大、字段编辑 + Undo/Redo、拖拽/上下移重排、四列轨道归属、Say/背景/自定义节点起播、只读与 Play Mode 门禁、深色风格；再按 AC01–AC11 独立复核。编译/域重载/MVID/定向测试证据已存在，可直接核对，不必重跑全量。
- 接手先核对：当前活动模板身份、MCP 实例身份、`implementation.md` §6 的编译时间戳与 MVID、偏差表 E01–E08。
- 上一轮未完成：人工界面签收与 AC11 视觉确认；模板保存、提交、发布未授权。

## 下一对话启动文本

```text
接续任务 20261210-novel-step-sequence-editor（小说节点序列视图与按句起播），本对话负责独立验收。
先读取项目 AGENTS.md / CLAUDE.md、实际 Ember 包内的公共工作流规范与 Unity 验证规范，以及 docs/tasks/20261210-novel-step-sequence-editor/ 下的 handoff.md、requirements.md、design.md、implementation.md。
实施已完成代码、编译与定向测试：编译/域重载完成、Console error 0 且无 `inconsistent` 导入警告、Game.Narrative.Editor MVID ba3d95a9-6f9e-42ce-ab52-41e2c8b1882c、Game.UI.Editor MVID 9ba6b839-4fca-446a-9444-92910fae91f8；最终 job 41686be4a9e04b2fb8f601b56cb57831 **21/21 通过**（新增 12 + NovelFlowEditorTests 9），此前相关 32/32 也通过。请核对这些证据，不要重跑全量。
注意当前形态：窗口顶部是“剧情 / 章节 / 步骤”三行；**步骤行在章节下面**，未进入时显示节点与“步骤序列”，进入后变成 [返回章节画布][从这里试播][校验][刷新预览][缩略图含台词]；序列表格占画布区域，轨道固定四列；缩略图默认只画舞台画面（不画 TMP 台词，避免字体重导入警告），台词在左侧行摘要里。
本轮重点做人工界面签收：步骤行进入/返回、四列轨道是否完整可见、切步骤、缩略图与阅读页一致性、双击放大、字段编辑 + Undo/Redo、拖拽/上下移重排后稳定 ID 与二级步骤分组不变、从 Say/背景/自定义节点起播、刷新按钮、勾选“缩略图含台词”后的表现、只读门禁、深色风格，以及**确认不再闪烁刷新**。
按 AC01–AC11 逐项复核：不改实现、不降低 AC、不保存/Bump 模板、不提交/发布；发现问题按问题 ID 写入 acceptance.md 并更新 handoff.md。
```

## 实施提示词补充

实施阶段的完整可复制文本见 [prompts/03-implementation.md](prompts/03-implementation.md)（已于 2026-12-10 在当前对话执行，结果见 [implementation.md](implementation.md)）。验收对话使用 [prompts/04-acceptance.md](prompts/04-acceptance.md)，其中已追加本轮实际基线、文件索引与证据缺口。
