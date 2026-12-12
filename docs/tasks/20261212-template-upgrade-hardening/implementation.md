# 实施记录：0.32-A 诊断切片

- 任务：`20261212-template-upgrade-hardening`
- 阶段 / 切片：实施 / 0.32-A（诊断与错误面，不含 manifest、失效判定、封存检查）
- 日期 / 时区：2026-12-12 / Asia/Shanghai
- 授权来源：用户 2026-12-12 明确"直接在这个对话开工"，并明确不做消费端检验
- 模式：简化模式（当前对话实施与自检）

## 基线

| 项目 | 实际值 |
| --- | --- |
| 仓库 | `G:\d.UnityProject\ember-unity-framework` |
| Git | `main` / `074b886a5`（tag `v0.31.0`） |
| Unity | 6000.5.4f1（本轮未能连接框架工程实例，见"验证"） |
| 工作区既有改动 | 11 个已跟踪文件（FrameworkScene.unity、8 个字体 `.asset`、2 个 EUISoftGlass Prefab），属其他任务，未改动、未暂存 |
| 已知风险 | 无：未触碰 `Templates~`、未触碰任何消费项目、未改版本号 |

## 实际改动

| 文件 | 变化 |
| --- | --- |
| `Core/Editor/EmberContentHash.cs`（新增） | 把 v1 逐文件/整树算法从引擎抽出为唯一实现；`CurrentVersion = 1`；`ResolveVersion`（缺省/非正数→1，超范围返回 EMB-2105 说明）；`ComputeFile/ComputeTree`（v1 序列化逐字节不变）；`TryClassifyText`（无 NUL + 严格 UTF-8，手写校验器不分配字符串）；`TryNormalizeText/NormalizeLineEndings` |
| `Core/Editor/EmberTemplateDiagnostics.cs`（新增） | `EmberTemplateDiagnosticCodes`（EMB-2101…2113）、差异/诊断/修复回执模型、`EmberTemplateDiagnostics.Build/DescribeDiff/Attach`（异常 Data 带码、期望/实际 hash、hashVersion、首个差异） |
| `Core/Editor/EmberProjectSetup.Diagnostics.cs`（新增） | `DiagnoseTemplateBaseline`（公开 + 测试用 projectRoot 重载）、`DiagnoseTemplateSource`、`RepairTemplateDeploymentBaseline`（备份 + 回执 + 修复后校验 + 失败整批恢复）、`ExportTemplatePatchReport`（只读 JSON）；内部 `DiagnoseTree`：先整树 hash 快速判定，失配时做"规范化后整树 hash 等于封存值"的等价证明，只在能证明时允许修复 |
| `Core/Editor/EmberTemplateInheritanceEngine.cs` | 删除本地白名单与归一化实现，`ComputeTemplateFileContentHash`/`ComputeTreeHash` 统一委托 `EmberContentHash`；v1 取值不变 |
| `Core/Editor/EmberProjectSetup.cs` | `EnsureStoredContentMatchesMetadata` 改为诊断驱动：schema/缺 hash 带码；内容失配抛带 `EMB-2101/2103/2104` 的 `InvalidOperationException`，Data 携带期望/实际 hash、hashVersion、首个可定位差异；新增可选 artifact 参数（Auto 按路径判定） |
| `Core/Editor/EmberProjectSetup.Patch.cs` | 基线校验/基线暂存显式传入 `DeploymentBaseline`（错误码走 2103/2104 而非 2101）；基线身份/恢复失败带 `EMB-2102` 与两侧 hash；预览过期带 `EMB-2107` |
| `Core/Editor/EmberProjectSetup.PatchCommit.cs` | 最终基线校验显式传入 `DeploymentBaseline` |
| `Tests/EditMode/EmberTemplateDiagnosticsEditTests.cs`（新增） | 11 个用例方法（含 1 个参数化 3 例，共 13 条），见下 |
| 新增 `.cs.meta` ×4 | 固定 GUID，避免 Unity 导入时随机生成 |

## 用例（已写，未运行）

| 用例 | 覆盖 |
| --- | --- |
| `ContentHash_V1TreeFormat_IsFrozen` | H-08 / H-05：v1 序列化与白名单语义冻结 |
| `ContentHash_ResolveVersion_DefaultsToV1` | 版本缺省/0/1 → 1 |
| `ContentHash_RejectsUnsupportedVersion` | EMB-2105，且不产出 hash |
| `ContentHash_ClassifiesTextByContentNotExtension` | 内容探测：NUL/非法 UTF-8/CRLF |
| `Baseline_CrlfOnlyDifference_IsProvenRepairable_AndRepairs` | B-12 / AC01 / B-03（无 manifest 变体）：证明、修复、备份、回执、hash 回到记录值 |
| `Baseline_ContentChange_IsNotRepairable_AndRepairRefuses` | EMB-2104、拒绝修复、无写入 |
| `Baseline_Consistent_RepairRefusesWithoutWrites` | 一致时拒绝修复且不建备份 |
| `TemplateSourceMismatch_CarriesEmb2101AndFirstLocatableDiff` | AC11：EMB-2101 + 期望/实际 hash + 首个差异（csv）+ artifact=Template |
| `TemplateSourceContentChange_ReportsNoLocatableDiff` | 无清单时诚实报告"无法定位"，不伪造文件 |
| `PatchPreview_SurfacesBaselineDiagnosticCode` | 预览期基线失配 → EMB-2104 + artifact=DeploymentBaseline |
| `PatchReport_ExportsPlanIdentityAndChanges` | 报告导出含身份、版本、变更 |

