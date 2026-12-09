# 小说流程编辑器：节点序列视图与按句起播（方案）

- 对应需求：[requirements.md](requirements.md) 修订 2
- 基线：`visual-novel 0.23.5`，框架 `com.ember 0.30.0` 候选，Unity 6000.5.4f1
- 原则：不新增剧情 SO 字段，不改变存档 Schema/语义指纹/正式运行期默认行为；先做作者工具层
- 修订 3（2026-12-10，按用户第 3 次反馈）：序列视图改为**竖排节点卡片**（每步一张卡片，复用流程画布的节点观感：类型色标题条 + 摘要 + 元信息 + 16:9 缩略图），台词步骤为主线，立绘/动作/音频/效果等作为缩进支线块并带范围竖线；不再使用固定四列；实现改为 UIElements。下文 §2、§3.1、§4、§7 以修订 3 为准。

## 1. 现状与可复用点

| 现有实现 | 位置 | 复用方式 |
| --- | --- | --- |
| 段内步骤扁平列表 | `Assets/Game/Module/Narrative/NarrativeData.cs` 的 `NarrativeCommand`、`NarrativeDialogueSO.Commands` | 序列数据源；不复制第二套数据 |
| 单步骤字段编辑 | `Assets/Game/Module/Narrative/Editor/NarrativeContentGUI.cs` 的 `Command(...)` / `Summary(...)` | 抽出可嵌入的单步骤编辑入口，右侧详情复用 |
| 步骤分组/颜色 | `Assets/Game/Module/Narrative/Editor/NarrativeStepGroups.cs` | 轨道行保留 `_stepGroupId/_stepGroupName/_stepGroupColor` 视觉分组 |
| 图窗口与选择 | `Assets/Game/Module/Narrative/Editor/NarrativeGraphWindow.cs` | 新增“打开步骤序列”入口；保留单击选择、双击进入 |
| 图模型/Undo | `Assets/Game/Module/Narrative/Editor/NarrativeGraphModel.cs` | 复用 `CanEdit`、`AddItem`、`MoveMany`、`CreateNode` 等；新增步骤重排 API 时沿用 Undo |
| 正式阅读页静态预览 | `Assets/Game/UI/Editor/Narrative/NovelGameplayLayoutWindow.cs`、`.NodePreview.cs` | 复用 `PreviewRenderUtility`、正式 Reader Prefab、`ApplyNodePreview` 的视觉求值思路 |
| 节点试播完整链路 | `Assets/Game/UI/Editor/Narrative/NovelNodePlaybackWindow.cs`、`NovelPlaybackStory.cs`、`NovelSession` | “从这里开始播放”调用现有窗口；只增加起点参数/预览起点故事 |
| 指定台词测试档 | `Assets/Game/Module/Narrative/Editor/NovelTestSaveBuilder.cs`、`NovelTestSaveWindow.cs` | 已有 `CommandId` 检查点能力，可参考但不要把它当完整前置重放 |

## 2. 总体结构

新增三个职责单一的组件：

1. **`NarrativeStepSequenceView`**（普通编辑器类，由 `NarrativeGraphWindow` 持有）
   - 打开方式：`NarrativeGraphWindow` 的“步骤序列”模式（章节工具栏 / 右栏按钮 / 双击节点）。
   - 布局：顶部一行面包屑与操作栏（返回章节画布 / 从这里试播 / 校验 / 刷新预览）；下方竖排步骤卡片（缩略图 + 类型色标题条 + 摘要 + 元信息），台词为主线、其他步骤缩进为支线；所选步骤的原参数编辑在窗口右栏。
   - 只负责浏览、选择、编辑、发起点播；不运行会话；不新开窗口。
   - 刷新只在节点/章节/内容变化、Undo、项目变化或“刷新预览”时发生。

2. **`NarrativeStepTrackModel`**（纯数据/静态映射）
   - 从 `NarrativeDialogueSO.Commands` 生成有序 `StepRow`。
   - 每行包含：命令索引、`CommandId`、`LineId`、`Kind`、轨道、摘要、是否可静态预览。
   - 轨道由 `CommandKind` + 目标类型推导；不写回 SO。
   - 提供重排/插入/删除的 Undo 操作入口；保留稳定 ID 和二级步骤分组。

