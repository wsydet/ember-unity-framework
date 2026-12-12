# Ember 0.32.0 发布说明

2026-12-12（Asia/Shanghai），基线 v0.31.0。本版是**框架 minor**：模板升级链路从「事后吵架」改成「可诊断」——稳定诊断码 + 只读诊断 API、逐文件部署基线清单、升级回执、身份漂移自动保留本地、文件所有权三分类默认值、计划失效与重新校验、封存时的结构变化检查。八个模板的框架兼容声明统一到 0.32.0，内容版本与封存 hash 全部不变。正式发布身份以 origin/main 与 annotated `v0.32.0` 的 peeled commit 一致为准；候选准备不等于已提交或推送。

本版**不改 hash 语义**：`hashVersion` 仍为 1，任何已封存值与已部署基线都能继续验；`schemaVersion` 仍为 2；`template.json` 只新增可选字段。因此 0.32 是 0.31 的超集，出问题可按包版本整体回退。

## 诊断码与只读诊断 API

以前模板内容对不上封存值时只有一句「磁盘内容与 contentHash 不一致」，排查全靠猜。现在统一走 `Core/Editor/EmberTemplateDiagnostics.cs` 的稳定码（可被 Skill/脚本匹配）：

| 码 | 含义 | 附带信息 |
| --- | --- | --- |
| EMB-2101 | 模板磁盘内容与封存 hash 不一致 | 期望/实际 hash、`hashVersion`、首个可定位差异 |
| EMB-2102 | 部署基线缺失或身份不匹配 | 记录版本/hash、基线版本/hash |
| EMB-2103 | 基线内容与清单不一致 | 差异分类计数 + 前 5 个文件 |
| EMB-2104 | 基线不可自愈 | 缺失/多余/内容变化清单 |
| EMB-2105 | 未知 `hashVersion` | 声明值、支持范围 |
| EMB-2107 | 预览计划过期 | 首个变化、已写入文件数（0） |
| EMB-2112 | `schemaVersion` 不匹配 | 实际/期望 |
| EMB-2113 | 封存时检测到未声明的结构变化 | 路径/身份变化数量、建议 |

EMB-2106 / 2108 / 2109 / 2110 / 2111 的码位已预留，对应能力（迁移器、引用检查、用户文件合并等）属 0.33。

公开只读 API（`EmberProjectSetup`）：

- `DiagnoseTemplateBaseline(templateId)`：诊断已部署基线，返回差异列表（首个差异在 `Diffs[0]`）、是否可修复、修复类型。
- `DiagnoseTemplateSource(templateId)`：诊断包内模板原稿；原稿只读，只给结论与下一步，不提供修复。
- `ExportTemplatePatchReport(plan, choices)`：把补丁计划与用户选择导成只读 JSON。

**能证明才修**：基线被 Git 检出转换改成 CRLF 时，先做「行尾规范化后整树 hash 等于封存值」的等价证明，证明通过才允许一键修复，并写备份与 `baseline-repair.json` 回执；证明不了（内容真变了）直接拒绝并给 EMB-2104。修复后仍要求整树 hash 回到记录值，否则整批回滚。

## 部署基线清单 baseline.json

部署/补丁时在 `ProjectSettings/EmberTemplateBaseline~/` 写：

```text
template.json          # 现有 TemplateInfo（不变）
baseline.json          # 新增：逐文件清单
.gitattributes         # 新增：* -text
Assets/                # 原整份副本保留，读取兼容
```

`baseline.json`（`formatVersion: 1`）记录 `treeHash`、`hashVersion`、`source`（框架包版本 + 封存 hash）、`directories`、`files[]`（path/hash/guid/size），`userFiles` 只落结构（原件与三方合并属 0.33）。

规则：

- **清单是可重建缓存，不是第二份权威**。跨版本升级时旧框架会重写 `Assets` 与 `template.json` 但不删 `baseline.json`，所以清单的 `templateId / templateVersion / hashVersion / treeHash` 与部署记录不一致即不信任：按「整份副本 + 记录 hash」重建并报 EMB-2103；副本也缺失才拒绝并给恢复路径（EMB-2102）。
- **篡改拒绝**：清单自洽校验失败时不静默覆盖，直接拒绝，提示重新导入旧原稿或完整部署。
- **legacy 可显式转写**：无清单的旧基线照旧走整份副本校验 + 诊断报告，需要逐文件诊断时调用 `TranscribeTemplateDeploymentBaseline(templateId)`——校验副本后只写 `baseline.json` 与 `.gitattributes`，Assets 指纹不变，重复转写会被拒绝。
- 基线目录自包含 `.gitattributes`（`* -text`），不要求改消费项目根属性；框架仓库根 `.gitattributes` 增加 `Packages/com.ember/Templates~/** -text`，不再依赖机器级全局属性。

