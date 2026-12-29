# 20261213-tool-placement：编辑器工具归属与临时工具规范

- 完成日期：2026-12-13（Asia/Shanghai）
- 仓库基线：`ember-unity-framework` `main` @ `cda317b89`；Unity 6000.5.4f1；`com.ember` 0.32.1（`file:com.ember` 本地包）
- 当前编辑模板：`visual-novel` 0.23.9（`Assets/Editor/EmberEditingTemplate.json`，contentHash `5a52117177d9be0df3f8b66db99b8963`）
- 任务性质：框架公共规范 + 文档入口 + 临时工具字段 + 存量盘点（Phase 1）；`CONTEXT` 菜单迁移、退役删除与归属校验器（Phase 2）
- 执行方式：简化模式（当前对话）；用户先授权 Phase 1，2026-12-13 追加授权 Phase 2
- 当前状态：Phase 1、Phase 2、T03/T05 完成；visual-novel 已保存并 Bump 0.23.10；8 个模板已声明框架 0.33.0；已提交 `790ed46df`、`91bc5be73`，annotated `v0.33.0` 已推送并核验
- 正式记录：本文件；临时记录：`.utmp/ember-workflow/20261213-tool-placement/handoff.md`

## 1. 目标与范围

| ID | 内容 | 来源 |
| --- | --- | --- |
| R01 | 新增 `Documentation~/maintenance/tool-placement.md`：三条轴（归属=菜单根、位置=维护方、生命周期）、正反例、临时工具规则、迁移与退役规则、校验器说明 | 用户二、三节 |
| R02 | `business-directory-layout.md`、`coding-conventions.md`、`glossary.md` 各加链接入口 | 用户三.2 |
| R03 | `ai-handoff-template.md` 增加“临时工具位置/清理状态”；`ai-workflow.md` 收束步骤增加“临时工具已删、无 Temp 菜单残留” | 用户三.2 |
| R04 | 存量清单：文件、当前菜单根、建议归属、是否模板部署、是否退役 | 用户四 Phase 1 |
| R05 | Phase 2 才改代码：不移动文件、不删菜单、不加校验器 | 用户四、七 |

非目标（本轮未做）：菜单迁移与退役删除、`EmberMenuPlacementValidator` 新增、模板保存/Bump/部署、提交/推送/发布、消费端工程改动。

## 2. 规范正文与实际改动

规范正文：[tool-placement.md](../../../Packages/com.ember/Documentation~/maintenance/tool-placement.md)。

| 文件 | 改动 |
| --- | --- |
| [tool-placement.md](../../../Packages/com.ember/Documentation~/maintenance/tool-placement.md) | 新增。A 归属=菜单根（含系统菜单例外、`Assets/Create`/`CONTEXT` 顺延、禁止的根）、B 位置=维护方、C 生命周期（退役四删、临时工具三种位置、路径字符串契约）、迁移与退役规则、校验器契约 |
| [business-directory-layout.md](../../../Packages/com.ember/Documentation~/maintenance/business-directory-layout.md) | 菜单段末追加新规范链接（L54） |
| [coding-conventions.md](../../../Packages/com.ember/Documentation~/maintenance/coding-conventions.md) | “程序集划分”追加菜单归属链接（L172） |
| [glossary.md](../../../Packages/com.ember/Documentation~/maintenance/glossary.md) | 新增“工具归属/菜单归属”“临时工具”两条（L55-L56） |
| [ai-handoff-template.md](../../../Packages/com.ember/Documentation~/maintenance/ai-handoff-template.md) | “实际成果与未完成项”新增“临时工具位置 / 清理状态”字段（L65） |
| [ai-workflow.md](../../../Packages/com.ember/Documentation~/maintenance/ai-workflow.md) | 收束步骤 4 追加临时工具删除核对（L123） |

## 3. 存量盘点

### 3.1 统计口径与总量

扫描方式：逐行解析 `.cs`，跳过 `//`、`///`、`////` 注释行，匹配 `[MenuItem("…", …)]` 与 `EmberConditionalMenu.Register("…")`；位置为扫描时的实际行号。

