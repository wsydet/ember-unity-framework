# 20261212-template-upgrade-hardening：模板升级流程加固

## 身份、阶段与有效资料

- 记录修订 / 更新日期 / 时区：修订 5 / 2026-12-12 / Asia/Shanghai（修订 5 = 0.32.0 已提交并发布；设计仍为修订 2）
- 入口对话定位 / 临时目录所有者：框架仓库主对话（lead）；`docs/tasks/20261212-template-upgrade-hardening/` 归本任务
- 执行模式 / 选择来源：简化模式；用户 2026-12-12 选择（设计与实施在同一对话内完成，自检不等同独立验收）
- 验收安排：**框架侧自检**（Unity 编译/域重载 + 相关 EditMode 用例）。用户 2026-12-12 明确：**不做消费端检验**，只需升级框架本身；不要求 Windward 回滚或重演
- 正式记录：本目录 `design.md`（有效方案 = 修订 2）、`implementation.md`（0.32-A / 0.32-B / 0.32-C 实施记录已完成）、`release-preparation.md`（0.32.0 发布候选准备 P1）
- 完整证据包：暂无；本轮 shell 无法写 `.utmp/`，证据以 job id + 本目录记录承载
- 项目 / 当前阶段 / 下一阶段：框架仓库；**0.32 三个切片、0.32.0 发布候选与发布均已完成（origin/main 与 annotated `v0.32.0` peeled 一致）→ 下一步 0.33 或消费端升级，均需用户新指令**
- 本轮目标与范围：0.32.0 发布候选（版本 + 文档 + 八模板兼容声明 + 框架侧自检）与用户授权的提交/打 tag/推送
- 当前状态：**0.32.0 已发布**：发布提交 `71433068c`，tag 对象 `e89c82d9` peeled 到同一提交，`main` 与 `origin/main` 同步；`package.json` 0.32.0；八模板声明 0.32.0（内容与封存 hash 不变，无 `seal-manifest.json`）；`GetCompatibleTemplates()` = 8；相关 EditMode 56/56；编译/域重载通过、Console error 0。发布前检查（空白、共享二进制、字体配置、技能 bundle）全部通过。**未做任何消费项目升级**
- 有效需求：`design.md` §1（R01–R13 / AC01–AC13）
- 有效方案：`design.md` 修订 2（§9.1 为 0.32 范围；§5.1/5.2/5.4.2/5.6/5.10/5.11 为实现细节）
- 实施 / 验收 / 证据索引：`implementation.md` + `release-preparation.md`（0.32.0 候选）+ 测试 job `8f69020ce29c4a32baed4241352f31bf`（本轮相关 EditMode 56/56）、`d7edfc60a52141cb834d4062c6f45e96`（Patch+SyncPlan 全量 100/100）、`614af3b5c2c44583aed180241d81fc54`（首轮全量 93/100，暴露长路径缺陷）、`4176afc6059143be8ddcef5af84a3915`（长路径 7/7 复验）、`031f0344abfa495093dfb385b488b552`（C 新增）、`1e0dc6ff90774c2ca811026b10c2d011`（C 定向 56/56）、`1d7ba39185a14b15b6400771b0340aee`（B）、`cb01db7841f64951bbe3b3b856493da0`（A）、`c9880075f6394262a63748b3884d58d1`（补丁定向）

## 环境与实际基线

