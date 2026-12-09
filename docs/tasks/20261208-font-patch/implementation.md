# Ember 字体扁平布局补丁：实施与自检

日期：2026-12-08 实施，2026-12-09 收尾（Asia/Shanghai）。用户指定当前对话实施、自检，不创建阶段对话或子代理。框架与 hidden-object 模板配套修改；不修改消费工程或 PackageCache。

## 状态与发布边界

字体实现、相关测试及 hidden-object 正式维护已完成。包内全部 EditMode 已获用户明确授权并实际运行完毕：1463 项，1371 通过、91 失败、1 跳过，未满足包内全绿条件。当前为自检，未进行独立或消费端验收；整体验收仍有未满足项。

全量原作业 ID：`6c6233cfddcc42c495565f376c943bde`。范围为包内 15 个测试/夹具程序集，列表保存在证据 `editmode-assemblies.json`。失败分组为 BuildPipeline 4、FSM 26、LevelAuthoring 35、UI 26；两个字体相关测试类未出现在失败/跳过清单。跳过 1 项为文件 symlink 创建权限不可用（Win32=1314）。完整逐项信息见[全量失败清单](full-editmode-failures.md)，原始堆栈见证据 `full-editmode-result.json`。

没有修改前全量基线，不能宣称这些失败均为预先存在。具体包括 BuildPipeline 测试目录不存在、扩展未启用/测试时无法保存扩展、LoadScene OneTimeSetUp 失败、目录嵌套拒绝及独立 Skill 回滚字节差异。本轮不扩展修改无关模块，也不以关闭门禁使全量变绿。工具报告测试 durationSeconds=97.8731759；作业时间戳的墙钟间隔为 1650.614 秒，包含等待/阻塞。全量期间出现 Untitled 保存弹窗，用户明确选择 Don’t Save 后继续原作业，未重启测试。

包保持未发布 `0.30.0` 候选。没有修改包版本、CHANGELOG，没有暂存、提交、推送、tag 或发布。统一补丁候选 `0.30.1` 的版本与合并发布准备交统一收尾对话。

## 实现与验收对应

| 要求 | 最终行为与证据 |
| --- | --- |
| R01 扁平布局 | `outputFolder/源文件名`，保留空格、扩展名、` SDF` 后缀；不再创建每源 GUID 子目录。常量和两个公开入口签名不变。 |
| R02 身份 | CopyAsset 后明确覆盖 Importer.userData 为 `ember-font:<32位源GUID>`；WriteImportSettingsIfDirty 后从 Importer 读回。夹具具名导入后标记仍保留，无需 JSON 字体映射文件。 |
| R03 复用/冲突 | 扫描输出目录 TMP_FontAsset 按身份复用；同源多个副本明确抛歧义。未知身份不能按文件名复用；同名使用短 GUID 回退，回退占用异常包含源/目标路径与身份。无效生成标记明确列人工处理。 |
| R04 旧引用迁移 | 在普通 Assets 字体提前返回之前识别旧布局；目录 GUID、真实源、文件名、sourceFontFile 和副本材质/Atlas 子资源归属必须吻合。Catalog 已引用旧副本也通过 MoveAsset 迁移，保 GUID 和子资源 FileID。仅删除验证为空的旧目录。 |
| R05 图与幂等 | 保留隔离检查、fallback/字重递归重映射、循环前先登记、复制 Atlas 显式绑定、构建清理标志。旧图通过移动保引用，不重写已有字体表。第二次执行返回 0，测试同时核字体/meta 字节及修改时间。 |
| R06 普通项目字体 | 输出目录普通自有字体不搬、不打标；源字体、用户字体和已有副本不覆盖。无法确认的旧布局对象报告人工处理，不猜 GUID。 |
| R07 Builder | hidden-object 两处路径改为项目字体库皮肤 2/槽位 1 解析，调用现有 EnsureProjectFonts 确认项目资源，不猜另一条字体路径。 |

实现文件：`Packages/com.ember/UIExtension/Editor/UIExt/EmberWritableFonts.cs`。说明：`Packages/com.ember/Documentation~/manual/font-skins.md`。

相关测试：`EmberWritableFontsTests` 与 `AlibabaFontIntegrationTests`，最终作业 `b1a515b2b73a41a89cff68915dea3d9f`，15/15 Passed，0 失败、0 跳过，测试执行耗时 59.1604352 秒。覆盖同源多槽、同名不同源、短 GUID 回退再冲突、未知资源/未知 TMP、重复身份、无效标记、真实旧 Catalog 引用、Prefab 引用及子资源身份、空目录清理/非空目录保留、源与旧副本混合引用、第二次无字体/meta 写入、循环/字重/fallback 和 Alibaba 字形链。