## 与设计的偏差

1. **`hashVersion` 字段未写入 `template.json`**：设计 §6.1 说 0.32 起可读，但切片内没有消费方；为避免给所有模板/基线写入新字段、扩大回归面，本切片只实现 `EmberContentHash` 的版本逻辑，字段持久化随 0.33（§7.4 兼容矩阵按"缺省=1"处理，故不阻塞）。
2. **B-06（基线缺文件）不在本切片**：无清单时无法知道"缺了哪个文件"，只能等 0.32-B 的 manifest；已从 `handoff.md` 的 A 切片范围移到 B。
3. **`DiagnoseTemplateSource` 不提供修复**：模板包内原稿永远只读，诊断只给结论与下一步。
4. **无清单时"首个差异"可能是候选而非确定差异**：只有非白名单文本的 CRLF 能被定位；纯内容变化会明确报"无法定位（无逐文件清单）"。这是本切片的已知边界，`design.md` AC11 已按"首个可定位差异"修订。

## 验证

| 项 | 状态 | 证据 |
| --- | --- | --- |
| 静态检查：括号配对 | 通过 | 4 个新增文件 + 4 个修改文件逐个扫描，均平衡 |
| 静态检查：符号引用 | 通过（人工核对） | `GetResolvedPath`/`ReadPatchDeploymentData`/`ResolveActiveDeployment`/`ReadTemplateJson`/`TemplateContext`/`CommitTemplateDeployment`/`CryptographyUtils.GetMD5` 均存在且可见性允许 |
| Unity 编译 + 域重载 | **通过**（2026-12-12） | 通过 MCP 在框架实例（`ember-unity-framework@dfae45d36eab59e6`）执行 `AssetDatabase.Refresh` + `refresh_unity(scope=scripts, compile=request)`；就绪后 `execute_code` 成功解析 `EmberTemplateDiagnosticCodes` / `TemplateBaselineDiagnosis` / `EmberProjectSetup.DiagnoseTemplateBaseline`，证明新程序集已加载；Console error = 0 |
| `EmberTemplateDiagnosticsEditTests` | **13/13 通过**（124.3s，job `164f555aa94c45dc84f1fbc53216e44f`） | 0 failed / 0 skipped；最后完成用例 `TemplateSourceMismatch_CarriesEmb2101AndFirstLocatableDiff` |
| `EmberTemplatePatchEditTests` + `EmberTemplateSyncPlanEditTests` 回归 | **100/100 通过**（1169.6s，job `6df0efb495b449cb82e9a07f5f7d4445`） | Patch 类 + 开发端父同步类；0 failed / 0 skipped；覆盖 stale preview、GUID 碰撞、长路径、事务回滚、目录单元、分类矩阵 |
| 测试后 Console | 无 error | `read_console(types=error)` 返回 0 条 |

备注：
- 本轮早期唯一实例为 Windward，改为按实例选择（`ember-unity-framework@dfae45d36eab59e6`）后才执行框架侧编译与测试；期间向 Windward 误发过 `AssetDatabase.Refresh()` 与一次编译请求，不改文件，已停止使用该实例。
- 测试运行期间 MCP 插件会话多次因域重载/忙状态断开，按"30 秒间隔、最多 10 次"重试同一 job，未重复提交测试；最终结果为 Unity 测试框架实际统计。

## 未完成 / 下一步

- 0.32-B：`baseline.json` 写/读/转写/修复/过期重建、双端 `.gitattributes`、回执目录。
- 0.32-C：计划失效与重新校验、O==N 只保留本地、封存结构检查。
- 本切片的 UI 入口（诊断/修复按钮）留到 0.32-C 一起做，避免只改面板不接行为。

---

# 0.32-B 基线清单切片

- 任务：`20261212-template-upgrade-hardening`
- 阶段 / 切片：实施 / 0.32-B（baseline.json 基线清单、双端 `.gitattributes`、升级回执）
- 日期 / 时区：2026-12-12 / Asia/Shanghai
- 授权来源：用户 2026-12-12 明确本轮只做 0.32-B（不做 0.32-C、不做 0.33）、不做消费端检验、不提交/不发布/不 Bump
- 模式：简化模式（当前对话实施与自检）

## 基线

| 项目 | 实际值 |
| --- | --- |
| 仓库 | `G:\d.UnityProject\ember-unity-framework` |
| Git | `main` / `074b886a5`（tag `v0.31.0`），与 0.32-A 相同，未提交 |
| Unity | 6000.5.4f1；MCP 实例 `ember-unity-framework@dfae45d36eab59e6`（`Application.dataPath` = `G:/d.UnityProject/ember-unity-framework/Assets`） |
| 工作区既有改动 | 11 个他人资产改动（场景、8 个字体 asset、2 个 EUI Prefab）未触碰；0.32-A 的 4 改 4 新未触碰语义 |
| 已知风险 | 未触碰 `Templates~`、未触碰任何消费项目基线、未改版本号 |

## 实际改动