| 范围 | 条目 | 文件数 |
| --- | --- | --- |
| `Packages/com.ember`（含 8 个模板与其 `ParentSnapshot~`） | 187 | — |
| 仓库根 `Assets`（当前编辑模板 visual-novel 的工作副本 + 第三方） | 37 | — |
| 合计 | 224 | 88 |

按菜单根分布（224 条）：

| 根形态 | 条目 | 判定 |
| --- | --- | --- |
| `Ember/…` | 129 | 合规根；分类是否合理另见 3.5 |
| `GameObject/Ember/…` | 36 | 系统菜单 + 归属层，合规 |
| `Assets/Ember/…` | 21 | 系统菜单 + 归属层，合规 |
| `Assets/Create/Ember/…` | 1 | Unity 保留子菜单后顺延归属层，合规 |
| `CONTEXT/<组件类型>/…` | 10 | 缺归属层，历史存量待迁移 |
| `Tools/More Mountains/…` | 26 | 第三方插件自带，不改名 |
| `Window/UniTask Tracker` | 1 | 包内 vendored UniTask，不改动 |

另有已注释掉的 `Burner/…`、`CONTEXT/…`、`Assets/Refresh…` 历史入口若干（如 `UIExtension/Editor/UIExt/` 下），不注册、不计入。

### 3.2 框架包内工具（非模板，34 个文件）

“模板部署”全部为否；“退役”只标实际退役项。下表是 Phase 1 盘点时的菜单根快照；其中 `Ember/Tool` 已在 2026-12-13 的 T05 拆分（见 3.5 与 4.1），当前实际根以第 4 节和规范正文为准。