3. **`NarrativeStepPreview` / `NarrativeStepPreviewCache`**
   - 输入：节点、目标步骤索引、表目录、可选起始上下文。
   - 从节点开头到目标索引累积视觉状态，渲染正式阅读页的 16:9 缩略图。
   - 只做静态状态求值；不运行 `NovelSession`、不播放音频、不执行自定义步骤。
   - 缓存键：节点资产内容 hash + 目标步骤 CommandId + 语言/皮肤/表版本 + 起始上下文 hash。
   - 不可静态表达的步骤返回上一帧 + 徽标。

## 3. 界面与交互

### 3.1 入口

- `NarrativeGraphWindow` 的章节工具栏与右栏各有一个“步骤序列”按钮；双击节点也可进入。
- 序列视图占用章节画布区域，右侧栏保持不变，改为显示所选步骤的参数编辑；顶部面包屑与操作栏由序列视图自己绘制。
- “返回章节画布”恢复原画布与选择/缩放，不重建章节、不改变选择。
- 保留单击选中语义，避免破坏现有画布框选/多选。

### 3.2 布局

```text
┌ 面包屑：小说 › 章节 › 节点 · N 步   [返回章节画布][从这里试播][校验][刷新预览] ┐
├───────────────┬──────────┬──────────┬──────────┬──────────┤
│ 步骤 / 预览   │ 台词     │ 立绘/舞台 │ 音频     │ 效果/逻辑 │
│ [缩略图] 1 对白│ █ 对白   │          │          │          │
│ [缩略图] 2 背景│          │ █ 背景   │          │          │
│ [缩略图] 3 立绘│          │ █ 立绘   │          │          │
│ [缩略图] 4 BGM │          │          │ █ BGM    │          │
│ [缩略图] 5 镜头│          │ █ 镜头   │          │  [其他]  │
└───────────────┴──────────┴──────────┴──────────┴──────────┘
右栏（沿用窗口原有侧栏）：所选步骤的类型、序号、CommandId、二级步骤、校验提示、原参数编辑、上移/下移/复制/删除、放大预览
```

- 左侧列表与轨道共享行索引，滚动同步。
- 缩略图点击选中行；双击打开放大预览；放大预览不改变选中，Esc/关闭返回。
- 右栏是当前步骤的原有字段编辑器；顶部显示步骤类型、序号、`CommandId`、所属二级步骤；同时显示该步骤的校验错误/提示。“从这里试播”在顶部工具栏。
- 轨道顺序固定：台词 → 立绘/舞台（含背景、镜头、角色动作）→ 音频 → 效果/逻辑；“其他”列只在出现未知类型时追加。
- 刷新：节点/章节/内容变化、Undo、项目变化时重建；另有“刷新预览”按钮清空缩略图缓存并重绘。不做定时轮询。
- 轨道块显示步骤类型、摘要、等待/延迟图标；拖动块只改变 `_commands` 顺序，不改变轨道归属，不重新生成稳定 ID。

### 3.4 视觉风格

新窗口必须看起来是**当前小说流程编辑器的一部分**，而不是游戏 UI 或另一套独立工具。参考基线是 `NarrativeGraphWindow` + `NarrativeGraph.uss` 的 Unity GraphView 深色编辑器风格：

- 背景/面板：沿用 Unity 深色编辑器层级（`#2D2D2D` / `#252526` / `#333333`），不使用亮白大底或游戏内阅读页皮肤。
- 字体/字号：Unity 默认编辑器字体；标题 13px bold，正文/摘要 11–12px，弱提示使用现有 `.narrative-help` 的 `rgb(159,167,177)`。
- 语义色沿用现有节点色：对话蓝 `rgb(51,107,163)`、选择/分支紫橙、结局绿；当前执行 `rgb(64,217,140)`、关联 `rgb(255,179,64)`，不要另造一套高饱和主题色。
- 轨道表头：深色底 + 左侧 2–3px 类型色条；轨道分隔线使用低透明度白线（约 6–12%），不用粗边框。
- 步骤块：默认深色胶囊/矩形，左侧类型色条；选中用 `#40D98C` 或现有蓝色强调，拖拽悬停用低透明度高亮；错误/提示用现有红/橙色，不用大面积填充。
- 缩略图：16:9，1px 低透明度边框；选中时边框强调；双击放大的遮罩使用深色半透明，中心预览保持 16:9，不出现白色闪烁。
- 右侧详情：沿用 Unity Inspector / IMGUI 深色字段样式，不改成亮色 Web 表单；分组标题与现有 `SirenixEditorGUI.Title` 风格一致。
- 交互反馈：hover/选中/拖拽/禁用状态必须有深色主题下的可辨识差异；不要只靠颜色区分，配合图标/文字/边框。
- 样式实现优先新增 `.uss` 类并复用 `NarrativeGraph.uss` 的既有颜色变量/类，不要在 C# 里散落硬编码颜色；确需硬编码时集中在一个静态样式常量类。