| 文件 | 变化 |
| --- | --- |
| `Core/Editor/EmberTemplateBaseline.cs`（新增） | `EmberTemplateBaselineManifest` / `...File` / `...UserFile` / `...Source` 模型；`Capture`（按目录盘点 path/hash/guid/size + directories + 整树 hash）；`Write`（临时文件替换 + 确保 `.gitattributes`）；`Read`（formatVersion、hashVersion、清单自洽、与部署记录身份）；`EnsureForDeployment`（缺失=legacy、过期=按副本重建并告警 EMB-2103、篡改/损坏=拒绝 EMB-2103、未知版本=EMB-2105）；`CompareToAssets`（逐文件分类 仅行尾/仅身份/缺失/多余/内容变化，按路径排序）；`ComputeManifestTree` / `EnsureGitAttributes` / `Summarize` |
| `Core/Editor/EmberTemplateUpgradeReceipts.cs`（新增） | 回执 DTO（phase/身份/三方 hash/hashVersion/基线清单状态/自动决策/用户选择/写入数/耗时/结果）与落盘：`.utmp/ember-upgrade/<yyyyMMdd-HHmmss>/preview.json`、`apply.json`、`conflict-log.md`；不写文件正文；写盘失败只告警 |
| `Core/Editor/EmberTemplateDiagnostics.cs` | 差异分类新增 `IdentityOnly` / `Missing` / `Extra`；修复类型新增 `Manifest`；`TemplateTreeDiff` 增 `expectedGuid`/`actualGuid`；`TemplateBaselineDiagnosis` 增 `manifestStatus` 与 `ManifestMissing`/`ManifestStale`；新增 `TemplateBaselineManifestReceipt`；`DescribeDiff` 输出 GUID |
| `Core/Editor/EmberProjectSetup.Diagnostics.cs` | `ReadBaselineIdentity` 抽出记录/基线 metadata 身份校验（EMB-2102，补恢复路径文案）；`DiagnoseTemplateBaseline` 改为 manifest 驱动（legacy 时保留 A 的等价证明）；`RepairTemplateDeploymentBaseline` 按修复类型分派（Manifest 重建 / LineEnding）；`RepairLineEndings` 统一有清单（逐文件预期 hash 来自清单）与无清单（整树规范化证明）两条路径，修复后仍要求整树 hash 等于记录；新增 `TranscribeTemplateDeploymentBaseline`（校验副本后只写清单与 `.gitattributes`） |
| `Core/Editor/EmberProjectSetup.Patch.cs` | `AddDeploymentBaseline` 写 `baseline.json` + `.gitattributes`（覆盖首次部署、同模板补丁、恢复旧原稿三条路径）；`ValidateDeploymentBaseline` 先 `EnsureForDeployment` 再走 manifest 驱动的 `DiagnoseTemplateBaseline`；预览/应用分别写回执（含失败态） |
| `Core/Editor/EmberProjectSetup.PatchCommit.cs` | Patch 最终校验增加"基线清单必须有效且 treeHash 等于新部署记录" |
| `Core/Editor/EmberProjectSetup.cs` | 仅 `ReadAssetGuid` 由 `private` 改 `internal`（清单与 GUID 冲突检查共用一套解析） |
| `.gitattributes`（仓库根） | 新增 `Packages/com.ember/Templates~/** -text`（显式化，不再依赖机器级全局 attributes） |
| `Tests/EditMode/EmberTemplateBaselineEditTests.cs`（新增） | 11 个用例（B-01~B-07、B-09~B-11、R-01） |
| 新增 `.cs.meta` ×3 | 固定 GUID，避免 Unity 导入时随机生成 |

## 用例与逐条结果

| 用例 | 覆盖 | 结果 |
| --- | --- | --- |
| `B01_Deploy_WritesManifestMatchingDeploymentRecord` | B-01：首次部署即写清单；formatVersion/hashVersion=1；treeHash == 记录 == 副本整树 hash；source 记录框架版本与封存 hash；files 含 guid/size；directories；userFiles 为空结构；`template.json` 不含 hashVersion | 通过 |
| `B02_Manifest_TamperedTreeHash_IsRejectedAndNotRebuilt` | B-02：篡改 treeHash → 清单自洽失败，EMB-2103、不可修复、不静默覆盖；预览拒绝 | 通过 |
| `B03_Manifest_LineEndingBaseline_IsRepairedToRecordedHashes` | B-03：副本 CSV 改 CRLF → 首个差异 `LineEndingOnly`；按清单逐文件修复；备份 + 回执；修复后整树 hash 回到记录值且不重写清单 | 通过 |
| `B04_Manifest_IdentityOnlyDifference_IsReportedAndNotRewritten` | B-04：副本 `.meta` 换 GUID → 归类 `IdentityOnly` 并带 expected/actual GUID；EMB-2104、拒绝修复；目标文件字节不变 | 通过 |
| `B05_Manifest_IdentityDifferenceWithLocalReference_IsStillReportOnly` | B-05：有本地引用时仍只报告（引用检查属 0.33）；本地引用文件不变 | 通过 |
| `B06_Manifest_MissingBaselineFile_IsReportedAsUnrepairable` | B-06：基线缺文件 → 精确列出 `Missing`；EMB-2104；拒绝修复 | 通过 |
| `B07_LegacyBaseline_IsTranscribedWithoutTouchingAssets` | B-07：删清单 → legacy 诊断通过并标注；转写只写 `baseline.json` + `.gitattributes`，Assets 指纹不变；重复转写拒绝 | 通过 |
| `B09_Deploy_WritesSelfContainedBaselineGitAttributes` | B-09：基线目录自包含 `* -text` | 通过 |
| `B10_StaleManifest_IsRebuiltFromBaselineCopy_AndPreviewStaysUsable` | B-10：旧版本清单 → 诊断 EMB-2103/可修复/`Manifest` 且只读不写；预览按副本+记录重建；应用后清单推进到新版本 | 通过 |
| `B11_MissingBaselineAndManifest_IsRefusedWithRecoveryPath` | B-11：基线目录缺失 → EMB-2102 + 恢复路径（导入旧原稿/完整部署）；预览拒绝 | 通过 |
| `R01_PatchPreviewAndApply_WriteReceiptsWithHashesAndChoices` | R-01：preview.json 含模板身份/三方 hash/hashVersion/自动决策；apply.json 含结果/写入数/耗时/用户选择；conflict-log.md 含冲突类型与 hashVersion；均不含文件正文；应用后清单与记录同步 | 通过 |

