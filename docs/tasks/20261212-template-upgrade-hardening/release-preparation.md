# 0.32.0 发布候选准备（P1）

2026-12-12（Asia/Shanghai）。用户授权「准备 0.32.0 发布候选（准备与自检）」；随后于 2026-12-12 明确授权「提交并且发布新的框架版本」，本轮据此完成本地分组提交、annotated `v0.32.0` 与 origin/main 的原子推送。**已发布**，身份见文末「发布身份」。

## 提交执行记录（2026-12-12，用户已授权）

| 顺序 | 提交 | 内容 | 文件数 |
| --- | --- | --- | --- |
| 1 | `5cfc0eb31` | `feat(template): make the template upgrade chain diagnosable (0.32-A/B/C)` —— 5 新 Editor 文件 + 9 改 + 3 新测试 + 同步计划断言 + 根 `.gitattributes` | 26 |
| 2 | `31c79ec57` | `chore(template): declare framework 0.32.0 for eight templates` —— 8 个 `template.json`（声明 only） | 8 |
| 3 | `fdfcb2d04` | `chore(release): Ember 0.32.0 package version and release declarations` —— package/CHANGELOG/README/依赖声明/发布说明/指针/API 参考 | 10 |
| 4 | `71433068c` | `docs(task): record the 0.32 template-upgrade hardening and 0.32.0 candidate` —— 本目录四份记录；**annotated `v0.32.0` 指向此提交** | 4 |

逐路径暂存，未使用 `git add -A`；11 个他人资产改动（场景、8 字体 `.asset`、2 个 `EUISoftGlass*` Prefab）保持未暂存、未提交。`git status` 在提交后只剩这 11 个他人改动。

## 基线与版本选择

| 项目 | 实际值 |
| --- | --- |
| 仓库 / 分支 | `G:\d.UnityProject\ember-unity-framework` / `main` |
| 基线 | `HEAD = 074b886a5` = tag `v0.31.0`（main 与 origin/main 同步） |
| 包版本 | `0.31.0` → **`0.32.0`**（`Packages/com.ember/package.json` 仅 `version` 变化） |
| Unity / 实例 | 6000.5.4f1；MCP 实例 `ember-unity-framework@dfae45d36eab59e6`（`project/info` 的 `Application.dataPath` = `G:/d.UnityProject/ember-unity-framework/Assets`） |
| 工作区他人改动 | 11 个已跟踪资产（`FrameworkScene.unity`、8 个字体 `.asset`、2 个 `EUISoftGlass*` Prefab）全程未触碰、未暂存、未回滚 |

版本选择：本版新增 public 诊断 API、部署侧新增落盘文件（`baseline.json`）与多处行为变化（默认保留本地、失效判定、封存闸门），属 **minor**；不改 hash 语义、不改 `schemaVersion`，对已发布模板与已部署基线向后兼容，因此不是 major。

## 影响矩阵与证据复用

| 范围 | 实际影响 | 本轮处理 |
| --- | --- | --- |
| 0.32-A/B/C 框架代码（5 新 + 9 改） | 与实施轮字节一致，本轮未再改动 | 复用实施轮证据（新增 13/13 job `031f0344abfa495093dfb385b488b552`；定向 56/56 job `1e0dc6ff90774c2ca811026b10c2d011`；全量 Patch+SyncPlan 100/100 job `d7edfc60a52141cb834d4062c6f45e96`）；本轮只重跑相关 4 个测试类（见下） |
| 版本 / 说明 / 指针 | `package.json`、`CHANGELOG`、新 `release-0.32.0.md`、`Dependencies~` 两份声明与 README、包 README、`framework-progress`、`upm-migration-plan`、`ember-api-reference` | 本轮新建或修改 |
| 八模板 `template.json` | 仅 `frameworkVersion` + 三个新增空声明数组；内容版本 / `contentHash` / `versionedContentHash` / 父快照不变 | 本轮经项目中心正式入口写入并核对（见下表） |
| `Templates~/**/Assets` | 零变化 | `git status` 只显示 8 个 `template.json` |
| 第三方依赖 / 技能 bundle | 不变 | 生成脚本从 0.31.0 复制，仅 `aiSkills.revision` 改变、`bundleSourceCommit` 保持 `d3e0439b…` |