| 项目 | 实际值及证据 |
| --- | --- |
| 项目定位 | `G:\d.UnityProject\ember-unity-framework`（Ember 框架开发仓库，本身是 Unity 工程；`Packages/com.ember` 即包源） |
| Git 分支 / 提交 | `main` / `074b886a5`（= tag `v0.31.0`） |
| 未提交改动 | 11 个已跟踪文件被修改（他人资产）：`Assets/Game/Scenes/FrameworkScene.unity`、8 个字体 `.asset`（`GameResource/Resources/UI/Common/Fonts/**`）、2 个 `EUISoftGlass*` Prefab。**属其他任务，保留不回滚、不混入本任务**。本任务改动：0.32-A/B/C 的 Editor 与测试文件、仓库根 `.gitattributes`、`package.json`、`CHANGELOG.md`、包 README、`Dependencies~`（README + 两份 0.32.0 声明）、`docs/dev/`（发布说明、framework-progress、upm-migration-plan、ember-api-reference）、8 个 `Templates~/<id>/template.json`、`docs/tasks/20261212-template-upgrade-hardening/` |
| Unity / Ember | Unity 6000.5.4f1；包版本 **0.32.0**（本仓库直接作为包源；`GetFrameworkVersion()` 已确认为 0.32.0） |
| 正式模板 / 扩展 / 模块 | `Templates~` 下 8 套模板（base 0.13.7、platformer-2d 0.14.6 等）均已封存 |
| 模板或消费升级基线 | **不适用**：本任务不改模板封存内容、不改消费端基线 |

## 需求、决策与变更

| ID | 有效内容 | 性质与来源 | 对应验收 / 影响 |
| --- | --- | --- | --- |
| D01 | 基线形态：清单优先（部署写 manifest，整份副本保留兼容读取） | 用户已确认 2026-12-12 | `design.md` §4.1 / §5.2 |
| D02 | 默认策略：无歧义自动 + 双方修改阻断 + 写盘显式 | 用户已确认 | §4.2 / §5.4 |
| D03 | 迁移责任：模板声明数据 + 框架版本化迁移器 | 用户已确认 | §4.3 / §5.3 |
| D04 | 拆两个版本：0.32「可诊断」/ 0.33「可迁移」 | 用户同意并入文档（修订 2） | §9 |
| D05 | 封存时结构变化检查（`seal-manifest` + EMB-2113） | 用户同意并入 | §5.10 |
| D06 | 文件所有权三分类（`userFiles` / `generatedFiles` / `seededFiles`） | 用户同意并入 | §5.11 |
| D07 | **不做消费端检验**，验收=框架侧自检 | 用户 2026-12-12 明确 | 本文件"验收安排"、`design.md` §12.1 |
| D08 | 实施切片 A→B→C（见下） | 本轮提议，执行顺序以用户/实施对话确认为准 | §9.1 |

需求变更：无（设计修订 2 已把 D04–D07 并入）。

## 实际成果与未完成项

