# 自检与验收结果（简化模式）

- 来源：当前对话自检（非独立验收），2026-12-11 00:35 左右完成
- 环境：框架工程 `G:\d.UnityProject\ember-unity-framework`，Unity 6000.5.4f1，com.ember 0.30.3

| AC | 结果 | 证据 |
| --- | --- | --- |
| AC01 8 个模板字库无 GUID 目录、扁平命名、`userData: ember-font:<源GUID>` | 通过 | `Templates~/*/Assets/.../EmberGenerated` 与 7 个 `ParentSnapshot~` 全量扫描：遗留 GUID 目录 **0**；每个模板 8 个扁平 `.asset`；base 抽样 meta `userData: ember-font:521ea884…`、`ember-font:f828d1b2…` 等 8 项全部正确 |
| AC02 版本按 patch 递增且已封存（`contentHash == versionedContentHash`） | 通过 | base 0.13.7、ui-game 0.3.8、hidden-object 0.1.6、lane-defense-2d 0.2.6、platformer-2d 0.14.6、source3d-2p5d 0.7.8、topdown-2d 0.2.6、visual-novel 0.23.7；8 个 `template.json` 均 sealed=True |
| AC03 皮肤库引用不断（GUID 可解析） | 通过 | 8 个模板的 `EmberFontSkins.asset`：字体引用各 6 项，missing=0；工程 Assets 侧同为 6 项 missing=0；迁移后副本 GUID 未变（如 `a960c073…` NovelSerif） |
| AC04 派生模板父基线与父内容一致、快照无旧布局 | 通过 | 7 个派生模板 `parentVersion=0.13.7`/`parentContentHash=7a107f0c…`（hidden-object 指向 ui-game 0.3.8 且匹配）；7 个 `ParentSnapshot~` 均 `guidDirs=0 flat=8` |
| AC05 本轮 Unity 编译/域重载与 Console | 通过（按实际影响） | 本轮无 C#、程序集或代码生成改动；模板 Load 各自触发导入与域重载，相关 journal 记录 `compileStatus=completed_observed`；最终 `read_console(error)` 返回 0 条；字体相关 EditMode `Ember.UI.Tests.EmberWritableFontsTests` **13/13 通过**（job `a1ed7a6da91f4e6cbd048f7d21bc5cec`，79.6s） |

## 工作区变化范围

`git status` 共 746 项，全部落在预期范围：

- `Packages/com.ember/Templates~`：698 项（8 个模板的字体删增 + `template.json` + 15 个空目录 meta，含 7 个 `ParentSnapshot~`）
- `Assets`：47 项（工程编辑副本 visual-novel 的字体重命名与 9 个 `.asset` 重序列化）
- `docs/tasks/20261210-flat-font-template-migration/`：本任务记录

无 `.utmp`、包清单、ProjectSettings 或其他业务文件被意外改动。

## 证据位置

- 项目中心 journal：`.utmp/ember-project-operations/operations/`（含 `History~/` 修订）
- 预览记录：`.utmp/ember-project-operations/previews/`
- 例外授权时的 15 个 meta 备份：`.utmp/font-flat-20261210/meta-backup/`（含 `manifest.txt`）
- 本次驱动脚本：`.utmp/mcp/`（`cycle.ps1`、`fire.ps1`、`cs/*.txt`、`req/*.json`）

## 限制与未覆盖

- 已发布 **0.30.4**：提交 `63c1f0561`、annotated tag `v0.30.4`，`origin/main` 与 tag peeled commit 均为该提交（`git ls-remote` 已核）。
- 未做消费端 `Call-Me-Heartless` 验证：按用户要求由其在消费端自行迁移与验收。
- hidden-object 的 `parent_sync` 曾返回 `committed_postprocess_failed`（Editor 元数据在构建期间变化）；复跑预览为 `no_change`，确认文件已提交且幂等，未重放事务。
- `scene_restore` 曾因 Unity 自动生成的 15 个空目录 meta 触发 `scene_business_changed`；已按用户明确授权做一次性临时隔离，事后原样恢复并重新启用 AutoRefresh。
- 未验证：完整 EditMode/PlayMode 全量、消费项目实机表现、Player 构建；Unity 进程内的 `GetFrameworkVersion()` 在发布前仍读到 0.30.3 缓存值（PackageInfo 缓存需下次域重载刷新，不影响 package.json 与发布元数据）。
