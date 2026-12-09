# 小说流程编辑器：节点序列视图与按句起播（实施记录）

- 任务 ID：`20261210-novel-step-sequence-editor`
- 记录修订：1（2026-12-10，Asia/Shanghai）
- 阶段：实施（完整模式，本轮在当前对话完成实施；独立验收仍在另一对话）
- 有效需求：[requirements.md](requirements.md) 修订 1（R01–R10、AC01–AC11）
- 有效方案：[design.md](design.md) 修订 1
- 交接入口：[handoff.md](handoff.md)

## 1. 本轮范围与授权

| 项目 | 实际内容 |
| --- | --- |
| 允许范围 | 活动 `Assets` 内的小说编辑器实现、必要的播放预览专用代码、定向测试与交接记录 |
| 明确未授权 | 模板保存 / Bump、`Templates~` 与 `ParentSnapshot~` 写入、Git 提交、发布、消费项目升级、全量或长时测试 |
| 用户当次指令 | 当前对话实施；因无法在别的对话里落盘，实施在本对话完成，并给出验收对话提示词 |

## 2. 基线核对

| 项目 | 实际值 | 证据 |
| --- | --- | --- |
| 项目 / 分支 / 提交 | `G:\d.UnityProject\ember-unity-framework` / `main` / `f2e7d9e3a` | `git status --short`、`git log` |
| 活动模板 | `visual-novel 0.23.5`，contentHash `9c71780e44e179d59d547c8c558e79f9`，loadedAt `2026-12-09 23:35:33` | `Assets/Editor/EmberEditingTemplate.json` |
| 未提交改动 | 639 条（前序 UI / 模板 / 字体任务）。`Assets/Game/Module/Narrative/`、`Assets/Game/UI/Editor/Narrative/` 整体未被 Git 跟踪，属模板投影 | `git status --short`、`git ls-files -- Assets/Game/Module/Narrative` |
| Unity 编辑器 | 运行中：MCP 实例 `ember-unity-framework@dfae45d36eab59e6`，Unity `6000.5.4f1`，活动场景 `Assets/Game/Scenes/FrameworkScene.unity` | `mcpforunity://editor/state` |
| Unity MCP 通道 | HTTP 桥 `http://127.0.0.1:8080/mcp`（`mcp-for-unity-server 3.4.13`），配置在项目根 `.mcp.json` | `.mcp.json`、MCP `initialize` 握手 |

结论：本轮**已完成** Unity 编译/域重载/Console/程序集 MVID 与定向 EditMode 测试验证（见第 6 节）。首次编译真实发现了 1 个编译错误（`EditorGUILayout.ScrollViewScope` 重载误用，`CS1503`），修复后重新编译并通过；这证明“静态自查”不能替代 Unity 编译验证。

## 3. 实际改动

### 3.1 新增

| 文件 | 用途 |
| --- | --- |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepTrackModel.cs` | `NarrativeStepTrack`（台词 / 立绘·舞台 / 音频 / 效果·逻辑 / 其他）、全 `NovelCommandKind` 映射、`NarrativeStepRow` 行模型、`NarrativeStepSequenceModel`（Build / Move / MoveBy / Duplicate / Delete / RiskBefore） |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepSequenceView.cs` | **内嵌在小说流程窗口**的序列视图：竖排节点卡片（类型色标题条 + 摘要 + 元信息 + 16:9 缩略图），台词为主线、其他步骤缩进为支线并带范围竖线；UIElements 实现，缩略图按需渲染 |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepPreview.cs` | `NarrativeStepPreviewState` / `Actor` 静态完成态、`NarrativeStepPreview.Evaluate`（纯求值）、`NarrativeStepPreviewCache` 内存纹理缓存（64 条上限、键含节点修订/步骤/语言/尺寸） |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepPreviewStage.cs` | `NarrativeStepPreviewStage`：正式 Reader Prefab + `PreviewRenderUtility` 渲染静态完成态；`NarrativeStepPreviewTables`：共享导表目录 |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepPreviewWindow.cs` | 双击缩略图的放大预览窗口（Esc / 关闭按钮，1280×720 重新渲染，不启动播放、不写资产、不改选中） |
| `Assets/Game/Module/Narrative/Editor/NarrativeStepSequenceStyle.cs` | 深色编辑器样式常量（复用 `#2D2D2D` / `#252526` / `#333333`、`#40D98C`、`#FFB340`、`rgb(159,167,177)`） |
| `Assets/Game/UI/Editor/Narrative/NovelPlaybackSeek.cs` | 预览专用起点裁剪：`NovelPlaybackSeek.Trim`（前置对白/等待/一次性音效跳过，时长清零，前置自定义节点阻断） |
| `Assets/Game/Module/Narrative/Tests/NarrativeStepSequenceTests.cs` | 轨道映射全覆盖（四列 + 未知进“其他”）、行顺序与稳定 ID、重排/复制/删除 + Undo、起播风险、预览求值、缓存键与淘汰 |
| `Assets/Game/Module/Narrative/Tests/NovelPlaybackStartTests.cs` | 起点裁剪规则、Say 起点停在该句、非 Say 起点继续到下一句、不写源 SO、内部节点忽略起点 |

