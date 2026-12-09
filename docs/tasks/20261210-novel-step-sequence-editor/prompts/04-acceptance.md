# 独立验收对话启动文本：20261210-novel-step-sequence-editor

接续任务 `20261210-novel-step-sequence-editor`（小说节点序列视图与按句起播），本对话负责**独立验收**。

## 开始前核对

1. 读取项目 `AGENTS.md` / `CLAUDE.md`、实际 Ember 包内的公共工作流规范和 Unity 验证规范。
2. 读取：
   - `docs/tasks/20261210-novel-step-sequence-editor/handoff.md`
   - `docs/tasks/20261210-novel-step-sequence-editor/requirements.md`
   - `docs/tasks/20261210-novel-step-sequence-editor/design.md`
   - 实施对话产出的 `docs/tasks/20261210-novel-step-sequence-editor/implementation.md` 及证据
3. 核对当前工作区、活动模板身份、实际实现文件和测试结果；不要只依据实施摘要判定通过。
4. 如果当前基线与交接记录不一致，先列出差异，判断是否影响本阶段结论；必要时暂停相关验收并回报入口对话，不要自行降低 AC。

## 验收任务

逐项核对 AC01–AC10，并按实际实现重新执行相关检查：

1. **AC01**：从图编辑器进入步骤序列；命令顺序与 `_commands` 一致；关闭/返回保留图上下文。
2. **AC02**：每步缩略图存在且为 16:9；检查背景/立绘/动作/文本累积画面；不可渲染步骤有上一帧+徽标，不伪造。
3. **AC03**：双击缩略图放大；Esc/关闭可用；不启动播放、不写资产、不改变选择。
4. **AC04**：点击步骤后右侧字段与现有编辑器一致；修改、Undo/Redo、保存/重开保持。
5. **AC05**：全部 `NovelCommandKind` 有轨道归属；未知类型不丢失。
6. **AC06**：“从这里开始播放”打开现有 `NovelNodePlaybackWindow`，没有内嵌播放器或第二套会话。
7. **AC07**：Say 起点停在该句；非 Say 起点从该步继续；前置背景/立绘/变量/音频状态正确；不可确定语义有明确提示/回退。
8. **AC08**：当前节点内任意 Say 可选起播；跨节点/章节不作为本版失败项。
9. **AC09**：只读/Play Mode/模板门禁有效；不改 SO/Schema/指纹/正式默认行为。
10. **AC10**：相关既有测试和新增测试通过；编译/域重载/Console 证据可复核。
11. **AC11**：深色编辑器风格、既有语义色、字体/间距与 `NarrativeGraphWindow`/`NarrativeGraph.uss` 一致；没有游戏内 UI 皮肤、亮白大底或另起主题。

## 检查方式

- 阅读实际源码，确认没有复制第二套字段语义或修改正式运行期默认路径。
- 运行实施对话记录中的定向测试作业；必要时重跑受影响用例，不默认全量。
- 手工检查：从小说流程进入内嵌序列、切步骤、双击放大、从 Say / 背景步起播、含自定义步骤的提示、刷新预览按钮。
- 检查 `_commandId`/`_lineId`/分组在重排/编辑后保持不变；检查 Undo/Redo。
- 检查未保存/Bump/提交/发布边界；如果实施对话越界，建立问题并回报。

## 问题记录

发现问题按以下格式写入 `acceptance.md` 并更新 `handoff.md`：

- 问题 ID、严重程度、受影响 AC
- 预期/实际行为
- 复现步骤、环境、证据路径
- 需要实施对话修复的范围

不要把设计建议、未实现项或历史记录当作通过；无法覆盖的项标记“待验证”并说明原因。

## 交付

- 写入 `docs/tasks/20261210-novel-step-sequence-editor/acceptance.md`：逐项 AC 结果、测试/手工证据、问题、限制和未覆盖项。
- 更新 `handoff.md` 的验收状态；不自行修复实现、不派发下一阶段。
- 返回：任务 ID、阶段、逐项通过/失败/待验证、问题 ID、证据索引，以及是否满足收束条件。

---

## 本轮实际实施基线（2026-12-10 实施后追加）

### 已经存在的验证证据（可直接核对，不必重跑全量）

- 编译/域重载：最终 `compileStart/End = 1796841938184/1796841942758`、`reloadAfter = 1796841951936`，Console error **0**。
- 程序集 MVID：`Game.Narrative.Editor = 9971b349-b122-4eb1-abc1-3ddd9e87e771`，`Game.UI.Editor = 9ba6b839-4fca-446a-9444-92910fae91f8`（当前已加载）。
- 最终用例：job `23ce833b6c574d8eba592ab230f565f4` **21/21 通过**（新增 12 + `NovelFlowEditorTests` 9）；此前相关既有 job `93e830036f6a411ab33334178bda5e81` **32/32 通过**。
- 三个用户报告问题的修复验证：
  - 黑缩略图：**两个真因**——第 0 步是黑色不透明 `Cover`（黑场淡入，第 19 步才淡出）；缩略图缓存上限 64 < 74 步，最早的 10 张纹理被淘汰销毁使卡片变黑。修复后实测 **74/74 卡片有图**，第 3 步起 50278/57600 非黑，第 1–2 步为真实“空舞台”。
  - 闪烁：序列视图已整体改为 UIElements 卡片，无 IMGUI 重绘链；同一节点 `BuildCount` 连续采样恒为 1。
  - 布局：按用户要求改为竖排节点卡片（台词主线 + 支线缩进块），不再使用固定四列。