## 回归

| 范围 | 结果 | 说明 |
| --- | --- | --- |
| `Ember.UI.Tests.EmberTemplateBaselineEditTests` | **11/11 通过**（105.0s，job `1d7ba39185a14b15b6400771b0340aee`） | 首轮 10/11：B-01 测试自身把 `source.packageVersion` 误断言为模板版本（实际按设计写框架版本 0.31.0），修正断言后全绿；非产品缺陷 |
| `Ember.UI.Tests.EmberTemplateDiagnosticsEditTests`（0.32-A 既有） | **13/13 通过**（103.3s，job `cb01db7841f64951bbe3b3b856493da0`） | 含参数化 3 例；未改断言行为，仅把一条消息断言改为新措辞（见偏差 5） |
| `Ember.UI.Tests.EmberTemplatePatchEditTests` 定向 13 例 | **13/13 通过**（182.2s，job `c9880075f6394262a63748b3884d58d1`） | 覆盖：补丁提交与本地保留、冲突未决零写入、stale（本地/源/基线/记录）、3 个事务回滚点、基线恢复、补丁不得升级、无变化预览不改字节、提交后清理失败仍返回计数 |
| `Ember.UI.Tests.EmberTemplateDeploymentEditTests` 部署路径 4 例 | **4/4 通过**（16.6s，job `e1bea37fce054ee895cc02d1144e0032`） | 覆盖完整替换部署（不动受管外内容）、外部 GUID 冲突先阻断、受管 GUID 归属替换、补缺部署同路径放行；确认基线目录新增 `baseline.json`/`.gitattributes` 不影响部署投影 |
| 未跑 | `EmberTemplatePatchEditTests` 其余用例、`EmberTemplateSyncPlanEditTests` | 按用户"只跑新增/相关用例、不跑全量"；A 轮全量 100 例约 19.5 分钟，本轮仅定向（见未完成项） |

## 与设计的偏差

1. **身份差异的证明方式**：不新增清单元数据字段，而是把副本 `.meta` 的 `guid:` 行原位替换为清单 GUID 后重算 hash；相等即证明"只差身份"。避免引入第二套身份字段，也让 B-04/B-05 的归类有可复核依据。
2. **`userFiles` 只落结构**：字段已按 §5.2 建模并写入空数组；原件与三方合并属 0.33，本轮不填充。
3. **legacy 行尾修复不自动补清单**：无清单时的修复仍走 A 的整树等价证明路径，只修复行尾并确保 `.gitattributes`；补清单保持显式动作（`TranscribeTemplateDeploymentBaseline`），避免在修复中隐式改变诊断能力。
4. **`hashVersion` 仍不写入 `template.json`**：与 0.32-A 偏差一致；本轮只写 `baseline.json.hashVersion = 1`。
5. **既有 A 用例一条消息断言调整**：`Baseline_ContentChange_IsNotRepairable_AndRepairRefuses` 原来断言"无法在无逐文件清单时证明"，部署已写清单后该措辞不再成立；改为断言 `Content` 分类与"内容变化"，不可修复性、EMB-2104、零写入等行为断言保持不变。
6. **回执目录按 UTC 时间戳**：`<yyyyMMdd-HHmmss>` 采用 UTC（与既有 `deployedAt` 一致）；同秒冲突时追加 8 位随机后缀；预览与应用各自独立目录。
7. **预览/应用期基线校验入口调整**：`ValidateDeploymentBaseline` 从"直接 `EnsureStoredContentMatchesMetadata`"改为"`EnsureForDeployment` + manifest 驱动诊断"，使有清单时的错误带逐文件首个差异；该路径不再产生 legacy 文案。副本与清单都缺失时仍为 EMB-2102。
8. **`ReadAssetGuid` 可见性**：`private` → `internal`，供清单复用；未复制第二套 `.meta` 解析。
9. **补丁最终校验**：`PatchCommit` 的最终校验加入清单有效性（新增），属于 §6.3 要求的"最终校验纳入 manifest"。

## 验证

| 项 | 状态 | 证据 |
| --- | --- | --- |
| Unity 编译 + 域重载 | **通过**（2026-12-12） | 新增文件先经 `AssetDatabase.Refresh()` 让 AssetDatabase 发现（首次 `refresh_unity(mode=if_dirty)` 不刷新新文件，曾报 CS0246），再 `refresh_unity(scope=scripts, compile=request)`；`execute_code` 成功构造并往返 `EmberTemplateBaselineManifest`（`long size` 正确）、解析 `TranscribeTemplateDeploymentBaseline` |
| Console | 编译后与测试后均 0 error | `read_console(types=error)` 返回 0 条 |
| 新增用例 | 11/11 | job `1d7ba39185a14b15b6400771b0340aee` |
| A 既有用例 | 13/13 | job `cb01db7841f64951bbe3b3b856493da0` |
| 补丁定向回归 | 13/13 | job `c9880075f6394262a63748b3884d58d1` |
| 部署路径回归 | 4/4 | job `e1bea37fce054ee895cc02d1144e0032` |
| 仓库 gitattributes | 通过 | 关闭全局 attributes 后 `git check-attr` 仍显示 `Packages/com.ember/Templates~/**` 为 `text: unset`（即 `-text`），证明来自仓库规则 |
| 回执忽略规则 | 通过 | `git check-ignore -v -- .utmp/ember-upgrade/<ts>/preview.json` 命中 `.gitignore:13:.utmp/`；`git ls-files -- .utmp` 为空 |