已删除：`NarrativeStepSequenceWindow.cs`（第一版的独立窗口，按用户要求改为内嵌视图，避免第二个编辑器窗口）。

### 3.3 文档

| 文件 | 实际变化 |
| --- | --- |
| `Assets/Game/Documentation/visual-novel/Glossary.md`（新增） | 视觉小说模板术语字典：白键 / 黑键 / 操作轨道 / 操作框 / 持续色带 / 起点试播的定义与边界，附排列示意；顶部链接框架通用术语字典 |
| `Assets/Game/Documentation/README.md` | 文档索引新增“视觉小说模板术语字典”链接 |
| `Assets/Game/Documentation/visual-novel/Authoring.md` | 新增「步骤序列视图（白键 / 黑键）」用法小节；术语定义只链到术语字典，不重复正文 |

文档随后仍需通过项目中心的模板保存才会进入模板封存内容（当前未授权）。

### 3.2 修改

| 文件 | 实际变化 |
| --- | --- |
| `Assets/Game/Module/Narrative/Editor/NarrativeContentGUI.cs` | 新增 `KindLabel`（未知枚举不抛异常）、`Describe`（复用 `Summary`）、`DrawStepDetail`（可嵌入的单步骤编辑入口）；把列表里内联的“动作接管”提示抽成 `TakeoverWarnings`，列表入口与序列详情共用同一份规则与字段表 |
| `Assets/Game/Module/Narrative/Editor/NarrativeGraphWindow.cs` | 新增**“步骤”工具栏行（在“章节”行下面）**：面包屑 + 进入/返回/从这里试播/校验/刷新预览 + “缩略图含台词”；序列表格复用画布区域；右栏改为所选步骤的原有参数编辑；事件驱动的失效与校验结果回填 |
| `Assets/Game/Module/Narrative/Editor/NarrativeFlowGraphView.cs` | 构造函数增加可选 `openSequence` 回调；`FlowNode` 注册双击 `MouseDownEvent`（单击语义不变） |
| `Assets/Game/UI/Editor/Narrative/NovelPlaybackStory.cs` | 增加 `SeekNotice`；对话节点构造与 `ForFlow` 增加可选 `startCommandId`；构造时按 `NovelPlaybackSeek.Trim` 生成快进副本；流程节点明确忽略起点并给出说明 |
| `Assets/Game/UI/Editor/Narrative/NovelNodePlaybackWindow.cs` | `Play(...)` 增加可选 `startCommandId`（旧调用兼容）；`StartPlayback` 传入起点并在状态区显示 `SeekNotice` |
| `Assets/Game/UI/Editor/Narrative/NovelGameplayLayoutWindow.cs` | 新增 `LoadReaderPreviewPrefab()` 只读入口，供静态缩略图复用正式阅读页 Prefab（`PrefabPath` 原本为 internal） |

## 4. 关键实现说明