| # | 文件（相对 `Packages/com.ember/`） | 当前菜单根 | 建议归属 | 模板部署 | 退役/建议动作 |
| --- | --- | --- | --- | --- | --- |
| 1 | `Basic/Editor/BatchRenamerEditor.cs` | `Ember/Tool`、`Assets/Ember`、`GameObject/Ember` | Ember | 否 | 保持 |
| 2 | `Basic/Editor/ColliderHelperEditor.cs` | `Ember/Tool`、`GameObject/Ember` | Ember | 否 | 保持 |
| 3 | `Basic/Editor/ColliderSnapperEditor.cs` | `Ember/Tool`、`GameObject/Ember` | Ember | 否 | 保持 |
| 4 | `Basic/Editor/ConsoleLogExporter.cs` | `Ember/Tool` | Ember | 否 | 保持 |
| 5 | `Basic/Editor/EditorMainWindowTitle.cs` | `Ember/Tool` | Ember | 否 | 保持 |
| 6 | `Basic/Editor/EmberCodeValidator.cs` | `Ember/Tool` | Ember | 否 | 保持 |
| 7 | `Basic/Editor/FontReplacementTool.cs` | `Ember/Tool`、`GameObject/Ember` | Ember | 否 | 保持 |
| 8 | `Basic/Editor/ImageBatchSettingsEditor.cs` | `Ember/Tool`、`Assets/Ember` | Ember | 否 | 保持 |
| 9 | `Basic/Editor/LayoutHelperEditor.cs` | `Ember/Tool`、`GameObject/Ember` | Ember | 否 | 保持 |
| 10 | `Basic/Editor/MissingScriptFinderWindow.cs` | `Ember/Tool`、`GameObject/Ember` | Ember | 否 | 保持 |
| 11 | `Basic/Editor/PrefabApplyTool.cs` | `Ember/Tool`、`GameObject/Ember` | Ember | 否 | 保持 |
| 12 | `Basic/Editor/PrefabReplacerEditor.cs` | `Ember/Tool`、`GameObject/Ember` | Ember | 否 | 保持 |
| 13 | `Basic/Editor/QuickMaintenanceTools.cs` | `Ember/Tool` | Ember | 否 | **退役 1 项**：`Ember/Tool/批量清理脚本未使用引用`（校验器恒 false） |
| 14 | `Basic/Editor/ScriptFinderEditor.cs` | `Ember/Tool`、`Assets/Ember` | Ember | 否 | 保持 |
| 15 | `Basic/Editor/SecondaryTextureBinderTool.cs` | `Ember/Tool` | Ember | 否 | 保持 |
| 16 | `Basic/Editor/ShadowGeneratorTool.cs` | `Ember/Tool`、`GameObject/Ember` | Ember | 否 | 保持 |
| 17 | `Basic/Editor/SpriteBatchImportAndPivotTool.cs` | `Ember/Tool`、`Assets/Ember` | Ember | 否 | 保持 |
| 18 | `Basic/Editor/SpriteFrameFolderReplacerTool.cs` | `Ember/Tool`、`Assets/Ember` | Ember | 否 | 保持 |
| 19 | `BuildPipeline/Editor/EmberBuildSettingsProvider.cs` | `Ember/Build/构建管线`（条件菜单） | Ember | 否 | 保持 |
| 20 | `Core/Editor/EmberSetupWindow.cs` | `Ember/项目中心` | Ember | 否 | 保持 |
| 21 | `FrameworkTools/Editor/EmberSceneQuickOpener.cs` | `Ember/快速打开场景` | Ember | 否 | 保持；可选并入 `Ember/Scene` |
| 22 | `FrameworkTools/Editor/FrameworkSceneToolbarButton.cs` | `Ember/跳转到 FrameworkScene` | Ember | 否 | 保持；可选并入 `Ember/Scene` |
| 23 | `FrameworkTools/Editor/OdinIntegrationTest.cs` | `Ember/Test/Run Odin Integration Test` | Ember | 否 | **建议删除或并入 `Ember/Diagnostics`**（自测入口常驻正式菜单） |
| 24 | `LevelAuthoring/Editor/EmberLevelAccess.cs` | `Ember/Level/2D 关卡工作台`（条件菜单） | Ember | 否 | 保持 |
| 25 | `Resource/Editor/Art/EmberArtResourceWindow.cs` | `Ember/资源/美术与图集管理` | Ember | 否 | 保持 |
| 26 | `SceneUI/Editor/SceneUIDiagnosticsWindow.cs` | `Ember/Diagnostics/Scene UI` | Ember | 否 | 保持 |
| 27 | `Table/Editor/UI/EmberTableEditorWindow.cs` | `Ember/配置表中心` | Ember | 否 | 保持 |
| 28 | `UIExtension/Editor/Localization/EmberLocalizationWindow.cs` | `Ember/多语言中心` | Ember | 否 | 保持 |
| 29 | `UIExtension/Editor/Pages/EUIPrefabManagerWindow.cs` | `Ember/UI/UI 开发中心` | Ember | 否 | 保持 |
| 30 | `UIExtension/Editor/Settings/CSharpLogicImplementationData.cs` | `Assets/Create/Ember/UI`、`Ember/UI` | Ember | 否 | 保持（`Create` 归属层顺延，合规） |
| 31 | `UIExtension/Editor/UIExt/EmberFontSkinWindow.cs` | `Ember/Tool/字体皮肤` | Ember | 否 | 保持；可选并入 `Ember/UI` |
| 32 | `UIExtension/Editor/UIExt/EUIComponentReplaceMenu.cs` | `CONTEXT/Button`、`CONTEXT/Toggle`、`CONTEXT/Image`、`CONTEXT/TextMeshProUGUI` | Ember | 否 | **待迁移**：`CONTEXT/<类型>/Ember/…` |
| 33 | `UniTask/Editor/UniTaskTrackerWindow.cs` | `Window/UniTask Tracker` | 第三方 vendor | 否 | 不改（包内 vendored 源码） |
| 34 | `UPMManager/Editor/EmberUPMManager.cs` | `Ember/UPM Manager` | Ember | 否 | 保持 |