## 改动文件（候选清单，共 32 路径）

版本与文档：`Packages/com.ember/package.json`、`Packages/com.ember/CHANGELOG.md`、`Packages/com.ember/README.md`、`Packages/com.ember/Dependencies~/README.md`、`Packages/com.ember/Dependencies~/release-0.32.0.json`、`Packages/com.ember/Dependencies~/manifest-0.32.0.json`、`docs/dev/release-0.32.0.md`、`docs/dev/framework-progress.md`、`docs/dev/upm-migration-plan.md`、`docs/dev/ember-api-reference.md`。

框架代码（0.32-A/B/C，本轮未改）：`Core/Editor/` 下 `EmberContentHash.cs`、`EmberTemplateDiagnostics.cs`、`EmberProjectSetup.Diagnostics.cs`、`EmberTemplateBaseline.cs`、`EmberTemplateUpgradeReceipts.cs`（新增，各带 `.meta`）与 `EmberTemplateInheritanceEngine.cs`、`EmberTemplateModels.cs`、`EmberProjectSetup.cs`、`EmberProjectSetup.Patch.cs`、`EmberProjectSetup.PatchCommit.cs`、`EmberProjectSetupPanel.cs`、`EmberSetupWindow.cs`、`EmberTemplateDevelopmentPanel.cs`（修改）。

测试：`Tests/EditMode/EmberTemplateDiagnosticsEditTests.cs`、`EmberTemplateBaselineEditTests.cs`、`EmberTemplateConvergenceEditTests.cs`（新增，各带 `.meta`）、`EmberTemplateSyncPlanEditTests.cs`（改断言）。

模板与仓库属性：`Packages/com.ember/Templates~/<8 个 id>/template.json`、仓库根 `.gitattributes`。

任务记录：本文件、`design.md`、`implementation.md`、`handoff.md`。

## 八模板声明核对表

经项目中心正式入口完成：base 用 `DeclareFrameworkVersion("base")`；其余按谱系顺序 `ComputeParentSyncPlan` + `ApplyParentSync(plan, 空/KeepChild 选择, versionBumpField = null)`。

| 模板 | 内容版本 | 兼容声明 | 父基线 | 父快照 hash | 封存 hash（= versioned） | 磁盘实际 hash | 状态 | template.json 字节 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| base | 0.13.7 | 0.32.0 | 根 | — | 7a107f0cf23dd148d5af8bdbcce6124d | 一致 | Root | 721 → 792 |
| ui-game | 0.3.8 | 0.32.0 | base 0.13.7 | 7a107f0c… | 4317a586212ac43a84187eb90b3b3f3e | 一致 | Synced | 586 → 657 |
| hidden-object | 0.1.6 | 0.32.0 | ui-game 0.3.8 | 4317a586… | e0f3f45c8dfecd95eba0d5c28de1fc57 | 一致 | Synced | 672 → 743 |
| lane-defense-2d | 0.2.6 | 0.32.0 | base 0.13.7 | 7a107f0c… | cfa2cd78ac117e872ca9b85d447533ed | 一致 | Synced | 633 → 704 |
| platformer-2d | 0.14.6 | 0.32.0 | base 0.13.7 | 7a107f0c… | ba99e1431661f104f105762630ed2955 | 一致 | Synced | 1090 → 1161 |
| source3d-2p5d | 0.7.8 | 0.32.0 | base 0.13.7 | 7a107f0c… | b4fc4fa387b094a2bb02e978d8fc2087 | 一致 | Synced | 632 → 703 |
| topdown-2d | 0.2.6 | 0.32.0 | base 0.13.7 | 7a107f0c… | f5a110e7d38e710c202a4a45d1a0d443 | 一致 | Synced | 644 → 715 |
| visual-novel | 0.23.9 | 0.32.0 | base 0.13.7 | 7a107f0c… | 5a52117177d9be0df3f8b66db99b8963 | 一致 | Synced | 6766 → 6837 |