1. **轨道归属**：`NarrativeStepTracks.Of(kind, target)` 集中映射到四列——台词（Say/DialogueVisibility）、立绘 / 舞台（Character/Move/Scale/Rotate/Mirror/Layer/Gesture/Emphasis/HideAllCharacters/Background/Camera/Wipe，以及目标为舞台或背景的 Opacity/Shake/CrossFade）、音频、效果 / 逻辑（Cover/Flash/EffectPlay/EffectStop/SetVariable/CalculateVariable/RandomVariable/Wait/WaitActions/CustomStep，以及目标为遮罩或粒子的动作）；未知与未来枚举值归“其他”，该列仅在出现未知命令时追加显示，命令不会丢。`IsStaticPicture` / `Badge` 决定缩略图能否表达该步完成态。
2. **右侧详情不复制字段表**：`NarrativeContentGUI.DrawStepDetail` 直接调用原 `Command(...)`；序列视图只提供容器与操作按钮，字段、校验、接管提示与列表入口一致。
3. **序列数据源**：`Build` 每次用 `SerializedObject` 读取 `_commands`，摘要复用 `NarrativeContentGUI.Describe`，不保存第二份命令数据。
4. **静态完成态求值**：`Evaluate` 从 0 累积到目标索引，只做纯数据求值（背景、立绘、位置/缩放/旋转/镜像/层级/透明度、强调、镜头、擦除、遮罩、交叉淡化、对白文本与说话人、确定性变量），并跳过等待/音频/粒子/自定义节点并加徽标；无法解析的资源保留上一帧并给警告，不伪造空白画面。
5. **渲染与缓存（相机 + 固定 RT）**：`NarrativeStepPreviewStage` 把正式阅读页 Prefab 实例化到隐藏宿主，挂一支隐藏正交相机（`enabled=false`，手动 `Render()`）渲染进固定 1920×1080 `RenderTexture`，再 `Blit` 到目标尺寸的临时 RT 并 `ReadPixels` 成 `Texture2D`。**不使用 `PreviewRenderUtility`**：它在 IMGUI 容器里取图不稳定，实测会得到全黑纹理。渲染在 `OnGUI` 的 Repaint 阶段同步执行，每次最多 12 张；命中缓存后不再渲染。
6. **刷新策略（无轮询、无导入循环）**：`SetContext` 只在剧情/章节/导表/节点引用变化时重建并清缓存；`Invalidate()` 由 Undo 与属性修改触发，**只重建行、不清缩略图缓存**；`刷新预览` 按钮清缓存并立即重建。**没有** `OnInspectorUpdate` 定时重建，也**没有**“渲染未完成就自动再 Repaint”的重绘链。`OnProjectChanged`（含 TMP 字体图集重导入触发的 `projectChanged`）**不再失效序列视图**。
7. **缩略图默认不画 TMP 台词**：`Render(..., showText)` 默认 `false`；构建时按类型全名收集页面上的 TMP 组件并禁用，避免渲染触发 `TMP_EditorResourceManager.OnEndOfFrame → AssetDatabase.ImportAsset` 重导入生成字体（实测：不画文字 0 条 `inconsistent` 警告，画文字立刻出现 1 条）。台词文本在左侧行摘要里一直可见；勾选“缩略图含台词”才会绘制。
8. **空舞台不伪装成失败**：完成态没有任何背景/立绘时，缩略图上叠加“空舞台”字样；有真实画面时不做任何覆盖。
9. **遮罩不进入静态缩略图**：`Cover` 不再把全屏遮罩画进缩略图，只保留文字说明。原因：`CH01_intro` 第 0 步是黑色不透明 `Cover`（黑场淡入），第 19 步才用 `Cover` alpha=0 淡出；按“结束态”累积会把第 0–18 步全部盖成纯黑（实测 414/57600 非黑像素），作者看到的就是“缩略图全是黑的”。改后同两步为 49570/57600 非黑。
9. **内嵌而不是独立窗口**：序列视图作为 `NarrativeGraphWindow` 的一种模式占用章节画布区域；窗口顶部依次是“剧情”“章节”“步骤”三行，`步骤` 行在章节下面显示节点名/面包屑与操作按钮，进入序列后同一行变成 `[返回章节画布] [从这里试播] [校验] [刷新预览] [缩略图含台词]`；进入方式为“步骤”行按钮 / 右栏按钮 / 双击节点，返回后恢复原画布选择/缩放。
10. **表格几何确定（旧 IMGUI 版，已废弃）**：早期版本用 IMGUI 自绘表格，曾把轨道画到可视区外；现已整体改为 UIElements 卡片，不再有该问题。
11. **网格布局（当前）**：`NarrativeStepSequenceView` 用 UIElements 搭表格：第 1 列预览、第 2 列文本，后面是固定四条操作轨道（立绘/舞台、音乐、效果/遮罩、逻辑/其他）。**白键 = 台词行**，行距恒定 `74px`（`line0 y=136 h=74`、`line1 y=210 h=74`，无空隙）；**黑键 = 两句台词之间的操作**，作为小节点框（`122×30`，类型色标题条 + 一行摘要）错位画在两条台词行的边界上（`y = boundary*74 - 15`），不占额外行距；同一列相邻事件之间用**色带**连接表示持续范围（持续类操作 band 高度随跨度增长，如 89px/453px；瞬时操作只有 30px 的框）。选中框或台词行都会在右栏显示该步骤的原有参数编辑。
12. **缩略图按需渲染**：`QueueVisiblePreviews` → `schedule.Execute` 每条最多渲染 3 张，队列空了就停（没有 `Repaint` 循环）。缓存上限 512，**必须大于节点步骤数**——之前上限 64 而 `CH01_intro` 有 74 步，最早的 10 张纹理被淘汰销毁，卡片显示为黑图。
13. **放大预览**：独立小窗口（双击缩略图），按可用区域等比 16:9 显示，可“重新渲染”到 1280×720；Esc / 关闭返回；不启动会话、不写资产、不改变序列选中项。
14. **起播**：`NovelPlaybackSeek.Trim` 生成预览专用副本——前置 `Say` / `Wait` / `WaitActions` / `SFX` / `Voice` 跳过，其余时长与延迟清零并改为等待收束，BGM/环境音保留以重建持久音频；前置含 `CustomStep` 时**不裁剪**并返回 `Blocked`，序列视图先弹确认再回退到节点开头。目标为 `Say` 停在所选句，非 `Say` 从该步继续；`ForFlow`（内部节点）第一版忽略起点并提示。
15. **门禁**：只读/Play Mode/模板未激活时沿用 `NarrativeGraphModel.CanEdit` 与 `NarrativeEditorAvailability.Visible`；只读时仍可浏览、预览、试播，但字段禁用、拖拽与重排按钮禁用。模板关闭时窗口自动 `Close()`。
16. **文件边界**：只改活动 `Assets`；`Templates~` / `ParentSnapshot~` / 模板 metadata / hash 未触碰；未保存、未 Bump、未提交、未发布。

