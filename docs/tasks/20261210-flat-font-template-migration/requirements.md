# 20261210 字体扁平布局模板重封存

- 任务 ID：`20261210-flat-font-template-migration`
- 模式：简化模式（当前对话完成需求、实施、自检与收束；原因：本会话无 `create_thread`/`wait_threads`，无法自动调度完整模式阶段对话）
- 选择来源：用户在 2026-12-10 对话中选择“框架端根治：迁移框架工程 Assets 的旧布局 + 重封存模板”与“保存 + Bump（patch）”
- 验收地点：框架侧本地验证 + 用户自行在消费端（Call-Me-Heartless）验收；消费端动作不在本任务执行

## 需求

- R01 0.30.0 起字体输出规则为扁平目录 `EmberGenerated/<源字体文件名>.asset`，身份写入 `Importer.userData = ember-font:<源GUID>`；本任务让框架工程自身与全部正式模板字库符合该规则。
- R02 模板字库只能经项目中心“加载 → 修改项目 Assets → 保存 → 显式 Bump”落盘；不得直接改 `Templates~`、`ParentSnapshot~` 或手改版本/hash。
- R03 迁移保持字体 GUID 不变，`EmberFontSkins.asset`、Prefab 与场景引用不断。
- R04 父先子后：base 先封存，再父同步派生模板；ui-game 之后才是 hidden-object。
- R05 各模板 Bump 使用 patch 位（base 0.13.6→0.13.7 等）。
- R06 不执行消费端改动、提交、发布与消费升级（另有授权边界）。

## 验收标准

- AC01 8 个模板的 `Templates~/*/Assets/GameResource/Resources/UI/Common/Fonts/EmberGenerated` 下不再存在 32 位 GUID 目录，字体资产为扁平文件名，`*.asset.meta` 的 `userData` 为 `ember-font:<源GUID>`。
- AC02 8 个模板 `template.json` 的 `version` 按 patch 递增，且 `contentHash == versionedContentHash`（已封存）。
- AC03 各模板 `EmberFontSkins.asset` 引用的字体 GUID 仍可解析到实际资产，无丢失引用。
- AC04 派生模板 `parentVersion`/`parentContentHash` 与父模板新版本一致，`ParentSnapshot~` 与父内容同步且无残留旧布局路径。
- AC05 Unity 侧编译/域重载完成且 Console 无新增错误（本轮无 C# 改动时记录实际影响与 not_required 依据）。

## 基线

- 框架包版本 0.30.3；Unity 6000.5.4f1。
- 任务开始前工作区仅有 9 个字体 `.asset` 的 Unity 重序列化改动（`git status` 可核），无其他未提交改动。
- 当前编辑模板：visual-novel 0.23.6（`Assets/Editor/EmberEditingTemplate.json`）。