备注：测试期间 MCP 多次因域重载/忙状态断开，按"30 秒间隔、最多 10 次"重试同一 job，未重复提交测试；最终计数来自 Unity 测试框架。失败首轮留下的 `Library/EmberBaselineTests-*` 夹具体已用 Unity 侧删除，未残留在工作区。

## 未完成 / 下一步

- 0.32-C：计划失效与重新校验（P-01~04）、O==N 身份漂移只保留本地（C-01/C-08/C-09）、封存结构检查（`seal-manifest.json` + EMB-2113，S-01~04）、面板诊断入口。
- 0.33：`hashVersion` 写 `template.json` 与 v2 内容探测、`userFiles` 原件与三方合并、身份差异的引用检查与自动回写、迁移器、基线压缩（0.34+）。
- 本轮未跑的全量回归（`EmberTemplatePatchEditTests` 其余用例、`EmberTemplateSyncPlanEditTests`）留给 0.32-C 或用户明确授权的全量轮次；本轮已覆盖与本切片直接相关的 13 例。
- 未提交、未发布、未 Bump、未改任何消费项目。

---

# 0.32-C 行为收敛切片

- 任务：`20261212-template-upgrade-hardening`
- 阶段 / 切片：实施 / 0.32-C（计划失效与重新校验、O==N 身份漂移、文件所有权默认值、封存结构检查、面板分组与诊断入口）
- 日期 / 时区：2026-12-12 / Asia/Shanghai
- 授权来源：用户 2026-12-12 明确本轮只做 0.32-C（不做 0.33），不做消费端检验，不提交/不发布/不 Bump 真实模板、不改版本号
- 模式：简化模式（当前对话实施与自检）

## 基线

| 项目 | 实际值 |
| --- | --- |
| 仓库 | `G:\d.UnityProject\ember-unity-framework` |
| Git | `main` / `074b886a5`（tag `v0.31.0`），与 A/B 相同，未提交 |
| Unity | 6000.5.4f1；MCP 实例 `ember-unity-framework@dfae45d36eab59e6`（`project/info` = `G:/d.UnityProject/ember-unity-framework`） |
| 工作区既有改动 | 11 个他人资产改动未触碰；0.32-A/B 的新增文件与已跟踪修改均未回退，本轮只在其上增量修改 |
| 已知风险 | 未触碰 `Templates~` 已封存内容（`seal-manifest.json` 只在临时模板目录生成）、未触碰任何消费项目、未改版本号 |

## 实际改动