## 5. 方案偏差（均已记录，不影响 AC 语义）

| ID | 偏差 | 原因 / 影响 |
| --- | --- | --- |
| E01 | 序列视图用 IMGUI + `NarrativeStepSequenceStyle`，未新增 `.uss` 类 | 右栏必须复用 IMGUI 的 `NarrativeContentGUI`；同一区域混用 UI Toolkit 会带来双套布局。配色/字号/间距仍对齐 `NarrativeGraphWindow` / `NarrativeGraph.uss`（AC11 只要求视觉一致） |
| E02 | 渲染舞台放在 `Game.Narrative.Editor`（`NarrativeStepPreviewStage.cs`），依赖在 `Game.UI.Editor` 新增的 `LoadReaderPreviewPrefab()` | `NovelGameplayLayoutWindow.PrefabPath` 是 `Game.UI.Editor` 的 internal，跨程序集必须开放只读入口；只新增一个只读方法，没有新增运行时 API 或字段 |
| E03 | 轨道从设计稿的 6 列收成用户指定的 4 列（台词 / 立绘·舞台 / 音频 / 效果·逻辑），背景与镜头并入“立绘 / 舞台” | 用户 2026-12-10 明确给出界面草图；未知类型仍单列“其他”，只在出现时追加，AC05 不丢命令 |
| E04 | `DialogueVisibility` 应用真实显隐状态而不是“上一帧 + 徽标” | 该步确实改变阅读页完成态，按真实状态显示更准确；轨道徽标仍保留类型信息 |
| E05 | 复制步骤沿用 `NarrativeGraphModel.AddItem`，副本落在原步骤上方 | 复用既有 Undo/ID 生成路径，避免第二套复制逻辑 |
| E06 | 拖拽只显示目标行高亮，不画插入线 | 首版交互取舍，不影响 AC01/AC04 |
| E07 | 前置 `EffectPlay` / `EffectStop` 在起播快进中保留（零时长） | 粒子不改变静态画面但影响起播后接近度；如认为应跳过，验收时提出 |
| E08 | 缩略图 320×180、缓存 64 条、每次绘制最多同步渲染 12 张；刷新由事件与按钮驱动，不做定时轮询、也没有自动重绘链 | 对应用户“只在流程改变时刷新 + 主动刷新按钮”的要求；实测 74 步节点 12 秒内 `DrawCount` 不增长 |
| E09 | 缩略图**默认不绘制台词文字**，由“缩略图含台词”开关显式开启 | 渲染 TMP 文本会触发 `TMP_EditorResourceManager.OnEndOfFrame → AssetDatabase.ImportAsset` 重导入生成字体资产，出现 `Importer(NativeFormatImporter) generated inconsistent result`（实测：不画文字 0 条，画文字 1 条）。台词文本仍在左侧行摘要中 |
| E10 | 资产导入（`projectChanged`）不再失效序列视图与缩略图缓存 | 同上：字体导入会触发 `projectChanged`，若此时清缓存就会无限重渲染 |
| E11 | 用“隐藏正交相机 + 固定 RenderTexture”代替 `PreviewRenderUtility` | 后者在 IMGUI 容器里取图实测为全黑；相机方案同一状态可得到 86% 非黑像素，且不依赖 GUI 预览上下文 |
| E12 | 无画面的完成态叠加“空舞台”提示 | 背景/立绘都没有时，阅读页本身就是近黑空舞台；提示用于区分“空舞台”与“渲染失败” |
| E13 | `Cover`（含黑场淡入）不画进静态缩略图，改为显示遮罩下的画面 + 文字说明 | 按结束态累积会让整段序列在遮罩淡出前全是纯黑；作者无法用它判断画面 |
| E14 | 序列模式忽略 `Undo.postprocessModifications`（不再 `Invalidate`/`QueueRefresh`） | 右栏每帧 `ApplyModifiedProperties` 会触发属性回调，之前会 120ms 级重建画布与序列，造成持续闪烁 |
| E15 | 序列视图从 IMGUI 自绘表格改为 **UIElements 竖排节点卡片**（台词主线 + 支线缩进块） | 用户明确要求参考流程画布的节点小框竖排；也彻底避开 IMGUI 在 IMGUIContainer 里的布局/重绘问题 |
| E16 | 缩略图缓存上限 512（原 64） | 上限小于节点步骤数时，最早渲染的纹理会被淘汰销毁，卡片变成黑图（`CH01_intro` 74 步即触发） |