以常量注册、未出现在字面量扫描中的路径：`Ember/FSM/蓝图观察器`（`EmberFsmBlueprintAccess.MenuPath`）、`Ember/Level/房间地图组合`（`EmberRoomGraphService.MenuPath`）、`Ember/引导/引导编辑器`（`GuideEditorMenu.MENU_PATH`，base 与各模板）、`Ember/Player/玩家开发工具`（`PlayerEditorAccess.MENU_PATH`，platformer-2d）。

### 3.3 模板工具（随模板部署到消费端 Assets）

全部为 `Ember` 根，“模板部署”为是。`ParentSnapshot~` 只是父基线副本，注册条目与模板 Assets 相同，不单列。

| 模板 | 文件（相对模板根） | 菜单路径 | 建议归属 | 退役/建议动作 |
| --- | --- | --- | --- | --- |
| base | `Assets/Game/Module/Editor/PlayerDataSaveTools.cs` | `Ember/存档/选择存储配置`、`Ember/存档/查看存储目录` | Ember | 保持（正例） |
| base | `Assets/Game/UI/Editor/UIFoundation/EUISampleSceneAccess.cs` | `Ember/UI/打开公共UI示例场景` | Ember | 保持（正例） |
| base | `Assets/Game/UI/Editor/UIFoundation/SoftGlassUIAuthoringWindow.cs` | `Ember/UI/柔光玻璃制作`（条件菜单） | Ember | 保持（正例） |
| hidden-object | 同 base 三项 | 同 base | Ember | 保持 |
| hidden-object | `Assets/Game/Module/HiddenObject/Editor/HiddenObjectAuthoringWindow.cs` | `Ember/HiddenObject/寻物制作中心`（条件菜单） | Ember | 保持 |
| lane-defense-2d | 同 base 三项 | 同 base | Ember | 保持 |
| lane-defense-2d | `Assets/Game/Module/LaneDefense/Editor/LaneDefenseWorkbench.cs` | `Ember/LaneDefense/塔防开发工具`（条件菜单） | Ember | 保持 |
| platformer-2d | 同 base 三项 | 同 base | Ember | 保持 |
| platformer-2d | `Assets/Game/State/Editor/PlatformerLevelAuthoringAdapter.cs` | `Ember/Level/2D 关卡制作工作台`（条件菜单） | Ember | 保持 |
| source3d-2p5d | 同 base 三项 | 同 base | Ember | 保持 |
| topdown-2d | 同 base 三项 | 同 base | Ember | 保持 |
| topdown-2d | `Assets/Game/Module/LevelAuthoring/Editor/TopdownLevelAdapter.cs` | `Ember/Level/俯视关卡工作台`（条件菜单） | Ember | 保持 |
| topdown-2d | `Assets/Game/Module/Player/Editor/PlayerDevelopmentWindow.cs` | `Ember/Player/玩家开发工具`（条件菜单） | Ember | 保持 |
| topdown-2d | `Assets/Game/Module/Player/Editor/PlayerStarterAssets.cs` | `Ember/Player/创建俯视起点`（条件菜单） | Ember | 保持 |
| ui-game | 同 base 三项 | 同 base | Ember | 保持 |
| visual-novel | 同 base 三项 | 同 base | Ember | 保持 |
| visual-novel | `Assets/Game/Module/Narrative/Editor/NovelFlowExample.cs` | `Ember/Novel/创建日程与子流程示例` | Ember | **待迁移**：分类与同模板其他入口不一致 |
| visual-novel | `Assets/Game/UI/Editor/Narrative/NovelUISkinWindow.cs` | `Ember/视觉小说/UI 皮肤编辑器` | Ember | 保持 |
| visual-novel | `Assets/Game/UI/Editor/Narrative/NovelUiTextKeyBinder.cs` | `Ember/视觉小说/检查 UI 多语言 Key（不改动）` | Ember | 保持 |
| visual-novel | `Assets/Game/UI/Editor/Narrative/NovelSkinImageCatalog.cs` | `Ember/视觉小说/导出皮肤可覆盖图片清单` | Ember | 保持 |
| visual-novel | `Assets/Game/UI/Editor/Narrative/NovelLocalizationEditorPreview.cs` | `Ember/视觉小说/重刷 TMPEx 多语言显示` | Ember | 保持 |