| 文件 / 接口 / 资产 | 实际变化与用途 | 状态 |
| --- | --- | --- |
| `docs/tasks/20261212-template-upgrade-hardening/design.md` | 完整方案（根因、对比、改动范围、兼容、测试、分期、风险、调整记录） | 已完成（修订 2） |
| `docs/tasks/20261212-template-upgrade-hardening/handoff.md` | 本交接 | 已完成 |
| `docs/tasks/20261212-template-upgrade-hardening/implementation.md` | 0.32-A 与 0.32-B 实际改动、偏差、逐条结果、验证证据 | 已完成 |
| `Core/Editor/EmberTemplateBaseline.cs`（新） | `baseline.json` 模型、写读、自洽/身份校验、过期重建、逐文件分类、`.gitattributes` 保证 | 0.32-B 已完成 |
| `Core/Editor/EmberTemplateUpgradeReceipts.cs`（新） | `.utmp/ember-upgrade/<ts>/` 的 preview/apply 回执与冲突日志 | 0.32-B 已完成 |
| `Core/Editor/EmberTemplateDiagnostics.cs` | 差异/修复类型扩展、诊断字段、重建回执模型 | 0.32-B 已完成 |
| `Core/Editor/EmberProjectSetup.Diagnostics.cs` | manifest 驱动诊断、修复分派（Manifest/LineEnding）、legacy 转写 API | 0.32-B 已完成 |
| `Core/Editor/EmberProjectSetup.Patch.cs` | 三条部署路径写清单；基线校验走清单；预览/应用回执 | 0.32-B 已完成 |
| `Core/Editor/EmberProjectSetup.PatchCommit.cs` | Patch 最终校验纳入清单 | 0.32-B 已完成 |
| `Core/Editor/EmberContentHash.cs`（新，A） | 0.32-A 的版本化 hash 单一入口；C 抽共享 `TryReplaceMetaGuid` / `ComputeMetaHashIgnoringGuid` | 已完成 |
| `Tests/EditMode/EmberTemplateBaselineEditTests.cs`（新） | B-01~B-07、B-09~B-11、R-01 共 11 例 | 11/11 通过 |
| `Core/Editor/EmberTemplateInheritanceEngine.cs`（C） | 身份漂移分类（忽略 GUID 比较）、`ValidateSealStructureChange`、`Clone` 深拷贝三类声明 | 0.32-C 已完成 |
| `Core/Editor/EmberTemplateModels.cs`（C） | `TemplateInfo` 声明字段、`TemplateMigrationDeclaration`、`TemplateSealCheck`、`EmberTemplateOwnership`、三个新 `TemplateChangeKind` | 0.32-C 已完成 |
| `Core/Editor/EmberTemplateBaseline.cs`（C） | `seal-manifest.json` 读写（复用清单模型）+ 原子写抽出 | 0.32-C 已完成 |
| `Core/Editor/EmberProjectSetup.Patch.cs`（C） | stat 指纹 / `StaleToken` / `HashVersion`、EMB-2107 可操作文案、所有权默认值覆盖 | 0.32-C 已完成 |
| `Core/Editor/EmberProjectSetup.cs`（C） | Bump/设置版本共用结构闸门 + 同事务写 `seal-manifest.json`；只读 `InspectTemplateSealStructure` | 0.32-C 已完成 |
| `Core/Editor/EmberProjectSetupPanel.cs` / `EmberSetupWindow.cs`（C） | `ProjectChangeToken`、失效提示与重新预览/重新校验、自动/需决策分组 | 0.32-C 已完成 |
| `Core/Editor/EmberTemplateDevelopmentPanel.cs`（C） | 封存前结构预检（缓存）、EMB-2113 阻断提示、新 Kind 文案 | 0.32-C 已完成 |
| `Tests/EditMode/EmberTemplateConvergenceEditTests.cs`（新） | P-01~04、C-01/C-08/C-09/C-10、S-01~04 共 13 条 | 13/13 通过 |
| `.gitattributes`（仓库根） | `Packages/com.ember/Templates~/** -text` | 已完成 |

未决 / 阻断：无阻断。范围边界：0.32（可诊断）三个切片均已完成，0.32.0 发布候选准备与框架侧自检已完成（停在提交前）；0.33（v2 hash、迁移器、引用检查、用户文件合并、快照）与 0.34+（压缩、向导）未开始。

## 发布候选准备结论（0.32.0，2026-12-12）

详见 `release-preparation.md`：包版本 0.32.0；CHANGELOG / `docs/dev/release-0.32.0.md` / `Dependencies~/release-0.32.0.json` + `manifest-0.32.0.json` / 当前版本指针已就位；八模板兼容声明经项目中心正式入口同步到 0.32.0（内容版本与封存 hash 不变，`Templates~` 下无 `seal-manifest.json`）；`GetCompatibleTemplates()` = 8；相关 EditMode 56/56（job `8f69020ce29c4a32baed4241352f31bf`）；编译/域重载通过、Console error 0。与 0.31.0 的依赖声明差异只有版本字段与模板声明，`bundleSourceCommit` 不变。**已按用户授权提交（4 个分组提交）并发布：提交 `71433068c`、annotated `v0.32.0`（tag 对象 `e89c82d9`）、origin/main 与 peeled tag 一致；未升级任何消费项目。**

## 验证与验收证据