## 6. 编译与测试证据

**过程问题（如实记录）**：本轮开始时只检查了 `Get-Process`（当时只看到 `Unity Hub`）并确认“工具列表里没有 MCP 工具”，就误判 MCP 不可用，没有读取项目根 `.mcp.json`（Unity MCP 的 HTTP 桥在 `127.0.0.1:8080/mcp`），也没有先探测端口；因此在代码完成后没有按 `unity-validation.md` 走“主动请求编译 → 30 秒 × 最多 10 次重连”的流程，而是先把缺口写给用户。这是本轮的流程错误，不是环境不可用。

之后的实际验证：

| 步骤 | 命令 / 工具 | 结果 |
| --- | --- | --- |
| 连接 Unity MCP | `initialize` @ `http://127.0.0.1:8080/mcp` | `mcp-for-unity-server 3.4.13`，实例 `ember-unity-framework@dfae45d36eab59e6` |
| 第 1 次编译请求 | `refresh_unity(scope=scripts, compile=request, wait_for_ready=true)` | `compile_started=true`；Console 报 2 条错误：`NarrativeStepSequenceWindow.cs(215) CS1503` ×4（`EditorGUILayout.ScrollViewScope` 不接受 `bool,bool,GUIStyle,GUIStyle` 形态） |
| 修复 | 改用 `ScrollViewScope(Vector2, params GUILayoutOption[])` | 只改 1 处构造调用 |
| 第 2 次编译请求 | 同上 | `compileStart=1796834397728`，`compileEnd=1796834400655`，`reloadAfter=1796834419932`（编译后发生域重载），Console error **0** |
| 新增类型加载校验 | `execute_code` | `NarrativeStepTracks` / `NarrativeStepPreviewStage` / `NovelPlaybackSeek` 均可解析；`NovelCommandKind` 35 个值；`Game.Narrative.Editor.dll` MVID `8de7a845-aa7a-40ae-8c31-40cbbe6df527`；`Game.UI.Editor.dll` MVID `9ba6b839-4fca-446a-9444-92910fae91f8` |
| 新增用例 | `run_tests(EditMode)`，job `cc788392bb7e47cdbd4c003cef13e38b` | **12/12 通过**，0 失败，2.68 秒（`NarrativeStepSequenceTests` + `NovelPlaybackStartTests`） |
| 相关既有用例 | `run_tests(EditMode)`，job `e54aba31c9eb4a7390fd30e7fea458de` | **32/32 通过**，0 失败，126.46 秒（`NovelFlowEditorTests`、`NarrativeGraphTests`、`NarrativeStoryEditorTests`、`NarrativeGraphInteractionTests`、`NovelSessionTests` 的 6 个 `EditorPlayback*`） |
| 测试期间的断连恢复 | 测试运行触发域重载，`get_test_job` 返回 `Unity plugin session ... disconnected while awaiting command_result` | 按规范等待 30 秒后重试，第 1 次重试即取回结果（未重复提交测试） |
| 第 3 次编译 + 终态确认 | `refresh_unity` 后再读状态与 Console | `compileStart=1796834628412`，`compileEnd=1796834630701`，`reloadAfter=1796834651700`；Console error **0**；两个程序集 MVID 与上表一致 |
| **改版后第 4 次编译**（内嵌视图 + 4 列轨道，旧窗口删除） | `delete_script` 删除 `NarrativeStepSequenceWindow.cs` + `refresh_unity` | `compileStart=1796835135595`，`compileEnd=1796835138944`，`reloadAfter=1796835157928`，Console error **0**；`NarrativeStepSequenceView` 可解析、旧窗口类型已不存在、`NarrativeStepTrack` = Dialogue/Stage/Audio/EffectLogic/Other、`Columns.Count=4`；`Game.Narrative.Editor` MVID **`b32b6d55-1852-4a33-be57-045fc71f6e7b`** |
| 改版后新增用例 | `run_tests(EditMode)`，job `da62b83de8ab43b3855276103e3cac2c` | **12/12 通过**，0 失败，2.74 秒 |
| 改版后相关既有用例 | `run_tests(EditMode)`，job `93e830036f6a411ab33334178bda5e81` | **32/32 通过**，0 失败，105.40 秒（域重载断连 1 次，30 秒重试后取回） |
| 改版后终态确认 | `refresh_unity` + 状态 + Console + MVID | `compileStart=1796835326811`，`compileEnd=1796835328889`，`reloadAfter=1796835347918`；Console error **0**；`Narrative.Editor=b32b6d55-…`、`UI.Editor=9ba6b839-…` |
| 最后微调（左列 384→344，给四列轨道留宽度）+ “章节总览优先时退出序列”修复 | `refresh_unity` + `run_tests` | `compileStart=1796835592504`，`compileEnd=1796835595212`，`reloadAfter=1796835612448`，Console error **0**；用例 job `d03711997dd74bdea4491d6fa8ffbc5f` **21/21 通过**（新增 12 + `NovelFlowEditorTests` 9）；`Game.Narrative.Editor` MVID `a677344c-…` |
| **刷新循环修复 + “步骤”行 + 表格视口修复** | `refresh_unity` + `run_tests` + 无文本渲染验证 | `compileStart=1796837150292`，`compileEnd=1796837157495`，Console error/warning **0**；用例 job `41686be4a9e04b2fb8f601b56cb57831` **21/21 通过**；`inconsistent` 警告 **0** |
| **黑缩略图修复（相机 + 固定 RT 取代 PreviewRenderUtility）+ 同步渲染** | 像素级验证 + 真实窗口计数 | 合成“背景 campus + 立绘 alice_neutral”状态渲染：**49570/57600 像素非黑（86%）**；无背景/立绘的状态只有 415 像素（空舞台，已加“空舞台”叠加）；不画文字 0 条 `inconsistent`，画文字立即 1 条（故默认关闭） |
| **真实窗口稳定性验证（74 步节点 `CH01_intro`）** | 打开序列后每 6 秒采样 | `rows=74`，`left=360`、`canvas=734` → **四列每列 183.5px**；缩略图缓存 24（可见行）；`DrawCount` 连续三次采样均为 **18**（12 秒内无额外重绘）→ 无闪烁循环；`inconsistent` 警告 **0** |
| 最终代码编译 / 测试 | `refresh_unity` + `run_tests` | `compileStart=1796842654580`，`compileEnd=1796842658930`，`reloadAfter=1796842680999`，Console error **0**；用例 job `e5e3b81f6ef2444ebfc699520a33b7bd` **21/21 通过**；`Game.Narrative.Editor` MVID **`3d2e4922-ad36-46c5-9999-ea9698142513`** |
| **表格 + 钢琴键布局（白键台词 / 黑键操作）** | 真实窗口探测 | 74 步节点：**29 条台词行 + 45 个操作框**；台词行距恒为 **74px**（y=136、210、284…）；操作框 **122×30**、按边界错位（y=136、269、343…）；持续遮罩 band 高 **89/453px**、瞬时操作 band **30px**；`BuildCount` 恒为 **1**；用例 job `5035590281504c4993ad94f33d76a7f5` 21/21；MVID `d6cead6a-db65-45d0-8cd9-2c2ec4d5b816` |
| 黑缩略图的第二个真因 | 卡片探测 | 缓存上限 64 < 74 步 → 最早的 10 张纹理被淘汰销毁，对应卡片 `Image.image` 变成 null（黑）。上限改为 512 后 74/74 全部有图 |
| 真实窗口几何验证（只读 + 重建一次 UI） | `execute_code` 反射读取当前打开的 `NarrativeGraphWindow` | 强制重建 `CreateGUI` 后：`_stepToolbar` 存在且 `display=Flex`，`rootVisualElement` 5 个子节点（剧情行 / 章节行 / 步骤行 / 分栏 / 帮助）；进入序列后 `_sequenceHost` 可见，宿主 **1102×940**，`rows=74`（`CH01_intro`），`leftRect` 348 宽，`canvasRect` **742 宽 → 4 列每列 185.5px**（轨道确实在可视区内）；随后 Console 只有 2 条 MCP 连接断开警告，无字体导入警告 |
| 内嵌视图冒烟（非 GUI） | `execute_code` 直接 `new NarrativeStepSequenceView()` | `SetContext` 建行成功（rows=1、commands=1、tracks=EffectLogic）、`RefreshPreviews` 成功、`Dispose` 成功，无异常 |
| 测试临时资产清理 | 目录扫描 | `Assets/Game/Module/Narrative/Tests` 下没有 `*Temp_*` 残留 |
| 真实资产冒烟（只读） | `execute_code` | 示例剧情 `Story` / 章节“日程循环示例”：`rows == Commands`、顺序一致；最大节点 3 条步骤，末步求值 `exact=false / badge=变量`；Say 步骤 `exact=true`、文本 11 字。该示例没有背景/立绘/自定义节点命令，因此**画面累积与自定义节点对话框仍需手工验证** |