| 文件 | 变化 |
| --- | --- |
| `Core/Editor/EmberTemplateModels.cs` | `TemplateInfo` 新增 `migrations` / `generatedFiles` / `seededFiles`（随保存/封存/同步写出，内容 hash 不受影响）；新增 `TemplateMigrationDeclaration`（id/version/introducedIn）、`TemplateFileOwnership`、`TemplateSealCheck`（只读结果：HasComparison/PatchLevel/增减/GUID 变化/MigrationDeclared/Blocked/Message/Samples）、`EmberTemplateOwnership`（声明优先 + 约定兜底判定、稳定理由码、中文说明）；`TemplateChangeKind` 追加 `IdentityDrift` / `KeepChildGenerated` / `KeepChildSeeded`（追加在末尾，既有数值不变） |
| `Core/Editor/EmberContentHash.cs` | 抽出 `TryReplaceMetaGuid`（.meta 的 `guid:` 行原位替换）与 `ComputeMetaHashIgnoringGuid`（GUID 归一化 hash），供基线"仅身份差异"证明与引擎"身份漂移"判定共用一套实现 |
| `Core/Editor/EmberTemplateBaseline.cs` | 复用清单模型新增 `seal-manifest.json` 读写：`SealManifestFileName` / `SealManifestPath` / `WriteSeal` / `WriteSealFile` / `ReadSeal`（缺失=首次封存；损坏或自洽失败=只重建不阻断）；原子写抽成 `WriteFileAtomically`；`IsGuidOnlyChange` 改调共享的 GUID 替换实现；**清单 IO 全部改走 `EmberTemplateFileSystem` 长路径边界**（全量回归暴露的 >260 字符缺陷修复） |
| `Core/Editor/EmberTemplateInheritanceEngine.cs` | `TemplateFileFingerprint` 增 `GuidNormalizedHash`（.meta 捕获时计算）；新增 `UnitsEqualIgnoringGuid` 与 `ClassifyChange` 分支：N/C 内容一致且仅 `.meta` GUID 不同 → `IdentityDrift`（自动保留本地），内容也不同的仍是 `ConflictGuidMismatch`；`GetRecommendedChoice` 覆盖三个新 Kind；新增 `ValidateSealStructureChange`（封存前路径集合 + GUID 对比、补丁位判定、迁移声明覆盖判定、EMB-2113 文案）；`Clone` 深拷贝三类声明 |
| `Core/Editor/EmberProjectSetup.Patch.cs` | `TemplatePatchPlan` 增 `StatFingerprint`（受管五根 + 记录 + 基线副本的 路径→长度:最后写入时间）、`StaleToken`（+ 基线/记录 hash、包版本、模板 hash）、`HashVersion`；新增 `CapturePatchStatFingerprint` / `DescribeFirstStatChange` / `CombinePatchStaleToken`；新增只读 `DescribeTemplatePatchStaleness`（面板与测试共用）；`ValidatePatchPlan` 改为"stat 级先判定 + 字节级权威 guard"，统一 `PatchStaleError`（EMB-2107 + 首个变化 + 已写入 0 个文件）；新增 `ApplyTemplateFileOwnership`（声明或约定命中的单元改判自动保留本地）；冲突日志加理由码 |
| `Core/Editor/EmberProjectSetup.cs` | `BumpTemplateVersion`/`SetTemplateVersion` 共用 `CommitVersionMetadata`：先过 `EnsureTemplateSealStructure` 闸门（EMB-2113，被拒时零写入），再在同一事务写 `template.json` + `seal-manifest.json`；新增 `EnsureTemplateSealStructure`（internal，闸门单一入口）与只读 `InspectTemplateSealStructure`（public，供开发面板预检） |
| `Core/Editor/EmberTemplateUpgradeReceipts.cs` | 回执变更项增 `reasonCode`（`IdentityDrift`/`SeededKept`/`GeneratedKept`…），自动决策行改为 `path=choice（理由码）`；回执增 `staleToken`，`hashVersion` 优先取计划绑定的版本 |
| `Core/Editor/EmberSetupWindow.cs` | `EmberSetupWindowContext` 新增 `ProjectChangeToken` 与 `NotifyProjectChanged()`：只有 `EditorApplication.projectChanged` 才推进令牌；聚焦与进出播放模式只 `Invalidate()`（重绘），不再使计划失效 |
| `Core/Editor/EmberProjectSetupPanel.cs` | 补丁区重做：预览后按令牌 + 0.5s 去抖做 stat 校验；失效时禁用"应用增量更新"并显示"首个变化 + 重新预览 / 重新校验"；新增 `自动采用 / 自动保留 / 需决策` 计数与可折叠的自动决策明细（含理由码）；应用按钮同时受未决冲突与失效状态约束 |
| `Core/Editor/EmberTemplateDevelopmentPanel.cs` | "封存模板版本"区新增只读结构预检与缓存：补丁位将被阻断时显示 EMB-2113 文案与样本并禁用补丁按钮；正常时显示"与上一份清单对比的新增/删除/GUID 变化"；新 Kind 的中文文案 |
| `Tests/EditMode/EmberTemplateConvergenceEditTests.cs`（新增） | P-01~P-04、C-01/C-08/C-09/C-10、S-01~S-04 共 13 条（P-02 参数化 2 例） |
| `Tests/EditMode/EmberTemplateSyncPlanEditTests.cs` | 身份场景既有用例改名并改断言（`ConflictGuidMismatch` → `IdentityDrift`/非冲突/保留本地），见偏差 7 |
| 新增 `.cs.meta` ×1 | 由 Unity 导入新测试文件时生成并保留（未手写固定 GUID） |

## 用例与逐条结果

| 用例 | 覆盖 | 结果 |
| --- | --- | --- |
| `P01_LocalChangeAfterPreview_...` | P-01：预览后改本地文件 → 首个变化含 `Assets/Game/Shared.txt`；提交被 EMB-2107 拒绝且零写入；重新预览可用并按当前本地内容应用 | 通过 |
| `P02_BaselineOrRecordChangeAfterPreview_IsStale` | P-02：改基线副本 / 改部署记录 → 分别定位到 `EmberTemplateBaseline~` 与 `EmberDeployedTemplates.json`；提交零写入 | 通过（2 例） |
| `P03_CommitGuardStaysAuthoritativeWhenStatFingerprintLooksUnchanged` | P-03：等长改写 + 复原最后写入时间（stat 级看不见）→ 字节 guard 仍拒绝 + EMB-2107 + 0 写入，本地内容不被改动 | 通过 |
| `P04_FocusAndPlayModeDoNotAdvanceProjectChangeToken` | P-04：`Invalidate()` 不推进令牌，`NotifyProjectChanged()` 才推进；无变化时重复校验结果稳定 | 通过 |
| `C01_IdentityDriftIsKeptLocalWithoutWritingBusinessFile` | C-01：O=N、仅本地 `.meta` GUID 不同 → `IdentityDrift`、非冲突、推荐保留本地、`WillChangeChildContent=false`；提交 0 写入，业务文件与 `.meta` 字节不变；preview 回执含 `IdentityDrift` | 通过 |
| `C08_GeneratedAndSeededFilesAreKeptLocalWithoutPromptOrBlock` | C-08：无声明时按约定判定 `Resources/EmberDebugConfig.asset` → `KeepChildSeeded`、`.../EmberGenerated/Font.asset` → `KeepChildGenerated`；双方修改仍零冲突、零写入、保留本地；回执含 `SeededKept`/`GeneratedKept` | 通过 |
| `C09_IdentityDriftNeverAdoptsParentIdentity` | C-09：身份漂移计划中不出现 `AcceptParent` 应用模式，也无不改内容的自动采用 | 通过 |
| `C10_ClonePreservesOwnershipAndMigrationDeclarations` | R-05 前置：`Clone` 深拷贝三类声明（改克隆不影响原件） | 通过 |
| `S01_PatchSealWithStructuralChangeIsBlockedAndWritesNothing` | S-01：补丁位 + 同 GUID 改名 + 无迁移声明 → `CommitVersionMetadata` 抛 EMB-2113（含 minor/migrations 指引），`template.json` 与 `seal-manifest.json` 都保持 1.2.0 | 通过 |
| `S02_PatchSealWithDeclaredMigrationIsAllowed` | S-02：同改名 + `migrations` 声明 `introducedIn=1.2.1` → 放行（新增/删除各 2 处），封存后 `template.json` 版本 1.2.1、声明保留、清单 treeHash 同步 | 通过 |
| `S03_FirstSealOnlyWritesManifestWithoutComparison` | S-03：无上一份清单 → `HasComparison=false`、不阻断；提交后生成 `seal-manifest.json`（含资产与 .meta 条目、treeHash=contentHash） | 通过 |
| `S04_PatchSealWithContentOnlyChangePasses` | S-04：补丁位 + 仅内容变化 → 结构变化 0、放行、清单推进 | 通过 |