| AC | 检查方法 | 结果 |
| --- | --- | --- |
| 设计有效性 | 用户在对话中逐项确认四个拍板点，并同意并入修订 2 | 通过（2026-12-12） |
| 代码 / 编译 / 测试（0.32-A） | `refresh_unity(compile=request)` + 域重载 + 定向用例 | 通过：13/13（A 用例）+ 100/100（A 记录） |
| 代码 / 编译 / 测试（0.32-B） | `AssetDatabase.Refresh` + `refresh_unity(compile=request)` + 域重载 + 定向用例 | 通过：11/11（新增）+ 13/13（A 既有）+ 13/13（补丁定向）+ 4/4（部署路径）；Console 0 error |
| 代码 / 编译 / 测试（0.32-C） | `AssetDatabase.Refresh` + `refresh_unity(compile=request)` + 域重载 + 反射确认新 API + 定向用例 | 通过：13/13（新增）+ 56/56（定向回归：A 13 / B 11 / Metadata 19 / 补丁 10 / 开发端同步 3）；Console 0 error |
| 消费端 | 用户明确不执行 | 不适用（记录用户决定） |
| 0.32.0 发布候选 | 版本 + 文档 + 八模板声明 + 框架侧自检（详见 `release-preparation.md`） | 通过：`GetFrameworkVersion()`=0.32.0、`GetCompatibleTemplates()`=8、八模板实际 hash==封存值、相关 EditMode 56/56（job `8f69020ce29c4a32baed4241352f31bf`）、编译/域重载通过、Console 0 error；已提交并发布（`71433068c` / `v0.32.0`） |

Unity 编译：0.32-C 已通过（框架实例 `ember-unity-framework@dfae45d36eab59e6`；`execute_code` 反射解析 `TemplateSealCheck`/`EmberTemplateOwnership`/`ValidateSealStructureChange`/`ReadSeal`/`CommitVersionMetadata`/`DescribeTemplatePatchStaleness` 等新 API）。

验收性质：设计阶段为用户确认；实施阶段为实施对话自检（框架侧），不冒充独立验收。

## 授权与下一步

- 已有授权：方案设计；把建议并入文档；`docs/tasks/20261212-template-upgrade-hardening/` 的建立与更新；用户 2026-12-12 明确授权的 0.32-A、0.32-B 与 0.32-C 框架代码实施与框架侧自检；0.32.0 发布候选准备；用户 2026-12-12 明确授权的「提交并且发布新的框架版本」——已执行 4 个分组提交、annotated `v0.32.0` 与 origin/main 原子推送
- 尚未授权：任何消费项目升级、0.33 实施
- 发布身份：提交 `71433068c`；tag 对象 `e89c82d9`，peeled `71433068c`；push 2026-12-12T01:33:40.348Z 完成，`git ls-remote` 2026-12-12T01:33:43.570Z 核验 main 与 peeled tag 一致
- 下一阶段任务（顺序执行，互不合并）：