### 3.3 双击放大预览

- 双击左侧缩略图打开 `NarrativeStepPreviewWindow`（名称可调整），按可用区域等比显示 16:9。
- 提供“适应窗口”和“100%”切换（可选）；Esc、关闭按钮、点击遮罩关闭。
- 直接复用缓存纹理；缓存失效时重新渲染。不启动播放、不写 SO、不加入 Undo。

## 4. 轨道映射

以 `NovelCommandKind` 为主键；`Opacity`、`Shake`、`CrossFade` 根据 `_targetKind`/`_instanceId` 分到角色或背景/舞台。无法判断时归“其他”。

| 轨道 | 包含类型（首版） | 说明 |
| --- | --- | --- |
| 台词 | `Say`、`DialogueVisibility` | 文本/对白层显隐；`Say` 是主要停留点 |
| 立绘 / 舞台 | `Character`、`Move`、`Scale`、`Rotate`、`Mirror`、`Layer`、`Gesture`、`Emphasis`、`HideAllCharacters`、`Background`、`Camera`、`Wipe`；目标为舞台/背景的 `Opacity`/`Shake`/`CrossFade` | 背景与镜头并入本列，块上标注子类型；角色块带实例标签 |
| 音频 | `BGM`、`BGMStop`、`BGMClimax`、`SFX`、`Voice`、`AmbientPlay`、`AmbientStop`、`AmbientVolume` | 静态图不表现；显示声音类型/资源键/持久标记 |
| 效果 / 逻辑 | `Cover`、`Flash`、`EffectPlay`、`EffectStop`、`SetVariable`、`CalculateVariable`、`RandomVariable`、`Wait`、`WaitActions`、`CustomStep`；目标为遮罩/粒子的 `Opacity`/`Shake`/`CrossFade` | 遮罩/闪光/粒子与流程逻辑；缩略图显示结束状态或上一帧 + 徽标 |
| 其他 | 未映射/未来新增类型 | 不得丢弃；显示未知类型与原始 kind 数值；仅在该列有内容时追加显示 |

轨道映射集中在一个静态类中，附一个覆盖全部枚举值的测试；新增枚举时测试失败提醒补映射。

## 5. 逐步预览实现

### 5.1 状态求值

`NarrativeStepPreviewState` 保存：

- 背景 `resourceKey`/sprite；
- 最多三个立绘槽的 `NovelVisualState`（实例、槽位、透明度、位置、缩放、旋转、镜像、层级、强调）；
- 舞台镜头 `CameraOffset/Zoom`；
- 遮罩/闪光结束态；
- 当前对白文本、说话人、文本模式；
- 音频轨道状态（仅用于块摘要，不渲染波形）。

按命令顺序应用：

- `Say`：更新文本/说话人；缩略图显示该句完成后的阅读页。
- `Background`/`Character`：解析配表键，加载 Sprite，替换对应槽位。
- `Move`/`Scale`/`Rotate`/`Mirror`/`Layer`/`Opacity`/`Emphasis`/`HideAllCharacters`：应用到状态，取**动作结束值**。
- `Camera`/`Wipe`/`Cover`/`Flash`/`CrossFade`/`Shake`：取结束状态；无法表达中间态时显示结束态并标注。
- `EffectPlay`/`EffectStop`：粒子不进入静态缩略图；显示上一帧+粒子徽标。
- `Wait`/`WaitActions`/`SetVariable`/`CalculateVariable`/`RandomVariable`/`CustomStep`/`DialogueVisibility`：不改变画面或只改变对白层；显示上一帧+逻辑徽标。
- 解析失败/资源缺失：保留上一帧，显示警告徽标；不把空白当成成功画面。