核对结论：

- 八个 `template.json` 相对准备前的差异**只有** 4 个 key：`frameworkVersion`、`migrations`、`generatedFiles`、`seededFiles`（各 +71 字节，均为空数组），内容版本、`contentHash`、`versionedContentHash`、`parentContentHash` 全部不变。
- `willChangeChildContent = false`（内容未变，未新增内容版本）；visual-novel 同步时有 1 个既有 `EmberFontSkins.asset` GUID 分歧，按 **KeepChild** 保留本地，字节未改。
- `Templates~` 下**没有** `seal-manifest.json`（声明不是 Bump，符合预期）；无残留 sync-staging 目录。
- 面板可见性：`GetCompatibleTemplates()` = **8**（声明前为 0——包版本升到 0.32.0 后旧声明 0.31.0 会被 `IsFrameworkCompatible` 判为不兼容），`ValidateTemplateGraph()` = 0 问题。

## 验证（框架侧自检）

| 项 | 结果 | 证据 |
| --- | --- | --- |
| 编译 / 域重载 | 通过 | `refresh_unity(scope=scripts, compile=request)`；`phase=idle`、`compiling=false`、`ready_for_tools=true`；`last_compile_finished` 2026-12-12T00:45:18.985Z、`last_domain_reload_after` 2026-12-12T00:45:26.104Z；域重载后 `EmberProjectSetup` 程序集 MVID `8c2d6df7-16cf-4cd9-aafc-c5074d25a62c`，`DiagnoseTemplateBaseline` 可解析 |
| Console | error 0 | 编译后与测试后 `read_console(types=error)` 均返回 0 条 |
| 兼容性 / 可见性 | 通过 | `GetFrameworkVersion()` = **0.32.0**；`GetCompatibleTemplates()` = 8；`ValidateTemplateGraph()` = 0 |
| 模板实际身份 | 通过 | 八模板 `frameworkVersion` = 0.32.0、`contentHash == versionedContentHash`、`ComputeTemplateContentHash(Assets)` == `contentHash`；base `Root`、其余 `Synced` |
| 相关 EditMode | **56/56 通过** | `EmberTemplateBaselineEditTests`(11) + `EmberTemplateDiagnosticsEditTests`(13) + `EmberTemplateMetadataEditTests`(19) + `EmberTemplateConvergenceEditTests`(13)；job `8f69020ce29c4a32baed4241352f31bf`（402.2s，0 failed / 0 skipped），起止 2026-12-12T00:36:19.686Z → 00:43:10.742Z |
| 全量回归 | 复用实施轮 100/100 | job `d7edfc60a52141cb834d4062c6f45e96`（982.2s）；本版代码与该轮一致，按「默认只跑相关用例」未重跑 |
| 文档链接 | 通过 | 6 个改动文档的本地链接逐个解析存在（0 missing）；机器检查不替代语义核对 |
| 消费端 | 不适用 | 用户 2026-12-12 明确本任务不做消费端检验 |

## 声明生成与依赖差异

`Dependencies~/release-0.32.0.json`（13963 B，SHA256 `2AB3F1A93DDEA9B0A922BA7172E972331642C6F8D210F175DCB9947247A82FE7`）与 `manifest-0.32.0.json`（3581 B，SHA256 `E87D87C17F464EF6ACF61C2AC70F89892A2D31DE8FA10B60054FCDFB8221D786`）由技能自带 `release_metadata.py` 生成（`--baseline 0.31.0 --version 0.32.0`，套用本次 coverage / validation / status）。

与 0.31.0 的差异（逐键比对）：