| 切片 | 范围 | 关键产物 | 退出条件 |
| --- | --- | --- | --- |
| **0.32-A 诊断切片**（已完成） | `EmberContentHash`（仅 v1 + 版本字段）、诊断码与只读 API、`EnsureStoredContentMatchesMetadata` 错误面、无 manifest 的等价证明与修复（B-12） | `Core/Editor/EmberContentHash.cs`、`EmberTemplateDiagnostics.cs`、`EmberProjectSetup.Diagnostics.cs`、`EmberProjectSetup.cs`、`EmberTemplateInheritanceEngine.cs`、`Tests/EditMode/EmberTemplateDiagnosticsEditTests.cs` | 编译/域重载通过；`EmberTemplateDiagnosticsEditTests` 13/13；`EmberTemplatePatchEditTests` / `EmberTemplateSyncPlanEditTests` 100/100；Console 无 error |
| **0.32-B 基线清单**（已完成） | `baseline.json` 写/读/转写/过期重建、双端 `.gitattributes`、升级回执、manifest 驱动修复、B-06 | `Core/Editor/EmberTemplateBaseline.cs`、`EmberTemplateUpgradeReceipts.cs`、`EmberProjectSetup.Diagnostics.cs`、`EmberProjectSetup.Patch.cs`、`EmberProjectSetup.PatchCommit.cs`、`Tests/EditMode/EmberTemplateBaselineEditTests.cs` | 编译/域重载通过；新增 11/11；0.32-A 既有 13/13；补丁定向 13/13；Console 无 error |
| **0.32-C 行为收敛**（已完成） | 计划失效与重新校验、O==N 身份漂移只保留本地、三分类默认值、封存结构检查（`seal-manifest` + EMB-2113）、面板分组与诊断入口 | `EmberTemplateInheritanceEngine.cs`、`EmberTemplateModels.cs`、`EmberTemplateBaseline.cs`、`EmberProjectSetup.Patch.cs`、`EmberProjectSetup.cs`、`EmberProjectSetupPanel.cs`、`EmberSetupWindow.cs`、`EmberTemplateDevelopmentPanel.cs`、`Tests/EditMode/EmberTemplateConvergenceEditTests.cs` | 编译/域重载通过；新增 13/13；定向回归 56/56；**全量回归 100/100**；Console 无 error |
| **0.33 可迁移**（未授权，待用户指令） | v2 内容探测与 `hashVersion` 全链路、迁移器注册表（EMB-2106）、推断移动、身份漂移引用检查与"采用模板身份"、`userFiles` 三方合并、升级快照与回退、批量操作 | 见 `design.md` §9.2 | 见 `design.md` §9.2 退出条件（H-01~04/06~08、M-01~09、U-01~04、C-02~07、B-08、R-01/02/04/06） |

- 接手先核对：`git status`（11 个他人资产改动 + 本任务改动）、`design.md` 修订号、`HEAD`/tag 是否仍为 `074b886a5` / `v0.31.0`、`package.json` 是否为 0.32.0、八模板声明是否 0.32.0、Unity 是否可连 MCP（实例 hash 随重启变化，用 `mcpforunity://project/info` 确认 `Application.dataPath` 是本仓库）。

## 验证结果（0.32-A）

- 编译与域重载：通过（框架实例 `ember-unity-framework@dfae45d36eab59e6`；`execute_code` 成功解析新增类型与 API）。
- `Ember.UI.Tests.EmberTemplateDiagnosticsEditTests`：13/13，job `164f555aa94c45dc84f1fbc53216e44f`。
- `EmberTemplatePatchEditTests` + `EmberTemplateSyncPlanEditTests`：100/100，job `6df0efb495b449cb82e9a07f5f7d4445`。
- Console：0 error。
- 误投说明：曾向 Windward 发送 `AssetDatabase.Refresh()` 与一次 `refresh_unity(scope=scripts, compile=request)`；不改文件，已停止使用该实例。

## 验证结果（0.32-B）

- 编译与域重载：通过（框架实例 `ember-unity-framework@dfae45d36eab59e6`）。新增文件先做普通 `AssetDatabase.Refresh()`（首次 `refresh_unity(if_dirty)` 未发现新文件，曾报 CS0246），再 `refresh_unity(scope=scripts, compile=request)`；`execute_code` 成功构造/往返 manifest（含 `long size`）并解析 `TranscribeTemplateDeploymentBaseline`。
- `Ember.UI.Tests.EmberTemplateBaselineEditTests`：11/11，job `1d7ba39185a14b15b6400771b0340aee`（首轮 10/11 为测试自身断言写错 `source.packageVersion`，修正后全绿）。
- `Ember.UI.Tests.EmberTemplateDiagnosticsEditTests`（0.32-A 既有）：13/13，job `cb01db7841f64951bbe3b3b856493da0`。
- `EmberTemplatePatchEditTests` 定向 13 例：13/13，job `c9880075f6394262a63748b3884d58d1`（补丁提交/冲突零写入/stale/回滚点/基线恢复/不升级/无变化预览/清理失败）。
- `EmberTemplateDeploymentEditTests` 部署路径 4 例：4/4，job `e1bea37fce054ee895cc02d1144e0032`（完整替换/外部 GUID 冲突/受管 GUID 替换/补缺同路径）。
- Console：编译后与测试后均 0 error。
- 未跑：`EmberTemplatePatchEditTests` 其余用例与 `EmberTemplateSyncPlanEditTests`（按“只跑相关用例”，全量约 19.5 分钟）。