结论：**已实现 + 已请求编译 + 本轮编译及域重载完成 + 相关测试通过**。仍缺**人工界面签收**（见第 8 节）。

## 7. 逐项 AC 结果

结果分三档：**已验证（编译 + 定向测试）** / **已实现（编译通过，待人工界面签收）** / **待验证**。人工界面项没有运行证据，不按“通过”记录。

| AC | 实现证据 | 本轮结果 |
| --- | --- | --- |
| AC01 | `NarrativeStepSequenceView` 内嵌在 `NarrativeGraphWindow`：章节工具栏 / 右栏按钮 / 节点双击进入，顶部面包屑 + 返回/试播/校验/刷新；行顺序直接来自 `_commands`；真实资产冒烟确认 `rows == Commands` 且顺序一致 | 数据路径与内嵌模式已验证；界面手工签收待做 |
| AC02 | 左侧 96×54 缩略图；`Evaluate` 累积背景/立绘/动作/镜头/遮罩/文本；非静态步骤保留上一帧 + 轨道徽标；真实资产确认逻辑步骤 `exact=false/badge=变量`、Say `exact=true` | 求值逻辑已验证；画面渲染（背景/立绘累积）待手工确认 |
| AC03 | `NarrativeStepPreviewWindow`：等比 16:9、Esc/关闭、不启动播放、不写资产、不改选中 | 编译通过；交互待手工签收 |
| AC04 | `NarrativeContentGUI.DrawStepDetail` 在右栏复用原字段与接管提示；`ApplyModifiedProperties` 提供 Undo/Redo；`Move/Duplicate/Delete` 的 Undo 已由 `NarrativeStepSequenceTests` 验证 | 编译 + 用例通过；界面 Undo/重开保持待签收 |
| AC05 | `NarrativeStepTracks.Of` 覆盖全部 35 个 `NovelCommandKind` × 5 个 `NovelTargetKind`，落到四列 + “其他”；未知值进“其他”且显示原始数值，其他列仅在出现未知命令时追加 | **用例通过**（`TrackMappingCoversEveryCommandKindAndEveryTarget`、`EveryColumnHasOneLabelAndOneColorAndAppearsOnce`） |
| AC06 | 顶部“从这里试播”只调用 `NovelNodePlaybackWindow.Play`；序列视图无会话/播放器字段 | 编译通过；行为待签收 |
| AC07 | `NovelPlaybackSeek.Trim` + `NovelPlaybackStory(startCommandId)` + 窗口确认/回退 | **用例通过**（Say 停在该句、非 Say 继续、前置 CustomStep 阻断、随机提示、不写源 SO） |
| AC08 | 当前节点内任意 `Say` 行都可选中起播（无跨节点入口） | 编译通过；手工待签收 |
| AC09 | `CanEdit` / `Visible` 门禁；只读禁编辑/拖拽；未新增 SO 字段、未改存档 Schema/指纹/正式 runner 默认起点 | 编译通过；只读门禁待手工确认 |
| AC10 | 新增 12 例 + 相关 32 例 | **已运行并通过**（见第 6 节） |
| AC11 | 深色编辑器配色常量、Unity 默认字体、`#40D98C` / `#FFB340` / `rgb(159,167,177)` 强调色、无游戏内皮肤、无亮白大底 | 编译通过；视觉待手工签收 |