### 当前形态（验收时按这个判断）

- 步骤序列**内嵌在“小说流程”窗口**，占用章节画布区域；布局是**表格 + 钢琴键**：第 1 列预览、第 2 列文本（白键，行距恒定 74px），后面四条操作轨道（立绘/舞台、音乐、效果/遮罩、逻辑/其他）。“两句台词之间”的操作以**小节点框**（类型色标题条 + 一行摘要）错位放在两条台词行之间的边界上，不占额外行距；同列相邻事件之间用**色带**表示持续范围（BGM/环境音/遮罩等），瞬时操作只有框没有长色带。
- 点击操作框或台词行都会选中该步骤，右栏显示原有参数编辑；双击缩略图放大。
- 顶部依次是 **“剧情 / 章节 / 步骤”三行**；“步骤”行在“章节”下面，进入后变成 `[返回章节画布] [从这里试播] [校验] [刷新预览] [缩略图含台词]`。
- 右栏沿用窗口侧栏，显示所选步骤的原有参数编辑与上移/下移/复制/删除/放大预览。
- 缩略图是**舞台画面**（背景 + 立绘 + 镜头/遮罩下的画面），台词文字在卡片的摘要行里；“缩略图含台词”开关默认关闭——实测开启后像素无变化（TMP 字体的图集在本帧未更新），且会触发生成字体资产的导入提示。
- 完成态没有任何背景/立绘的步骤叠加“空舞台”，含黑场遮罩的序列只画遮罩下的画面。
- 缩略图按需渲染，渲染完即停；缓存上限 512（覆盖长节点全部步骤），界面不会持续重建（实测同一节点 `BuildCount` 恒为 1）。

### 仍待人工签收（本轮验收重点）

示例剧情（`Story` / 章节“日程循环示例”）没有背景、立绘与自定义节点命令，所以下面这些只能在 GUI 里确认，必要时临时建一个含这些步骤的节点：

- 从“步骤”行进入/返回序列、切步骤、滚动与行对齐；
- 卡片竖排是否清晰：台词主线与支线块的缩进/颜色区分、缩略图与阅读页一致、选中态可见；
- 缩略图与正式阅读页一致性、不可静态表达步骤的上一帧 + 徽标；
- 双击放大、Esc/关闭、不改变选中；
- 右栏字段与列表入口一致、修改后 Undo/Redo、保存后重开保持；
- 拖拽/上下移重排后 `CommandId`/`LineId`/二级步骤分组不变；
- 从 Say 起步停在该句、从背景步起播、前置自定义节点的确认与“从节点开头播放”回退；
- “刷新预览”按钮生效；**观察一段时间确认界面不再闪烁刷新，Console 不再出现 `Importer ... generated inconsistent result`**；
- 勾选“缩略图含台词”后的文字绘制与可接受的导入提示；
- 只读 / Play Mode 门禁、深色编辑器风格（AC11）。

### 实际新增文件

| 文件 | 用途 |
| --- | --- |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepTrackModel.cs` | 轨道分类映射（全部 `NovelCommandKind` × `NovelTargetKind`）、行模型、Move/Duplicate/Delete/风险判定 |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepSequenceView.cs` | **内嵌**在小说流程窗口的序列视图（竖排节点卡片、主线/支线、右栏详情、按需缩略图） |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepPreview.cs` | 静态完成态求值（纯数据）、内存纹理缓存 |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepPreviewStage.cs` | 正式 Reader Prefab + `PreviewRenderUtility` 渲染舞台、共享导表 |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepPreviewWindow.cs` | 双击放大预览 |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepSequenceStyle.cs` | 深色编辑器样式常量 |
| `Assets/Game/UI/Editor/Narrative/NovelPlaybackSeek.cs` | 预览专用起点裁剪 |
| `Assets/Game/Module/Narrative/Tests/NarrativeStepSequenceTests.cs` | 轨道/序列/预览/缓存用例 |
| `Assets/Game/Module/Narrative/Tests/NovelPlaybackStartTests.cs` | 起点裁剪与停止行为用例 |

已删除 `NarrativeStepSequenceWindow.cs`（第一版独立窗口）。

### 实际修改文件

`NarrativeContentGUI.cs`（`DrawStepDetail` / `Describe` / `KindLabel`，接管提示抽成共用方法）、`NarrativeGraphWindow.cs`（侧栏入口 + 双击回调）、`NarrativeFlowGraphView.cs`（可选打开回调 + 双击）、`NovelPlaybackStory.cs`（`SeekNotice` + `startCommandId`）、`NovelNodePlaybackWindow.cs`（`Play(..., startCommandId)`）、`NovelGameplayLayoutWindow.cs`（`LoadReaderPreviewPrefab()` 只读入口）。

### 判断“缺陷”前先读已知取舍

[implementation.md](../implementation.md) §5 的 E01–E16 记录了有意取舍：UIElements 卡片布局而非 IMGUI 自绘；预览舞台用新增只读 Prefab 入口 + 隐藏相机与固定 RT；轨道分类只用于卡片类型色与元信息；`DialogueVisibility` 显示真实显隐状态；复制步骤落在原步骤上方；前置粒子保留；缩略图 320×180、缓存上限 512、按需渲染；遮罩与空舞台的呈现方式。若认为某项违反 AC，请按问题记录，先说明受影响 AC 与预期行为。