### 3.4 仓库根 `Assets`（当前编辑模板 visual-novel 的工作副本）

11 条 `Ember` 根，均为模板部署工具（是），保存后进入 visual-novel 模板；与 3.3 中 visual-novel 行同源，不重复计为独立工具。

| 文件 | 菜单路径 | 建议归属 | 模板部署 | 退役 |
| --- | --- | --- | --- | --- |
| `Assets/Game/Module/Editor/PlayerDataSaveTools.cs` | `Ember/存档/选择存储配置`、`Ember/存档/查看存储目录` | Ember | 是 | 否 |
| `Assets/Game/Module/Narrative/Editor/NovelFlowExample.cs` | `Ember/Novel/创建日程与子流程示例` | Ember | 是 | 建议迁移分类 |
| `Assets/Game/UI/Editor/UIFoundation/EUISampleSceneAccess.cs` | `Ember/UI/打开公共UI示例场景` | Ember | 是 | 否 |
| `Assets/Game/UI/Editor/Narrative/NovelUISkinWindow.cs` | `Ember/视觉小说/UI 皮肤编辑器` | Ember | 是 | 否 |
| `Assets/Game/UI/Editor/Narrative/NovelUiTextKeyBinder.cs` | `Ember/视觉小说/检查 UI 多语言 Key（不改动）` | Ember | 是 | 否 |
| `Assets/Game/UI/Editor/Narrative/NovelSkinImageCatalog.cs` | `Ember/视觉小说/导出皮肤可覆盖图片清单` | Ember | 是 | 否 |
| `Assets/Game/UI/Editor/Narrative/NovelLocalizationEditorPreview.cs` | `Ember/视觉小说/重刷 TMPEx 多语言显示` | Ember | 是 | 否 |

### 3.5 需要决策的存量与处理结果

| ID | 位置 | 问题 | 处理（2026-12-13） |
| --- | --- | --- | --- |
| T01 | `Basic/Editor/QuickMaintenanceTools.cs` | `[MenuItem(…, true)]` 恒 `false`，永久置灰的退役入口 | **已删除**：菜单、置灰校验器、启动方法、Roslyn 互操作代码与 `_roslynInitialized` 一并移除；Unity 侧确认菜单不存在 |
| T02 | `UIExtension/Editor/UIExt/EUIComponentReplaceMenu.cs` | 10 条 `CONTEXT/<类型>/…` 无归属层 | **已迁移**为 `CONTEXT/<类型>/Ember/…`（Button/Toggle/Image×2/TextMeshProUGUI） |
| T03 | `Templates~`/`Assets` 的 `Ember/Novel/…` | 同一模板内分类 `Novel` 与 `视觉小说` 混用 | **已执行（工作副本）**：`Assets/Game/Module/Narrative/Editor/NovelFlowExample.cs` 改为 `Ember/视觉小说/…`；模板保存/Bump 未执行 |
| T04 | `FrameworkTools/Editor/OdinIntegrationTest.cs` | 自测入口 `Ember/Test/…` 常驻菜单 | **已迁移**为 `Ember/Diagnostics/Odin 集成自检`，行为不变 |
| T05 | `Ember/Tool/*` | 根合规，但 `Tool` 是通用容器而非业务分类 | **已执行**：拆为 `Ember/资源`、`Ember/UI`、`Ember/场景`、`Ember/Diagnostics`、`Ember/维护` 五类，23 个入口同批改路径 |
| T06 | 简报所述“12 个永久置灰 + 4 个 S2 入口” | 仓库内未复现（只有 T01 一个恒 `false` 校验器，`.cs` 中无 `S2` 标识） | 待提供来源；正式规范未写入该数字 |

## 4. Phase 2 执行结果

### 4.1 改动

