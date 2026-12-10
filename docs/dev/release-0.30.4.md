# Ember 0.30.4 发布说明

2026-12-11（Asia/Shanghai），基线 v0.30.3。本版是**模板内容补丁**：把全部八个正式模板的项目可写字体副本从 `<源GUID>/<字体>.asset` 迁移为扁平 `EmberGenerated/<字体>.asset`，并把身份改由 `Importer.userData = ember-font:<源GUID>` 承载。框架运行时代码、第三方依赖与技能 bundle 均不变；兼容声明仍为 0.30.0。正式发布身份以 origin/main 与 annotated `v0.30.4` 的 peeled commit 一致为准；候选准备不等于已提交或推送。

## 背景

0.30.0 已把字体生成规则改为扁平目录，但当时只重新封存了 hidden-object，其余模板的旧布局字库“只做只读审计、未批量迁移”，发布说明也明确“升级不会自动改写已部署工程的字体资源”。结果就是从这些模板部署出来的消费项目仍然是 `EmberGenerated/<GUID>/<字体>.asset`，与现行生成规则不一致，后续再跑一次字体生成才会懒迁移。

## 本版内容

八个模板统一迁移并重新封存：

| 模板 | 迁移前 | 迁移后 | 父级 |
| --- | --- | --- | --- |
| base | 0.13.6 | **0.13.7** | — |
| ui-game | 0.3.7 | **0.3.8** | base 0.13.7 |
| hidden-object | 0.1.5 | **0.1.6** | ui-game 0.3.8 |
| lane-defense-2d | 0.2.5 | **0.2.6** | base 0.13.7 |
| platformer-2d | 0.14.5 | **0.14.6** | base 0.13.7 |
| source3d-2p5d | 0.7.7 | **0.7.8** | base 0.13.7 |
| topdown-2d | 0.2.5 | **0.2.6** | base 0.13.7 |
| visual-novel | 0.23.6 | **0.23.7** | base 0.13.7 |

迁移方式是项目中心正式流程：加载模板 → 在项目 `Assets` 执行 `EmberWritableFonts.EnsureProjectFonts`（内部 `AssetDatabase.MoveAsset` + 写身份标记）→ 保存 → Bump patch；派生模板用父同步。**字体资源 GUID 全部保持不变**，所以 `EmberFontSkins.asset`、Prefab 与场景引用都不需要改，8 个模板与工程编辑副本的字体引用 missing = 0。

## 冲突与例外处置

- 父同步分类器先判 GUID、再判改动来源，模板间既有的目录/资源 GUID 分歧会以 `ConflictGuidMismatch` 出现。目录与皮肤库（`Game/Generated`、`Game/Generated/FontSkins`、`Game/UI/Runtime/Module`、`.../Config/FontSkins`、`EmberFontSkins.asset`、`.../UI/Common/Fonts`）一律 `KeepChild`，保留各模板自己的文件夹 GUID 与 5 套皮肤配置；只有旧布局字体路径（visual-novel 的 2 个、lane-defense-2d 的 3 个）用 `AcceptParent`，丢弃的只是 TMP 重序列化字节差异。
- `scene_restore` 一度被 `scene_business_changed` 阻断：Unity 导入时给 3 个空夹具目录自动生成 15 个 `.meta`，改变了业务指纹。经项目作者明确授权，暂停 AutoRefresh、把这批 meta 临时隔离、完成 `scene_restore` 后原样恢复；未修改门禁、journal 或 hash。
- 这 15 个空目录 meta 随 base 模板一起封存并同步到各子模板；它们是空目录的 meta，没有资源引用。

## 验证

- 回归：`Ember.UI.Tests.EmberWritableFontsTests` 全量 13/13 通过（job `a1ed7a6da91f4e6cbd048f7d21bc5cec`，79.6 秒）。
- 模板真实性：八个模板 `contentHash == versionedContentHash`；七个派生模板 `parentVersion`/`parentContentHash` 与新父一致；`Templates~` 与 `ParentSnapshot~` 全量扫描遗留 GUID 目录 = 0。
- 引用完整性：八个模板与工程 `Assets` 的 `EmberFontSkins.asset` 字体引用 missing = 0。
- 编译：本轮无 C#、程序集或代码生成改动；各次模板 Load 的 journal 记录 `compileStatus=completed_observed`，最终 `read_console(error)` 为 0 条。
- 未验证：消费项目 Call Me Heartless 的升级与实机表现、完整 EditMode/PlayMode 全量、Player 构建。以上不因本候选准备或本地验证而视为通过。

## 内容版本与依赖

第三方依赖集、技能源与训练 bundle 沿用 0.30.3（bundle source commit `d3e0439b`），仅框架自身 tag 变为 `v0.30.4`；完整清单见 `Dependencies~/release-0.30.4.json` 与 `manifest-0.30.4.json`。

## 消费项目影响

- **新部署**：部署新模板得到的项目直接是扁平字库与 `ember-font:` 身份，不再出现 GUID 目录。
- **已部署项目**：升级框架不会改写已有字体资源，旧布局仍然保留；需要执行一次「Ember → Tool → 字体皮肤 → 保存并生成枚举」（或等价生成入口）触发懒迁移，或用项目中心补丁部署新模板。
- 迁移保持 GUID，因此既有字体引用、皮肤库与本地定制不会因目录改名而断链。