## 验证结果（0.32-C）

- 编译与域重载：通过（框架实例 `ember-unity-framework@dfae45d36eab59e6`）。新增测试文件先做普通 `AssetDatabase.Refresh()`，再 `refresh_unity(scope=scripts, compile=request)`；`execute_code` 反射确认新类型/API 均已加载（`TemplateSealCheck`、`EmberTemplateOwnership`、`TemplateChangeKind.IdentityDrift/KeepChildGenerated/KeepChildSeeded`、`TemplateInfo.migrations`、`TemplatePatchPlan.StaleToken/HashVersion`、`EmberSetupWindowContext.ProjectChangeToken`、`ValidateSealStructureChange`、`ReadSeal`、`CommitVersionMetadata`、`DescribeTemplatePatchStaleness` 等）。
- `Ember.UI.Tests.EmberTemplateConvergenceEditTests`：13/13，job `031f0344abfa495093dfb385b488b552`（185.4s，首轮全绿）。
- 定向回归 56/56，job `1e0dc6ff90774c2ca811026b10c2d011`（347.4s）：`EmberTemplateBaselineEditTests` 11、`EmberTemplateDiagnosticsEditTests` 13、`EmberTemplateMetadataEditTests` 19、`EmberTemplatePatchEditTests` 定向 10、`EmberTemplateSyncPlanEditTests` 定向 3；0 failed / 0 skipped。
- **全量回归（用户 2026-12-12 授权，仅 Patch + SyncPlan）**：首轮 93/100（job `614af3b5c2c44583aed180241d81fc54`），7 个 `LongPaths_*` 失败指向 0.32-B 新增的 `EmberTemplateBaseline.Capture` 裸 `System.IO` 读 >260 字符路径；改为走 `EmberTemplateFileSystem` 长路径边界后 7/7 复验（job `4176afc6059143be8ddcef5af84a3915`），第二轮全量 **100/100**（job `d7edfc60a52141cb834d4062c6f45e96`，982.2s）。
- Console：编译后与测试后均 0 error。
- 隔离：`Templates~` 下无生成的 `seal-manifest.json`（未封存真实模板）；失败首轮残留的 7 个 `Library/EmberPatchTests-*` 夹具已用 Unity 侧删除；`git status` 仅含既有的 11 个他人资产改动与本任务改动。

## 下一对话启动文本（0.33，未授权）

> 2026-12-12 补充：0.32.0 发布候选准备已完成（见 `release-preparation.md`），当前停在提交/打 tag/推送之前；下面的 0.33 启动文本仍有效，但接手前应先确认用户是否先完成 0.32.0 的提交与发布。