| 文件 | 改动 |
| --- | --- |
| [EUIComponentReplaceMenu.cs](../../../Packages/com.ember/UIExtension/Editor/UIExt/EUIComponentReplaceMenu.cs) | 10 条菜单改为 `CONTEXT/<类型>/Ember/…`；文件注释补充归属层说明。只改路径字符串，替换逻辑与 Undo/延迟执行不变 |
| [QuickMaintenanceTools.cs](../../../Packages/com.ember/Basic/Editor/QuickMaintenanceTools.cs) | 删除 `Ember/Tool/批量清理脚本未使用引用` 的菜单与恒 false 校验器、`CleanUnusedScriptReferences`、`RemoveUnusedUsingsWithRoslyn`、`Roslyn` 包装类与初始化字段；保留 `清空本地缓存`、`删除项目空文件夹`（530 行删除，其余内容逐字节保留） |
| [OdinIntegrationTest.cs](../../../Packages/com.ember/FrameworkTools/Editor/OdinIntegrationTest.cs) | 菜单 `Ember/Test/Run Odin Integration Test` → `Ember/Diagnostics/Odin 集成自检`，注释同步 |
| [EmberMenuPlacementValidator.cs](../../../Packages/com.ember/Basic/Editor/EmberMenuPlacementValidator.cs) | 新增归属校验器：编译后自动扫描 + 手动入口 `Ember/Diagnostics/校验菜单归属` + 开关 `Ember/Diagnostics/菜单归属自动校验开关`；后续增强为同文件 `const string` 代入判定、跨文件/拼接路径汇总提示、跳过测试目录 |
| 4 处常量入口 | `EmberFsmBlueprintAccess.MenuPath`、`EmberRoomGraphService.MenuPath`、`GuideEditorMenu.MENU_PATH`、`PlayerEditorAccess.MENU_PATH` 现由常量解析覆盖，注入 `Tools/...` 会被报出 |
| `Basic/Editor` 与 `UIExtension/Editor` 下的 20 个工具文件 | T05：`Ember/Tool/*` 拆为 `Ember/资源`、`Ember/UI`、`Ember/场景`、`Ember/Diagnostics`、`Ember/维护` 五类，23 个入口与校验器路径同批更新；只改路径字符串 |
| [NovelFlowExample.cs](../../../Packages/com.ember/Templates~/visual-novel/Assets/Game/Module/Narrative/Editor/NovelFlowExample.cs) | T03：`Ember/Novel/创建日程与子流程示例` → `Ember/视觉小说/创建日程与子流程示例`（工作副本，未保存模板） |
| [font-skins.md](../../../Packages/com.ember/Documentation~/manual/font-skins.md)、[ember-api-reference.md](../../dev/ember-api-reference.md)、[ReadingUILayoutProposal.md](../../../Packages/com.ember/Templates~/visual-novel/Assets/Game/Documentation/visual-novel/ReadingUILayoutProposal.md)、[EmberEditorWindow.cs](../../../Packages/com.ember/Basic/Editor/EmberEditorWindow.cs) | 同步 `字体皮肤` 与菜单路径示例 |
| [tool-placement.md](../../../Packages/com.ember/Documentation~/maintenance/tool-placement.md) | `CONTEXT` 示例改为带归属层；退役条目改为“已处理”正例；校验器章节改为实际实现与开关说明 |
| [editor-tools-test-checklist.md](../../dev/editor-tools-test-checklist.md) | 顶部加 2026-12-13 变更说明；M3 改为五类菜单、Q3 改为维护三件套；Q4-Q7 标不适用；新增 Q11/Q12；导航串同步新分类 |

### 4.2 校验器行为

- 扫描 `[MenuItem("…")]` 与 `EmberConditionalMenu.Register("…")` 字面量；白名单 `Ember`、`Application.productName`、系统菜单归属层、`Assets/Create/Ember`、`CONTEXT/<类型>/Ember`。
- 编译完成自动运行，warning 级，输出路径/文件/行号；0 违规保持静默。手动入口在 0 违规时弹通过提示。
- 排除 `EmberExcludedFolders`（Plugins/ThirdParty/TextMesh Pro/包内 UniTask）与 `ParentSnapshot~`、`AISkills~`、`Documentation~`、`Dependencies~`、`Roslyn~`；同一路径只报一次。
- EditorPrefs `Ember.MenuPlacement.ValidateOnCompile` 控制自动扫描；关闭后手动入口仍可用。