## 升级回执

预览与应用分别写 `.utmp/ember-upgrade/<yyyyMMdd-HHmmss>/`（UTC 时间戳，同秒冲突加随机后缀）：

- `preview.json`：模板身份、三方 hash、`hashVersion`、基线清单状态、自动决策、变更列表、`staleToken`。
- `apply.json`：结果、写入文件数、耗时、用户选择、自动决策与理由码。
- `conflict-log.md`：冲突类型、理由码与 `hashVersion`。

回执**不写文件正文**；写盘失败只告警，不改成升级失败。`.utmp/` 已在项目 `.gitignore` 内，回执不进版本库。

## 身份漂移自动保留本地

O==N（模板侧没变）且只有本地 `.meta` GUID 不同时，归类为 `IdentityDrift` 并自动选择「保留本地」：不再弹手选、不写业务文件、也不「采用模板身份」（采用身份需要跨 Assets/Packages 的引用索引，属 0.33）。只有本地内容与模板内容都改了、GUID 又不同的，才是真冲突。

同时新增 `KeepChildGenerated` / `KeepChildSeeded` 两个变更类型，服务下面的所有权默认值。

## 文件所有权三分类

`template.json` 新增可选 `generatedFiles` / `seededFiles`（`userFiles` 属 0.33）：

| 类别 | 语义 | 本版默认行为 |
| --- | --- | --- |
| `generatedFiles` | 项目可再生成（复制/烘焙产物） | 保留本地、不提示、不阻断 |
| `seededFiles` | 模板只给初始值，之后归项目 | 首次部署写入；升级一律保留本地、不提示、不阻断 |
| `userFiles` | 用户拥有、模板可演进 | 本版不启用（0.33 做三方合并） |

未声明时按约定兜底：`EmberGenerated/**`（8 个字体副本）算 `generatedFiles`；`EmberSceneMapping` / `EmberDebugConfig` / `EmberPerformanceConfig` 算 `seededFiles`。回执里逐条记 `GeneratedKept` / `SeededKept` 理由码，作者能查「为什么这条没问我」。

## 计划失效与重新校验

- 预览计划绑定 **stat 级指纹**（受管五根 + 部署记录 + 基线副本的「路径 → 长度:最后写入时间」）以及包版本、模板 hash、基线/记录 hash（`StaleToken`）。
- 补丁面板在预览后按令牌 + 0.5 秒去抖复核；失效时禁用「应用增量更新」，显示首个变化，并提供「重新预览 / 重新校验」。
- `EmberSetupWindowContext.ProjectChangeToken` 只由 `EditorApplication.projectChanged` 推进：**窗口聚焦、进出播放模式只重绘，不再让计划失效**（此前每次切回 Unity 都可能白预览一次）。
- stat 级判定只是便宜的前置判断；提交期仍做字节级校验（`P03` 用例覆盖「等长改写 + 复原最后写入时间」），过期一律 EMB-2107 且**已写入 0 个文件**。
- 补丁区新增「自动采用 / 自动保留 / 需决策」计数与可折叠明细（含理由码），应用按钮同时受未决冲突与失效状态约束。

## 封存时的结构变化检查

这是为避免同类事故再加的一道闸：`Bump` / `SetTemplateVersion` 现在同时写 `Templates~/<id>/seal-manifest.json`（path→hash/guid + 版本 + 封存时间 + treeHash，模型复用基线清单），下一次封存在同一事务里对比「上一份清单 vs 当前树」：

- 版本只在 patch 位递增，且出现路径集合变化或 GUID 变化，又没有覆盖本版本的 `migrations` 声明 → **阻断**（EMB-2113，提示「改 minor 或声明迁移」），`template.json` 与 `seal-manifest.json` 都保持原样（零写入）。
- 已声明合法迁移（id 非空、`version > 0`、`introducedIn` 为严格 `x.y.z` 且落在 `(from, to]`）→ 放行，声明随 `template.json` 保留。
- 首份清单只生成、不比对（避免用不完整历史误阻断）；**内容变化不在拦截范围**，patch 本来就该改内容。

模板开发页在封存按钮旁提供只读结构预检（缓存）：会被阻断时提前显示 EMB-2113 文案与样本并禁用补丁按钮。

## 模板