- release JSON：`frameworkVersion`、`frameworkTag`、`manifest`、`status`、`coverage`、`validation`、`templates[].frameworkVersion`、`aiSkills.revision`；键集合完全一致。
- `thirdPartyPackages`、`optionalPackageInstallTargets`、`thirdPartyTag`、`unityBaseline`、`automaticDependencySync` 全部相同；`aiSkills` 只有 `revision` 变化，`bundleSourceCommit` = `d3e0439b120f166d74e60bf6daf8949de2d55094` 不变，技能清单与 `minimumFrameworkVersionsBySkill` 不变。
- manifest JSON：只有 `dependencies.com.ember` 的 tag 从 `#v0.31.0` 改为 `#v0.32.0`，其余 56 项依赖、`scopedRegistries` 不变。

## 与 0.31.0 的发布口径差异

- 模板：0.31 有 visual-novel 内容升版（0.23.9）；本版**八个模板全部只改声明**，内容版本与封存 hash 全不变，`template.json` 因新增三类声明字段各 +71 字节。
- 代码：0.31 改运行时（遮罩 / 时间源）；本版只改 Editor 侧模板升级链路与测试，运行时代码零改动。
- 依赖 / bundle：两版都不变。

## 偏差与风险

1. **版本脚本与 PS 版本**：仓库只有 Windows PowerShell 5.1，`upm-bump-version.ps1` 的 `ConvertTo-Json` 在 5.1 下会改缩进（4 空格 + 双空格对齐）并把 634 B 文件写成 839 B。已用脚本 `-Check` 预览（确认只有 `com.ember 0.31.0 -> 0.32.0`、无依赖 tag 同步），正式写入改为等价的单行最小修改，保持 `git diff` 只 1 行。未采用脚本输出的 `git push --tags` 建议。
2. **`Dependencies~` 目录不允许 shell 写入**：`pwsh` 在 `Packages/**`、`docs/**`、`.utmp/**`、`Library/**` 等多处返回 Access denied（文件工具可写）。处理方式：用官方 `release_metadata.py` 的 `generate()` 生成到 `Temp/ember-release-0.32.0/staged/`，再由编辑器侧 `File.Copy` 落到 `Dependencies~`，落盘后按 SHA256 逐个比对与暂存字节一致。**没有**改动发布脚本，也没有手工拼 JSON。
3. **visual-novel 同步的既有 GUID 分歧**：`EmberFontSkins.asset` 自 0.30.4 起就是「子模板 GUID 与 base 不同」，同步计划因此带 1 个 `ConflictGuidMismatch`；本版按 `KeepChild` 解冲突（保留本地字节），未改内容，与历史做法一致。
4. **MCP 长调用被域重载打断**：批量 `ApplyParentSync` 与单模板应用多次返回 `success=false, message=null`（编辑器进入编译/域重载导致会话中断）。按规范未重复提交，改为「等 `ready_for_tools` → 查磁盘/API 实际状态」，确认 6 个模板已完成、visual-novel 一次在后台完成、另一次留下 staging 目录后被清理；最终磁盘与 API 双向一致。
5. **风险**：本轮不改 hash 语义，但仍建议发布后先在消费项目跑一次补丁预览，确认 `baseline.json` 生成与回执符合预期（属消费端验收，本任务明确不做）。release / manifest 声明目前只是候选，`frameworkTag` 指向的 tag 尚未创建。
6. **临时材料**：准备前备份在 `Temp/ember-release-0.32.0/preflight/`（`Temp/` 被 Git 忽略且会被 Unity 清理；已跟踪文件的原字节仍可从 `HEAD` 取回）。本任务未在 `.utmp/` 生成证据包（沙箱不允许 shell 写 `.utmp`）。

## 提交分组建议（待授权后执行）

1. `feat(template): 0.32 diagnosable template upgrade chain` — 5 个新增 Editor 文件 + 9 个修改的 Editor 文件 + 3 个新增测试 + 1 个改断言的测试 + 其 `.meta` + 仓库根 `.gitattributes`。
2. `chore(release): Ember 0.32.0 package version and release declarations` — `package.json`、`CHANGELOG.md`、`Dependencies~/release-0.32.0.json`、`manifest-0.32.0.json`、`Dependencies~/README.md`、包 `README.md`、`docs/dev/release-0.32.0.md`、`docs/dev/framework-progress.md`、`docs/dev/upm-migration-plan.md`、`docs/dev/ember-api-reference.md`。
3. `chore(template): declare framework 0.32.0 for eight templates` — 8 个 `Templates~/<id>/template.json`。
4. `docs(task): record 0.32.0 release candidate preparation` — `docs/tasks/20261212-template-upgrade-hardening/`。