### 4.3 发布状态

1. **模板保存与 Bump**：visual-novel 已保存（4 个差异、0 blocker，operation `65b1f0a2955245e3bb094ddbd0c2f2f0`）并 Bump 到 0.23.10（operation `2f9e8d66ffab47efb9076190e3765f5b`），封存 hash `14d603ce1bf0ba659b38bf54e34c1b32`。
2. **框架声明**：8 个模板均声明 `frameworkVersion` 0.33.0；visual-novel 的父级同步用 `KeepChild` 解决了 1 处既有 `ConflictGuidMismatch`（`EmberFontSkins.asset`），内容未变。
3. **发布**：提交 `790ed46df`（功能）与 `91bc5be73`（版本与声明），annotated `v0.33.0` 已推送；`git ls-remote` 核验 tag peeled commit 与 `refs/heads/main` 同为 `91bc5be73`。
4. **T06**：按用户要求不再跟进“12+4”。

## 5. 验证

| 项 | 方法 | 结果 |
| --- | --- | --- |
| 框架侧编译（Phase 2 首轮） | MCP `refresh_unity`（`scope=all`、`compile=request`，实例 `ember-unity-framework@dfae45d36eab59e6`） | 编译 started `1797093727167` → finished `1797093733086`，域重载 after `1797093740402`；Console 0 error |
| 框架侧编译（T03/T05 后） | 同上 | 编译 started `1797094410324` → finished `1797094418408`，域重载 after `1797094425083`；Console 0 log（含校验器 0 违规） |
| 校验器（迁移前基线） | 编译后自动扫描 | 10 条 `CONTEXT/<类型>` 归属 warning + 汇总 1 条（Button、Toggle、Image×2、TextMeshProUGUI） |
| 校验器（迁移后） | 同一编译路径再次自动扫描 | 0 条（按设计静默） |
| 校验器常量覆盖 | 把 `EmberRoomGraphService.MenuPath` 临时改为 `Tools/Ember/房间地图组合` 后编译 | 报出 1 条不合规且 0 条“无法静态解析”；还原后 0 条 | 证明同文件 const 已参与判定，测试目录不再产生未解析噪音 |
| 菜单注册 | `UnityEditor.Menu.MenuItemExists`（MCP `execute_code`） | `CONTEXT/Image/Ember/…`=True、`CONTEXT/TextMeshProUGUI/Ember/…`=True、`Ember/Diagnostics/Odin 集成自检`=True、`Ember/Diagnostics/校验菜单归属`=True；`CONTEXT/Image/替换为 EUIImageEx`=False、`Ember/Test/Run Odin Integration Test`=False、`Ember/Tool/批量清理脚本未使用引用`=False |
| T05 路径注册 | 同上，逐个核对 23 个迁移入口 | **24/24 新路径 True**（含 T03 的 `Ember/视觉小说/…`）；`Ember/Tool/批量重命名`、`Ember/Tool/字体皮肤`、`Ember/Tool/刷新编辑器标题`、`Ember/Novel/…` 全部 False |
| T05 执行 | `ExecuteMenuItem("Ember/维护/刷新编辑器标题")` | 返回 True，标题刷新动作实际执行 |
| 菜单实际执行 | `EditorApplication.ExecuteMenuItem` | `Ember/Diagnostics/Odin 集成自检` 返回 True，Console 出现 `Odin Integration Test Start` 与程序集/类型检查日志；退役菜单返回 Unity 的 “no menu named …” |
| CONTEXT 执行边界 | 选中带 Image 的临时 GameObject 后 `ExecuteMenuItem` | 返回 False：CONTEXT 菜单依赖 Inspector 上下文，`ExecuteMenuItem` 无法注入 `MenuCommand.context`。只迁移了路径字符串，替换逻辑未改；未在工程场景真实替换，避免改动 FrameworkScene |
| 工程场景 | `EditorSceneManager.GetActiveScene().isDirty` | False；临时 `__MenuPlacementProbe` 已销毁，无残留 |
| 菜单前后对比 | 逐文件解析 `HEAD` 与工作区的菜单属性 | `EUIComponentReplaceMenu` 5 item + 5 validator → 5 + 5（仅路径变化）；`QuickMaintenanceTools` 3 item + 1 validator → 2 + 0（只少退役项）；`OdinIntegrationTest` 1 → 1（改名）；新增校验器 2 个入口。没有工具丢失 |
| 旧路径残留 | `git grep 'CONTEXT/…/替换为'`、`Ember/Test/Run Odin`、`批量清理脚本未使用引用` | 代码中 0；剩余命中仅历史发布说明 `docs/dev/release-0.14.11.md`、测试清单 2026-08-05 历史段落与 CHANGELOG 的变更描述 |
| 独立规则扫描 | 与校验器同规则的脚本，扫 `Packages/com.ember` + `Assets` | 172 条菜单、0 条不合规；根分布 Ember 115 / GameObject 36 / Assets 11 / CONTEXT 10 |
| 文档链接 | 改动 Markdown 的相对链接检查 | 全部可解析 |
| 变更范围 | `git status --porcelain` | 代码/文档改动见第 4.1 节；两处既有 `EUISoftGlass*` prefab 改动未触碰 |