## 8. 未完成项与边界

1. **人工界面签收未做**：在小说流程里进入步骤序列（“步骤”行）、切步骤、四列轨道是否可见、缩略图与正式阅读页一致性、双击放大、拖拽重排手感、从 Say/背景步起播的实际画面、含自定义节点的提示与回退、刷新按钮、“缩略图含台词”开关。示例剧情没有背景/立绘/自定义节点命令，需要另找或临时建一个含这些步骤的节点来验。
2. **TMP 文本可选项的副作用**：开启“缩略图含台词”后，TMP 仍可能重建字体图集并重导入 `.../DingTalk-JinBuTi SDF.asset`，出现一次导入提示；默认关闭时不触发。若要求在含文字时也完全无提示，需要单独排查该生成字体资产的导入一致性（属于字体管线，不在本任务范围）。
2. **模板持久化未做**：本轮只改活动 `Assets`（模板投影）。要把功能变成模板内容，必须另行授权的项目中心保存 / Bump；在此之前重载其他模板会丢失这些改动。
3. **未授权操作**：Git 提交、发布、消费项目升级、全量测试均未执行（本轮只跑新增与直接相关用例）。
4. **性能未测**：缩略图渲染耗时、内存峰值、拖动重排响应只有设计目标值，没有实测。

## 9. 证据与归档