### 5.2 渲染

- 复用 `NovelGameplayLayoutWindow` 的正式 Reader Prefab（`PrefabPath`）和 `PreviewRenderUtility` 渲染路径；必要时抽出 `NovelStaticPreviewStage` 共享类，避免复制第二套正式 UI 初始化。
- 缩略图尺寸建议 320×180（16:9），设备像素比由窗口处理；放大预览使用同一状态在 1280×720 重新渲染或直接放大缓存。
- 懒加载：只渲染可见行；首次进入/刷新时每帧最多 3 张，命中缓存后不再渲染，也不做定时轮询。
- 缓存失效：节点内容变化、Undo/Redo、语言/皮肤切换、配表重新导出、项目变化。
- 渲染在编辑器主线程；不得阻塞超过一帧的可感知时间；无法及时渲染时先显示占位。

### 5.3 不做的事

- 不启动 `NovelSession`；不播放音频；不执行 `CustomStep`；不消耗随机数。
- 不把缩略图写盘到业务 Assets；如需缓存，放在 `.utmp` 或内存。
- 不承诺动画中间帧；只承诺步骤完成后的静态画面。

## 6. “从这里开始播放”

### 6.1 入口与参数

- 详情面板按钮调用现有窗口：
  ```csharp
  NovelNodePlaybackWindow.Play(node, chapter, story, locate, continuous: false, startCommandId: selected.CommandId);
  ```
  实施时以实际签名调整；可在 `NovelNodePlaybackWindow` 增加重载/可选参数，保持旧调用兼容。
- 播放窗口仍然独立打开、独立持有会话、音频和预览场景；序列窗口不嵌入播放画面。

### 6.2 起点语义

- 目标步骤是 `Say`：播放到该句并停在 `AwaitingAdvance`（或正常的该句稳定点）。
- 目标步骤不是 `Say`：从该步执行并继续后续步骤；不人为制造一个不存在的停留点。
- 目标为选择/分流等非对话节点：按现有播放窗口规则，内部节点从所属流程入口开始；第一版不扩大节点级语义。

### 6.3 前置状态策略（默认：静默快进）

- 从节点入口开始，对目标步骤之前的命令做**预览专用 seek 副本**：时长/延迟清零、等待语义跳过、不渲染中间帧、不播放声音；目标步骤恢复正常播放。
- 对白之前的 `Say` 可以直接跳过文本等待，但必须保留其不改变画面的副作用（本实现中 `Say` 只表现文本，可跳过）。
- 背景、立绘、动作、镜头、遮罩等前置命令按顺序应用，保留最终状态。
- 变量赋值/整数运算/随机等逻辑步骤：若可确定性执行则执行；随机步骤在预览中固定种子或使用当前状态，并在窗口提示“随机结果可能与正式播放不同”。
- 前置段含 `CustomStep`：不得静默跳过或假装成功；提示“无法从该句精确起播”，提供“从节点开头播放”或“仅空舞台/最近停留点”降级。具体降级选项实施时定，但必须明确可见。
- 实现优先在 `NovelPlaybackStory` / `NovelNodePlaybackWindow` 的**预览专用**代码路径完成，不修改正式 `NarrativeRunner` 的默认起点行为。

### 6.4 测试要求

- 目标为普通对白时，前置背景/立绘/变量/音频状态与从节点开头播放到该句一致。
- 目标为非 Say 步骤时，从该步继续并能在后续对白停住。
- 含自定义步骤/随机/条件时，要么有确定性结果，要么出现明确提示；不得无提示地播放错误状态。
- 不修改原始 SO、存档、路径或选择。

## 7. 集成与文件规划