使用原 `Assets/EmberWritableFontsRegression` 夹具，SetUp 拒绝覆盖已有目录；TearDown 仅清理本次成功创建的夹具。Alibaba 原断言保留并新增扁平路径、标记和隔离核对。

## Unity 编译证据

Unity 6000.5.4f1，embedded `Packages/com.ember` 0.30.0；唯一连接实例 `ember-unity-framework@dfae45d36eab59e6`。

最终代码批主动调用 `refresh_unity(scope=scripts, compile=request)`，确认完成事件、域重载、idle、非 compiling/updating 后读取 Console：0 编译错误。

- 字体 Editor 程序集 MVID：`e0c7820b-ce0e-426b-96dc-264c07844543`。
- 字体测试程序集 MVID：`8b0b5daa-40e7-45fc-bcb5-dc70f76dedb8`。
- 本轮编译开始/完成/域重载后 unix ms：1796743057604 / 1796743059715 / 1796743064117。
- AutoRefresh 恢复状态：`autoRefreshHeld=false`。

全量测试结束并恢复测试副作用后，再通过普通 Refresh 与主动 RequestScriptCompilation 完成最终确认：编译开始/完成/域重载后 unix ms 为 1796745103325 / 1796745104887 / 1796745110213，两个程序集 MVID 与上列相同。编辑器 idle，FrameworkScene 为唯一活动场景且 clean，AutoRefresh 未持有；Console 的 `error CS` 查询为 0 条。此查询不抹去或代替上方失败测试记录。

没有整包 ForceUpdate 重导。恢复原开发 Assets 时使用普通 AssetDatabase.Refresh 后显式请求编译。夹具副本一次具名 ImportAsset 验证 userData；源缓存恢复后另对 NovelSerif 进行一次具名导入。引擎实际导入次数未测量，不声明零导入。

首轮空路径误判已修复：默认 AssetPathToGUID 会返回本会话已删除路径的缓存 GUID，MCP 实证同路径 File.Exists=false、默认仍返回 GUID、OnlyExistingAssets 返回空。占位判定使用 OnlyExistingAssets；随后相关回归通过。

## 模板正式维护

使用 ember-template-version 的正式项目中心 public JSON API。能力检查 `template-maintenance-v1` 无缺项；GetCapabilities 为 protocolVersion=1、sourceProject=true、实际工程/embedded 包路径正确。

| 动作 | operationId | 结果 |
| --- | --- | --- |
| Load hidden-object | 8b0a3968a55240d5b0fca7b62e035511 | 文件提交、导入、编译观察、清理完成，等待具名恢复后收束 |
| scene_restore hidden-object | 1f05d052f8bb4cabb6d91935528f7384 | completed |
| Save hidden-object | 0ff77eb1f1594dafaf80445c47be8f04 | completed；预览仅 HiddenObjectUIBuilder.cs 一项，无夹具/字体/其他开发差异 |
| Bump hidden-object patch | 2aeb84c5f541487ca68425056f3a34a6 | completed，0.1.4 → 0.1.5 |
| Load base | 58cebf4e25124dafaeced784d5c475bb | 文件/导入/主动编译完成；场景恢复曾被新增目录 meta 阻断 |
| scene_restore base | 2eec8987e79b4350a28ff06705235999 | 用户具名恢复例外后 completed |

hidden-object 最终 contentHash/versionedContentHash：`07850205e132abd99793105c17bbac19`。父 ui-game 0.3.7/hash `d43550f15f718fd8abc771bbe6daa8df` 未变；hidden-object 无派生模板，本轮无需父同步，不执行无影响模板的 Save/Bump。包版本不变。

没有直接编辑 Templates~、ParentSnapshot~ 或 hash。Builder 仅在正式 Load 和 scene_restore 完成后的 Assets 维护源修改，经中心 Save/Bump 写入快照。模板源码已实际编译，新 hidden-object 程序集 MVID `c99d9bed-02b7-4483-a735-6cfe7feb3d38`，Console 无错误；未运行会重建正式 UI 的 LayoutAndBind/AdaptSettings。

## 开发差异保护与具名恢复例外

开工工作区 1790 项差异，已保存 status-before 和 before.patch，保留美术整改与 Patch 提交时序修复。切换前备份 1152 个文件、34597957 字节；正式返回 base 后恢复 151 项差异，1150 个原受管文件/meta SHA-256 完全一致。正式 editing 记录保留中心本次 Load 时间戳，不手改回旧值。当前正式身份 base 0.13.6/hash `76054a1d41f84890a72fa222447b8b43`。

