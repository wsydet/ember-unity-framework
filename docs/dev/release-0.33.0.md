# Ember 0.33.0 发布说明（候选）

2026-12-13（Asia/Shanghai），基线 v0.32.1。本版是**框架 minor**：新增编辑器工具归属与临时工具规范并按其盘点、迁移菜单根；退役永久置灰入口；新增菜单归属校验器；移除 Roslyn 互操作的 4 个 DLL 与相关代码；visual-novel 模板升 0.23.10。正式发布身份以 `origin/main` 与 annotated `v0.33.0` 的 peeled commit 一致为准；本文件记录的是候选准备，不等于已提交或已推送。

## 范围

| 类别 | 内容 |
| --- | --- |
| 规范 | 新增 `Documentation~/maintenance/tool-placement.md`：归属=菜单根（`Ember/…` 或项目名，系统菜单需归属层）、位置=维护方、生命周期（退役四删、临时工具位置、路径字符串契约）；`business-directory-layout`、`coding-conventions`、`glossary`、`ai-handoff-template`、`ai-workflow` 补入口与字段 |
| 菜单迁移 | `CONTEXT/<类型>/…` → `CONTEXT/<类型>/Ember/…`（10 条）；`Ember/Test/Run Odin Integration Test` → `Ember/Diagnostics/Odin 集成自检`；`Ember/Tool/*` 拆为 `Ember/资源`、`Ember/UI`、`Ember/场景`、`Ember/Diagnostics`、`Ember/维护`（23 个入口） |
| 退役 | `Ember/Tool/批量清理脚本未使用引用` 的菜单、恒 `false` 校验器、启动方法与 Roslyn 互操作代码；`Basic/Editor/Roslyn~` 下 4 个 DLL（约 11.4 MB，LFS） |
| 校验器 | 新增 `EmberMenuPlacementValidator`：字符串字面量与同文件 `const string` 直接判定，跨文件/拼接路径汇总提示；白名单 `Ember`/`Application.productName`/系统菜单归属层/`Assets/Create/Ember`/`CONTEXT/<类型>/Ember`；手动入口 `Ember/Diagnostics/校验菜单归属` 与自动校验开关 |
| 模板 | visual-novel 0.23.10：`Ember/Novel/…` 归一为 `Ember/视觉小说/…`，字体皮肤文档路径更新；同批保存两处既有 `EUISoftGlassGM*` prefab 本地改动。其余模板内容与版本不变 |

## 验证

- Unity 6000.5.4f1，MCP 实例 `ember-unity-framework@dfae45d36eab59e6`。
- 编译：`refresh_unity`（`scope=all`、`compile=request`）完成编译与域重载；Console 0 error，仅有既有 `CS0105`（`EmberLevelAuthoringTests.cs` 重复 using，文件未改动）。
- 校验器：迁移前自动扫描报 10 条 `CONTEXT` 归属 warning；迁移后 0 条。把 `EmberRoomGraphService.MenuPath` 临时改成 `Tools/Ember/房间地图组合` 可报出 1 条且 0 条未解析，还原后 0 条。
- 菜单注册：`UnityEditor.Menu.MenuItemExists` 核对 24/24 新路径为 True，`Ember/Tool/批量重命名`、`Ember/Tool/字体皮肤`、`Ember/Tool/刷新编辑器标题`、`Ember/Novel/…` 全为 False。
- 执行：`Ember/Diagnostics/Odin 集成自检` 实际运行并输出检查日志；`Ember/维护/刷新编辑器标题` 返回 True。
- 模板：保存预览 4 个差异文件、0 blocker，operation `65b1f0a2955245e3bb094ddbd0c2f2f0` completed；Bump operation `2f9e8d66ffab47efb9076190e3765f5b` completed，visual-novel 0.23.10 的 `contentHash`=`versionedContentHash`=`14d603ce1bf0ba659b38bf54e34c1b32`。

## 支持边界与未验证

- 菜单路径是用户可见契约：`CONTEXT` 多一层、`Ember/Tool` 拆分、`Ember/Test` 更名，旧路径不再存在；依赖旧路径的本地脚本需同步。
- 消费端要等框架发布与项目升级后才看到新路径；框架侧验证不代表 Windward 已生效。
- `CONTEXT` 菜单依赖 Inspector 上下文，`ExecuteMenuItem` 无法注入 `MenuCommand.context`，本轮未在工程场景真实点击替换；替换逻辑本身未改。
- 未执行全量测试、PlayMode、Player 构建。
- 模板兼容声明：8 个模板均声明 `frameworkVersion` 0.33.0；visual-novel 的父级同步用 `KeepChild` 解决了 1 处既有 `ConflictGuidMismatch`（`EmberFontSkins.asset`），内容未变。

## 提交与发布

- 提交：`790ed46df`（工具归属与校验器）、`91bc5be73`（版本、模板保存/Bump 与发布声明）；annotated `v0.33.0` 指向 `91bc5be73`。
- 远端核验：`refs/heads/main` 与 `refs/tags/v0.33.0^{}` 在发布时为 `91bc5be73`。
- 发布声明：`Packages/com.ember/Dependencies~/release-0.33.0.json` 与 `manifest-0.33.0.json` 已生成（技能 14 项，bundle `56d393f4892452d566a77c7de73474b2a4caa420`）。
- 技能目录自 0.32.1 起因 `ember-solution-design` → `ember-dev-workflow` 改名而与基线不同，发布声明按当前 catalog 手工重建并经检查脚本复核。