| 文件 | 变化 |
| --- | --- |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepSequenceWindow.cs` | 新增窗口、面包屑、三栏布局、选择/双击/播放按钮 |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepTrackModel.cs` | 新增轨道映射、行模型、重排/插入 API |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepSequenceView.cs` | 新增内嵌序列视图（面包屑、左列表、四列轨道、右栏详情、刷新策略） |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepPreview.cs` | 新增状态求值/缩略图缓存（可拆多个文件） |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepPreviewWindow.cs` | 新增放大预览窗口（名称可调整） |
| `Assets/Game/Module/Narrative/Editor/NarrativeContentGUI.cs` | 抽出可嵌入的单步骤编辑方法；保留旧列表路径 |
| `Assets/Game/Module/Narrative/Editor/NarrativeGraphWindow.cs` | 增加“步骤序列”模式：入口按钮/双击、模式切换、右栏详情路由、事件驱动的刷新 |
| `Assets/Game/UI/Editor/Narrative/NovelNodePlaybackWindow.cs` | 增加可选 `startCommandId`；保持旧调用 |
| `Assets/Game/UI/Editor/Narrative/NovelPlaybackStory.cs` | 预览专用起点/seek 副本 |
| `Assets/Game/UI/Editor/Narrative/NovelGameplayLayoutWindow.*.cs` | 如有必要抽出共享静态预览舞台；不破坏原布局窗口 |
| 测试文件 | 新增 `NarrativeStepSequenceTests.cs`、`NarrativeStepPreviewTests.cs`、`NovelPlaybackStartTests.cs` 等 |

不得修改 `Templates~` / `ParentSnapshot~`；实现只改活动 `Assets` 和 `Packages/com.ember` 代码（若公共 API 需要），完成后再由独立授权任务保存模板。

## 8. 实施顺序

1. 建立模型：轨道映射（四列 + 其他）、StepRow、全枚举覆盖测试；不碰 UI。
2. 抽出单步骤编辑入口；验证现有 `NarrativeContentGUI` 行为不变。
3. 内嵌视图只读：左列表 + 四列轨道 + 选中；接入 `NarrativeGraphWindow` 的模式与入口。
4. 右栏详情编辑 + Undo/Redo + 稳定 ID/分组；回归现有字段。
5. 静态预览：状态求值 + 缩略图 + 缓存 + 双击放大；事件驱动刷新 + 主动刷新按钮。
6. 播放入口：`startCommandId` + seek 副本 + 异常提示。
7. 定向编译/测试/手工画面验证；记录偏差与限制。

## 9. 风险与缓解

| 风险 | 影响 | 缓解 |
| --- | --- | --- |
| 每步缩略图渲染慢/内存高 | 编辑卡顿 | 只渲染可见行、缓存、首屏每帧限张数、限制分辨率、不可渲染时占位；不做定时轮询 |
| 静态预览与运行期不一致 | 作者误判 | 复用正式 Reader Prefab/同一资源解析；明确“静态完成态”，动画中间帧用播放按钮确认 |
| 任意句前置状态不真实 | 起播画面错误 | 默认静默快进；自定义/随机/条件明确提示；不静默伪造 |
| 复用编辑器导致字段行为漂移 | 两套参数语义 | 抽出并复用现有 `Command` 编辑代码，不复制字段表 |
| 编辑/拖动破坏稳定 ID | 存档/指纹风险 | 只改顺序；保留 `_commandId/_lineId/_stepGroup*`；测试复制/重排 |
| 窗口过大/小屏不可用 | 作者体验 | 内嵌视图沿用主窗口最小尺寸；四列自适应宽度，右栏沿用可拖动分隔 |
| 模板/运行期耦合 | 发布风险 | 预览专用代码路径；不改正式 runner 默认行为；模板保存另行授权 |

## 10. 验证计划（定向）

- 编译：Unity MCP `refresh_unity(scope=scripts, compile=request)`，确认编译/域重载完成、Console error 0、新程序集 MVID。
- EditMode：新增轨道映射/序列模型/预览缓存/起播参数测试；现有 `NovelFlowEditorTests`、`NarrativeGraphTests`、`NarrativeStoryEditorTests`、`NovelNodePlaybackTests` 相关用例。
- 手工：打开序列、切换步骤、双击放大、修改字段/Undo、从 Say 起播、从背景步起播、含自定义步骤的警告。
- 不默认跑全量；如实施对话需要扩大范围，先取得用户授权。