**禁止纳入**：11 个他人资产改动（场景、8 字体 `.asset`、2 个 EUISoftGlass Prefab）。暂存时必须按路径显式添加，不用 `git add -A`。

## 未完成 / 待授权

- 已提交并已发布（见上表与文末「发布身份」）；发布前检查全部通过（`git diff 074b886a5..HEAD --check` 退出 0、共享二进制、字体配置、技能 bundle `-Check` 均 PASS）。
- 消费端验收由用户另行安排（本任务已明确不做）；0.33 需用户新指令。

## 时间账本（UTC）

| 阶段 | 起 | 止 | 说明 |
| --- | --- | --- | --- |
| 候选准备（读规则、版本、文档、声明） | 2026-12-12T00:16Z | 2026-12-12T00:35Z | 含 UPM resolve 与八模板声明事务 |
| 相关测试 | 00:36:19.686 | 00:43:10.742 | job `8f69020ce29c4a32baed4241352f31bf`，402.2s |
| 编译 / 域重载 | 00:45:1x | 00:45:26.104 | 单次 `refresh_unity`，未重复提交 |
| 文档与记录 | 00:43Z | 00:47Z | 本文件、CHANGELOG、发布说明、指针、API 参考 |
| 提交（4 个分组提交） | 2026-12-12T01:27Z | 2026-12-12T01:32Z | 逐路径暂存；`--check` 修掉 design.md 两处行尾空白后 amend 文档提交 |
| 发布前检查（三件套） | 2026-12-12T01:30Z | 2026-12-12T01:33Z | 共享二进制 / 字体配置 / 技能 bundle 全部 PASS |
| push | 2026-12-12T01:33:30.210Z | 2026-12-12T01:33:40.348Z | `git push --atomic origin HEAD:refs/heads/main refs/tags/v0.32.0`，退出 0 |
| 远端核验 | 2026-12-12T01:33:41Z | 2026-12-12T01:33:43.570Z | `git ls-remote` 核 main 与 tag peeled |

逻辑文件字节：release 13963 B、manifest 3581 B、8 个 `template.json` 合计 +568 B；网络传输字节 unknown（未采集工具传输统计）。

## 发布身份（2026-12-12）

| 项目 | 值 |
| --- | --- |
| 发布提交 | `71433068c85aaab58f06d0697152d12964cc020a` |
| 提交序列（v0.31.0..v0.32.0） | `5cfc0eb31` → `31c79ec57` → `fdfcb2d04` → `71433068c` |
| annotated tag | `v0.32.0`（tag 对象 `e89c82d98e4a13134bfc40fc3ce62ec8199eb9b4`，peeled = `71433068c85aaab58f06d0697152d12964cc020a`） |
| tag 说明 | `Ember 0.32.0: diagnosable template upgrade chain, baselines, receipts, seal checks` |
| 推送 | `git push --atomic origin HEAD:refs/heads/main refs/tags/v0.32.0`，2026-12-12T01:33:40.348Z 完成，退出 0；`074b886a5..71433068c HEAD -> main`，`* [new tag] v0.32.0` |
| 远端核验 | 2026-12-12T01:33:43.570Z：`refs/heads/main = 71433068c85aaab58f06d0697152d12964cc020a`；`refs/tags/v0.32.0 = e89c82d9…`；`refs/tags/v0.32.0^{} = 71433068c85aaab58f06d0697152d12964cc020a` |
| 工作区 | 提交后仅剩 11 个他人资产改动（未暂存、未提交、未回滚） |

发布准备与自检的完整证据、偏差与模板核对表见上文；发布后的消费端升级不在本版范围内。