| 模板 | 内容版本 | 兼容框架声明 | 父基线 | 封存内容 hash |
| --- | --- | --- | --- | --- |
| base | 0.13.7 | **0.32.0** | 根 | 7a107f0cf23dd148d5af8bdbcce6124d |
| ui-game | 0.3.8 | **0.32.0** | base 0.13.7 | 4317a586212ac43a84187eb90b3b3f3e |
| hidden-object | 0.1.6 | **0.32.0** | ui-game 0.3.8 | e0f3f45c8dfecd95eba0d5c28de1fc57 |
| lane-defense-2d | 0.2.6 | **0.32.0** | base 0.13.7 | cfa2cd78ac117e872ca9b85d447533ed |
| platformer-2d | 0.14.6 | **0.32.0** | base 0.13.7 | ba99e1431661f104f105762630ed2955 |
| source3d-2p5d | 0.7.8 | **0.32.0** | base 0.13.7 | b4fc4fa387b094a2bb02e978d8fc2087 |
| topdown-2d | 0.2.6 | **0.32.0** | base 0.13.7 | f5a110e7d38e710c202a4a45d1a0d443 |
| visual-novel | 0.23.9 | **0.32.0** | base 0.13.7 | 5a52117177d9be0df3f8b66db99b8963 |

本轮只改兼容声明，没有 Bump：八个 `template.json` 由项目中心正式入口写出（根模板走「声明当前框架」，派生模板按谱系顺序同步父级并选择「保持版本」），内容版本、`contentHash`、`versionedContentHash`、父快照全部不变（`willChangeChildContent = false`），`Templates~` 下**没有生成** `seal-manifest.json`。副作用只有一个：`TemplateInfo` 新增了三类声明字段，因此每个 `template.json` 多写 `"migrations": []`、`"generatedFiles": []`、`"seededFiles": []`（各 +71 字节）；树 hash 只覆盖 `Assets`，所以封存值不受影响。

visual-novel 同步时有 1 个既有的 `EmberFontSkins.asset` GUID 分歧（0.30.4 以来的老分歧），按 KeepChild 保留本地，内容未改。

## 验证

- 编译：Unity MCP `refresh_unity(scope=scripts, compile=request)`，确认 `phase=idle` / `compiling=false` / `ready_for_tools=true` 后读 Console，error 0（框架实例 `ember-unity-framework@dfae45d36eab59e6`，Unity 6000.5.4f1；`project/info` 的 `Application.dataPath` = `G:/d.UnityProject/ember-unity-framework/Assets`）。
- 兼容性/可见性：`EmberProjectSetup.GetFrameworkVersion()` = `0.32.0`；`GetCompatibleTemplates()` 返回 **8** 个模板；`ValidateTemplateGraph()` 0 问题；八模板逐个 `frameworkVersion = 0.32.0`、`contentHash == versionedContentHash`、磁盘实际树 hash == `contentHash`（`ComputeTemplateContentHash`），派生模板状态全部 `Synced`、base 为 `Root`。
- 相关 EditMode：`EmberTemplateBaselineEditTests` + `EmberTemplateDiagnosticsEditTests` + `EmberTemplateMetadataEditTests` + `EmberTemplateConvergenceEditTests`，**56/56 通过**（402.2s，job `8f69020ce29c4a32baed4241352f31bf`，0 failed / 0 skipped）。
- 全量 Patch + SyncPlan 回归 **100/100**（0.32 实施轮，job `d7edfc60a52141cb834d4062c6f45e96`，982.2s，0 failed/0 skipped）；本版代码与该轮一致，未重跑。
- 未验证：消费项目升级与实机表现（用户 2026-12-12 明确本任务不做消费端检验）、完整 EditMode/PlayMode 全量、Player 构建。

## 内容版本与依赖

第三方依赖集、技能源与训练 bundle 沿用 0.31.0（`aiSkills` 仅随版本改 `revision`，`bundleSourceCommit` 不变）；完整清单见 `Dependencies~/release-0.32.0.json` 与 `manifest-0.32.0.json`。

## 消费项目影响

- **升级框架到 0.32.0 后**：项目中心按新声明匹配模板，八模板照常可见；`GetFrameworkVersion()` 读取的是实际解析到的包版本，若升级后模板仍判为不兼容，先确认 `PackageInfo` 已刷新（必要时 `Client.Resolve()` 一次）再谈判定。
- **不改已部署业务文件**：新代码只在「部署 / 补丁预览 / 补丁应用」时写基线清单与回执；已有基线在下次部署或升级时才补 `baseline.json`。想立刻获得逐文件诊断能力，可显式转写（只写清单与 `.gitattributes`）。
- **行为变化**：字体副本与三份配置（`EmberSceneMapping` / `EmberDebugConfig` / `EmberPerformanceConfig`）的本地改动不再进入冲突列表；模板侧只改 GUID 的差异不再要求手选；切回 Unity 窗口不再让补丁预览失效。
- **需要迁移时**：用项目中心补丁部署或按模板升级流程处理；本版不自动改写已部署项目，也不提供基线压缩。
- **回退**：把包版本退回 0.31.0 仍能读旧基线（新加的 `baseline.json` / `.gitattributes` 对旧框架是无关文件）；本版未写入 v2 hash，回退不需要重算任何已存值。