## 回归

| 范围 | 结果 | 说明 |
| --- | --- | --- |
| `Ember.UI.Tests.EmberTemplateConvergenceEditTests` | **13/13 通过**（185.4s，job `031f0344abfa495093dfb385b488b552`） | 首轮全绿，无失败重试 |
| `EmberTemplateDiagnosticsEditTests`（0.32-A 既有） | **13/13 通过** | 同一 job `1e0dc6ff90774c2ca811026b10c2d011` 内 |
| `EmberTemplateBaselineEditTests`（0.32-B 既有） | **11/11 通过** | 含 B-10 过期清单重建后预览仍可用（stat 指纹未把它判成过期） |
| `EmberTemplateMetadataEditTests`（R-05 相邻） | **19/19 通过** | `TemplateInfo` 新增声明字段后保存/克隆/元数据流程行为不变 |
| 补丁定向（stale/冲突/重建预览/raw 换行漂移） | **10/10 通过** | `StalePreview_RejectsLocalChange`、`StalePreview_RejectsChangedInputs`×3、`Patch_UpdatesChangedFiles_…`、`Conflict_NoWritesUntilResolved_…`、`PatchRawNewlineDrift_…`×4 |
| `EmberTemplateSyncPlanEditTests` 定向 3 例 | **3/3 通过** | 身份漂移改为自动保留；场景 GUID 冲突仍为冲突；普通双方修改仍阻断 |
| 合计 | **56/56 通过**（347.4s，job `1e0dc6ff90774c2ca811026b10c2d011`） | 0 failed / 0 skipped |

## 全量回归（用户 2026-12-12 授权）与长路径缺陷修复

用户明确授权只跑 `EmberTemplatePatchEditTests` + `EmberTemplateSyncPlanEditTests` 全量。