base 导入在三个既有夹具空目录生成 15 个目录 `.meta`，触发 `scene_business_changed`。只读重算证实，仅排除这 15 项即恢复原冻结指纹 `a9915cfbbb6789ed73467d448c5b65a2cc074ccbc207321c84eb837dd62c8c16`。用户明确授权一次例外后，暂停 AutoRefresh，将这 15 个新 meta 移到任务备份，通过正式 scene_restore；之后恢复原开发差异及原 meta，再恢复 AutoRefresh。未更改门禁或 journal/hash。其余 Load 提交至 scene_restore 期间冻结受管 Assets 写入。

编辑器过程中 NovelSerif 源出现 U+2026/U+005F 两个动态缓存字形的额外变化，保存了变化证据；该源开工无差异，已恢复原字节并具名导入。恢复后 SharedAssets/Fonts 无 Git 差异；具体触发时点未独立定位，不归因于已证实的单一步骤。

全量结束额外恢复 `Assets/Resources/EmberDebugConfig.asset` 的原字节，并备份移走测试新建的空 `Assets/Settings/Build Profiles` 目录及 meta（创建时间晚于本作业开始，目录已核空）。原受管文件最终再次核对，1150 项无不一致、无额外受管文件。主分支为 main，HEAD `cbc1354ae`；未暂存任何内容。

全量的 GUI 测试还重生成了 `docs/dev/level-object-resolution-20261027/gui/buttons-before.png` 和 `scene-range-3x7.png`。开工 status/before.patch 证明这两项原本 clean；已保留新生成图作为证据，并从本地 Git LFS 原对象核 SHA-256 后恢复。Git LFS clean 过滤器因 `.git/lfs/tmp` 写权限失败时，没有放宽权限或写索引，改为普通文件差异排除 LFS，再独立逐内容核对 LFS 文件。

最终 892 个已跟踪 LFS 路径按 HEAD 或开工差异中的对象身份/删除状态核对，0 不一致；开工既有的 3 项删除继续保持。测试还触及历史 `samples.csv` 的换行，已保留副本并恢复其 clean-at-start Git 基线。最终非 LFS 差异与开工逐块比较，只剩本补丁文件、hidden-object 中心维护输出及正式 editing 时间戳；既有美术整改和 Patch 时序修复差异保持。

## 全仓只读布局审计与未覆盖边界

扫描发现 8 个正式模板各有 8 个旧布局字体，7 个 ParentSnapshot 各有 8 个，当前 Assets 有 8 个，共 128 个路径。唯一正式 C# 旧硬编码为 hidden-object Builder 的两处，现已通过中心流程消除；其余命中是历史验收记录。上述旧生成资源仅只读审计，未批量迁移其他模板。模板实际字体的迁移可由项目字体库/指定 Prefab 入口定向执行；不能把框架升级或 Builder 路径修复写成全模板字库均已迁移。

未更改消费项目、PackageCache，未创建独立 Unity/Player 或嵌套 Unity 消费验证项目。用户补充明确：消费端部分交消费端验证。本轮现有包内测试使用的临时目录/事务夹具只提供单元回归证据，不作为消费端验收；消费端结果尚未取得。原91项失败随后在本对话继续处理，修复及定向复测证据见[失败修复记录](../20261209-editmode-repair/implementation.md)。用户最新要求“不要全量重测，只测试失败的部分”，已停止全量并只做定向回归，不宣称整个包全绿。版本、CHANGELOG及最终发布检查仍交统一收尾；消费端验收由消费端进行。

本任务证据与恢复材料保留在 `.utmp/font-patch-20261208/`。完整本地证据包为 `.utmp/ember-task-archives/20261208-font-patch/evidence.zip`，SHA-256 登记于同目录 `archive-manifest.json`；包内 `evidence-index.json` 逐文件登记大小及 SHA-256。项目 `.gitignore` 的 `.utmp/` 规则已核，归档没有受 Git 跟踪。因包内全绿尚未满足，本轮保留恢复材料，不清理或标记整体验收完成。

证据 ZIP SHA-256：`53C67735B0C6CEE42041CDDC6A41D974B151A1834B099F1A5B03C06E8EF13124`。归档内 1228 个证据文件已逐项核大小和 SHA-256，0 不一致；验证回执为同目录 `archive-verification.json`。