```text
接续任务 20261212-template-upgrade-hardening（模板升级流程加固），本对话负责实施 0.33「可迁移」切片（0.32-A 诊断、0.32-B 基线清单、0.32-C 行为收敛均已完成并通过编译/定向用例/相关回归）。

项目：G:\d.UnityProject\ember-unity-framework（Ember 框架开发仓库，Unity 6000.5.4f1；本仓库即 com.ember 包源；HEAD=074b886a5 / v0.31.0，工作区含 0.32-A/B/C 未提交改动）。
这是接续任务：已选定简化模式，验收=框架侧自检；用户已明确不做消费端检验，不要重新选择模式、不要安排消费端验收。0.33 尚未获得实施授权，先向用户确认本轮范围再开工。

先读：
1. 仓库根 AGENTS.md、CLAUDE.md；
2. Packages/com.ember/Documentation~/maintenance/ai-workflow.md、unity-validation.md、coding-conventions.md，docs/dev/ember-api-reference.md；
3. docs/tasks/20261212-template-upgrade-hardening/design.md（修订 2：§5.1 v2、§5.3 迁移、§5.4.2/5.4.3 判定与引用检查、§5.5 用户文件合并、§5.8 快照、§9.2 0.33 范围）、implementation.md（0.32-A/B/C 实际改动与偏差）、handoff.md；
4. 0.32 已实现：EmberContentHash.cs（v1 + 版本入口）、EmberTemplateDiagnostics.cs、EmberProjectSetup.Diagnostics.cs、EmberTemplateBaseline.cs（baseline.json + seal-manifest.json）、EmberTemplateUpgradeReceipts.cs、EmberTemplateModels.cs（migrations/generatedFiles/seededFiles、IdentityDrift 等）、EmberProjectSetup.Patch.cs（stat 失效指纹 + 所有权默认值）、EmberProjectSetup.cs（封存结构闸门）、面板三处。

本轮范围（仅 0.33；不做 0.34 的基线压缩/向导/hunk 三选一）：
1. v2 内容探测与 hashVersion 全链路（§5.1）：`EmberContentHash.CurrentVersion` 切到 2、v2 序列化前缀、模板/记录/基线各自版本、混用即断言；H-01~04/06~08。
2. 迁移器（§5.3）：`EmberTemplateMigrationRegistry`、内置字体布局迁移（`EmberFontLayoutRule` 与 `EmberWritableFonts` 共用）、推断移动（含 `MoveTargetOccupied`/EMB-2111）、迁移后置校验；M-01~09。
3. 身份漂移引用检查与"采用模板身份"（§5.4.3）：C-02/C-03；C-04~C-07。
4. `userFiles` 原件与三方合并（§5.5）：干净合并、重叠阻断 EMB-2110、无 base 诊断；U-01~04。
5. 升级快照与回退（§5.8）：R-01/R-02；批量/筛选 UI 按 §5.7 最小实现。
6. 0.32 未跑的全量回归（R-03/R-04）在改动分类器后必须先取得授权再跑。

约束：
- 不改 Templates~ 已封存内容；不 Bump 真实模板；不改消费项目 Windward；不提交、不发布、不改版本号。
- 保留工作区既有改动（11 个他人资产改动 + 0.32 未提交改动），不混入无关修改。
- Core 不依赖 UIExtension；public API 尽量小；DTO 用 [Serializable]；新字段一律"可选 + 缺省即旧行为"。
- 编译/测试必须选对 Unity 实例：先用 mcpforunity://project/info 确认 Application.dataPath 是 G:/d.UnityProject/ember-unity-framework/Assets；不得向 Windward 发 refresh/compile。用 .utmp/mcp/mcp-instance.ps1（git 忽略）：
  .\.utmp\mcp\mcp-instance.ps1 -Instance '<框架实例hash>' -Method 'tools/call' -Name 'refresh_unity' -Arguments '{"mode":"if_dirty","scope":"scripts","compile":"request","wait_for_ready":true}'
  新增/删除源文件时先做普通 AssetDatabase.Refresh() 再请求编译；实例 hash 随 Unity 重启可能变化；测试用 run_tests + get_test_job，域重载会断连，按 30s×10 重试同一 job、不重复提交。
- 只跑新增/相关用例，不跑全量。

交付：
- 追加 docs/tasks/20261212-template-upgrade-hardening/implementation.md 的 0.33 小节（实际改动、偏差、逐条结果、未完成项），更新 handoff.md 的状态与下一步。
- 返回：任务 ID、切片、改动文件清单、编译/用例结果、偏差、下一步建议（不要自行进入 0.34，也不要发布）。
```