| 轮次 | 结果 | 说明 |
| --- | --- | --- |
| 第 1 轮全量 | **93/100**（917.4s，job `614af3b5c2c44583aed180241d81fc54`） | 7 个失败全部是 `LongPaths_*`：`DirectoryNotFoundException`，路径形如 `Project\Temp\EmberTemplateDeploy-<guid>~\Baseline\Assets\GameResource\LongPaths\aaa…/bbb….asset`（>260 字符） |
| 定位 | 堆栈 | `EmberProjectSetup.AddDeploymentBaseline` → `EmberTemplateBaseline.Capture` → `File.ReadAllBytes`；即 0.32-B 新增的基线盘点用了裸 `System.IO`，未走框架既有的 `EmberTemplateFileSystem` 长路径边界。0.32-A 的 100/100 早于该改动，故此前未暴露 |
| 修复 | `Core/Editor/EmberTemplateBaseline.cs` 头部改为 `using File/Directory = Ember.UPMManager.Editor.EmberTemplateFileSystem.*` | 清单捕获、比对、读取、写入全部经 `NativePath`（`\\?\`）转换；枚举结果仍恢复逻辑路径，不改变相对路径、hash 或计划 |
| 复验（7 例定向） | **7/7 通过**（157.5s，job `4176afc6059143be8ddcef5af84a3915`） | 仅重跑失败用例 |
| 第 2 轮全量 | **100/100 通过**（982.2s，job `d7edfc60a52141cb834d4062c6f45e96`） | 0 failed / 0 skipped；Console 0 error；失败首轮残留的 7 个 `Library/EmberPatchTests-*` 夹具已用 Unity 侧删除 |

说明：该缺陷属 0.32-B 引入、0.32-C 全量回归发现并修复；修复只改 IO 边界，不改 hash、分类或计划语义，因此 0.32-A/B/C 的既有用例结论不变（第 2 轮全量已覆盖）。

## 与设计的偏差

1. **声明字段落在 `TemplateInfo`**：`migrations` / `generatedFiles` / `seededFiles` 作为 `TemplateInfo` 的 public 字段实现（设计 §6.1 的 template.json 字段），随保存/封存/父级同步写出，`Clone` 深拷贝。`migrations[].parameters` 未实现（0.32 无执行体，0.33 需要时再加）。
2. **"可解析迁移"的 0.32 语义**：没有执行体注册表，`可解析` = 声明结构合法（id 非空、version>0、introducedIn 严格 `x.y.z`）且 `introducedIn ∈ (from, to]`。未注册 id 的 EMB-2106 属 0.33；因此 S-02 的"已声明可解析迁移"在 0.32 等价于"声明合法且覆盖本版本"，放行视为作者显式确认。
3. **父级同步后的封存不写 seal-manifest**：`ApplyParentSync` + `VersionBumpField` 路径未改，以降低对既有事务/回滚用例的回归面。该路径之后的下一次手动 Bump 仍按"上一份清单 vs 当前树"比较，patch 位结构变化照样阻断，属 fail-safe。
4. **`generatedFiles` 的"仅当 N 删除整目录时提示"未实现**：0.32 统一自动保留本地并在回执记 `GeneratedKept`；删除提示留 0.33。
5. **失效判定的成本取舍**：cheap 判定只做 stat 指纹 + 部署记录 JSON + hashVersion 绑定，不重算包内模板 hash 与基线整树 hash（模板侧由提交期 guard 兜底）；`baseline.json` / `.gitattributes` 故意排除在 stat 指纹外（可重建缓存，避免清单自愈把自己判成过期）。
6. **`DescribeTemplatePatchStaleness` 为 internal**：面板与测试共用，未进 public API；`TemplateChange.Id` / 完整理由码模型仍留 0.33（本轮用 `EmberTemplateOwnership.ReasonCode` 生成稳定码）。
7. **既有用例按需求改断言**：`EmberTemplateSyncPlanEditTests.ThreeWayClassification_GuidMismatchShouldBeRedConflict` 改名为 `...WithSameContentIsIdentityDrift`，断言 `IdentityDrift` + 非冲突 + 保留本地。这是 R-04/C-09 要求的行为变化（设计 §8.4 C-09、§13.4），不是放宽断言。

## 验证

| 项 | 状态 | 证据 |
| --- | --- | --- |
| Unity 编译 + 域重载 | **通过**（2026-12-12） | 新增测试文件先经 `AssetDatabase.Refresh()`，再 `refresh_unity(scope=scripts, compile=request)`；编译与域重载完成（`is_compiling=false`、`domain_reload_after` 有值、`ready_for_tools=true`）；`execute_code` 反射证明新类型/API 已加载：`TemplateSealCheck`、`TemplateMigrationDeclaration`、`EmberTemplateOwnership`、`TemplateFileOwnership`、`TemplateChangeKind` 的 IdentityDrift/KeepChildGenerated/KeepChildSeeded、`TemplateInfo.migrations=List<TemplateMigrationDeclaration>`、`TemplatePatchPlan.StaleToken/HashVersion`、`EmberSetupWindowContext.ProjectChangeToken`，以及 `ValidateSealStructureChange` / `ReadSeal` / `WriteSeal` / `ComputeMetaHashIgnoringGuid` / `EnsureTemplateSealStructure` / `CommitVersionMetadata` / `DescribeTemplatePatchStaleness` / `CapturePatchStatFingerprint` 均存在 |
| Console | 编译后与测试后均 0 error | `read_console(types=error)` 两次均返回 0 条 |
| 新增用例 | 13/13 | job `031f0344abfa495093dfb385b488b552` |
| 定向回归 | 56/56 | job `1e0dc6ff90774c2ca811026b10c2d011` |
| 全量回归（两个 fixture） | **100/100** | job `d7edfc60a52141cb834d4062c6f45e96`（第 2 轮；第 1 轮 93/100 暴露的长路径缺陷已修复，见"全量回归"小节） |
| 工作区隔离 | 通过 | `git status` 仅含 11 个他人资产改动 + 本任务 0.32-A/B/C 改动；`Templates~` 下无 `seal-manifest.json`（本轮未封存真实模板）；`Library` 无残留测试夹具 |
| 测试期断连 | 按规范处理 | 两次测试 job 在域重载/主线程忙时断连，按 30 秒间隔重试同一 job（未重复提交）；最终计数来自 Unity 测试框架 |

## 未完成 / 下一步

- 全量回归已在用户 2026-12-12 授权下执行：`EmberTemplatePatchEditTests` + `EmberTemplateSyncPlanEditTests` **100/100**（第 1 轮 93/100 暴露的长路径缺陷已修复并复验）。
- 未执行真实 Bump（约束：不改已封存模板、不 Bump 真实模板）；seal-manifest 写入与闸门用 `Library` 下的临时模板目录覆盖，真实模板的 `seal-manifest.json` 将在下一次正式 Bump 时生成。
- 0.33：`hashVersion` 写 template.json 与 v2 内容探测、迁移器与 EMB-2106、身份差异的引用检查与"采用模板身份"、`userFiles` 三方合并、升级快照与回滚、批量操作。
- 未提交、未发布、未 Bump、未改版本号、未改任何消费项目。

---

# 0.32.0 发布候选准备（2026-12-12）

实施完成后的候选准备与框架侧自检记录独立成文：见 [release-preparation.md](release-preparation.md)。要点：`package.json` 0.32.0；CHANGELOG / `docs/dev/release-0.32.0.md` / `Dependencies~/release-0.32.0.json` + `manifest-0.32.0.json` / 当前版本指针；八模板兼容声明 0.32.0（内容版本与封存 hash 不变，未生成 `seal-manifest.json`）；`GetCompatibleTemplates()` = 8；相关 EditMode 56/56（job `8f69020ce29c4a32baed4241352f31bf`）；编译/域重载通过、Console error 0。**已按用户 2026-12-12 授权提交并发布：提交 `71433068c`、annotated `v0.32.0`，origin/main 与 peeled tag 一致；未升级任何消费项目。**