证据索引：编译时间戳 / MVID / 测试 job id 见第 6 节；`run_tests` 结果由 Unity 测试运行器产生，本轮未另存原始 XML 或截图，`.utmp/ember-task-archives/20261210-novel-step-sequence-editor/` 未建立。人工签收后如需完整证据包，再按 `unity-validation.md` 归档并登记到 `handoff.md`。

## 10. 过程复盘（供后续任务参考）

- 判据不能只用“工具列表里有没有 MCP 工具”：Unity MCP 可能以项目根 `.mcp.json` 的 HTTP 桥提供，必须读配置并探测端口后，才能下“不可用”的结论。
- 本轮第一次 `refresh_unity` 就抓到 `CS1503`（`ScrollViewScope` 重载误用）。这是只有真实编译才能发现的错误，静态自查（括号配平、字段声明核对）不足以作为交付依据。
- 测试运行会触发域重载并断开 MCP 会话；此时 `get_test_job` 返回 `disconnected while awaiting command_result`，按 30 秒间隔重试一次即取回结果，不要重新提交测试。
- 用户对界面形态的三点要求（内嵌到小说流程、去掉持续刷新改为主动刷新、轨道收成 4 列）都涉及结构性改动，不是调参：改完后必须重新走一遍编译 + 定向测试，不能沿用上一轮的证据。
- 编辑器里任何“渲染正式 UI”的预览都可能触发 TMP 字体图集重建与生成资产的 `ImportAsset`；这类导入会以 `projectChanged` 回来。预览缓存**不能**挂在 `projectChanged` 上失效，否则就是无限刷新。定位这类“莫名闪烁”时先看 Console 的 `Importer … generated inconsistent result` 调用栈。
- IMGUI 自定义布局不要依赖“容器会帮我裁切/测量”：第一版把轨道画到可视区右侧之外，用户只看到左列。固定视口宽高、显式算列宽后可见性才确定。