## 6. 未做项与风险

1. **模板保存未做**：T03 的入口改名与 T05 波及的 `ReadingUILayoutProposal.md` 只在 visual-novel 工作副本，`Templates~`/`ParentSnapshot~` 未动；需项目中心保存后才进入模板，Bump/部署另需授权。
2. **消费端升级后才可见**：`CONTEXT`、`Ember/Diagnostics`、五类菜单的路径变化要经过框架发布和消费项目升级才到消费端。
3. **旧路径引用**：历史发布说明、测试清单历史段落与 CHANGELOG 保留旧路径；Skill/验收脚本未引用，已用全量扫描核对。
4. **shell 写权限**：本会话 shell 不能创建/删除/移动文件，也不能写 `.git`（`index.lock` 权限拒绝），因此 Roslyn~ 的 DLL 未删、提交需用户执行；`_probe.md` 与 `probe.txt` 已在 Phase 2 前由用户删除。
5. **校验器覆盖边界**：常量/变量拼接的菜单路径不在静态扫描内（目前 4 处：FSM 蓝图、房间地图、引导编辑器、玩家开发工具），迁移时仍需人工 grep；Unity `ExecuteMenuItem` 不能验证 CONTEXT 菜单的实际点击路径。
6. **T06**：按用户要求不再跟进“12+4”。

## 7. 授权边界

- 已授权：Phase 1 文档与盘点；Phase 2 的 `CONTEXT` 迁移、T01 退役、T04 迁移、T05 菜单拆分、T03 模板入口改名、校验器新增与相关文档更新；Unity MCP 编译与菜单验证。
- 未授权且未执行：模板保存/Bump/部署、提交/推送/tag/发布、消费端改动。


## 8. 发布结果

- 版本：com.ember 0.33.0；visual-novel 0.23.10；其余 7 个模板内容不变、兼容声明升 0.33.0。
- 发布声明：`Dependencies~/release-0.33.0.json`、`manifest-0.33.0.json`；技能 14 项、bundle `56d393f4892452d566a77c7de73474b2a4caa420`。
- 检查：共享二进制 PASS、字体配置 PASS、技能 bundle `Verified 14 bundled framework skills, 38 files`。
- 远端：`refs/heads/main` = `91bc5be7368c3e8abf20b4b6388e4f6cdb0f7c0b`，`v0.33.0^{}` 同点。
- 未验证：消费端升级、全量测试、PlayMode、Player 构建、CONTEXT 菜单真实点击。
