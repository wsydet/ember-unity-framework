# 20270101-consumer-dirty · Windward 消费端复验

2027-01-01 r1，框架自检，待消费端验收。小型，单一消费端检查入口。主责 ember-unity-framework，main c4344b6fd，嵌入 com.ember 0.37.17 加本轮未发布工作区修改，编辑 platformer-2d 0.14.14。遵循包内 Documentation~/maintenance/ai-workflow.md 与 ai-handoff-template.md，当前对话合并记录，待反馈保留证据。原有项目设置、字体、模板工作副本与其他任务不在修改范围。未提交、发布、升级或部署。

用户报告 0.37.1 / 0.14.13。v0.37.1 标签尚无字体续办例外。本次只读核对 Windward 的 packages-lock、包清单和部署记录为 0.37.17 / 0.14.14，采样时 TMP_SDF 干净。两个编辑器均为 Unity 6000.5.4f1。当前 Windward 不含本补丁。

## r3 本地版本提交（2027-01-01）

按用户要求纳入框架 0.37.18 本地版本提交。复用 r2 同一实现与测试的编译、回归结果。模板、公共技能及第三方依赖未变。未推送、发布或升级消费项目。下文未提交状态均为当时记录。Windward 待验收。

## r2 提交前复审（2027-01-01）

R01–04 范围不变。复审发现受管 Shader 和动态字体在只读预览仍会误拦截。现按[消费端检查规则](../../../Packages/com.ember/Documentation~/maintenance/project-operations.md#消费端资源检查)分阶段判断。受管 Shader 在 Apply 和最终写入回调两次核对候选。预览不授权写入。字体写入及普通续办仍保守阻断。其他导入资源缺少可靠证明时保留拦截。下方 r1 的哈希和预览结果仅作历史对照。

- ConsumerPlanService.cs SHA-256 为 371E929FD7A1BE6C273634BA1991AF23116735893D08B098112A63A5772A7267，ConsumerPlanService.Apply.cs 为 AE6E69CAFE21EE86B014C00CB5719F96A1C1C8969A0BD028097A20E8FB7D56B3。
- Unity MCP scripts compile=request，编译完成 1798810589209，域重载 1798810613034，ready，MVID d3139036-6a29-49a2-8bed-6ea6ae2f9cad。现场连续预览检查与刷新后续办检查通过，写前阻断动态字体。测试后普通 Refresh 再查，连续预览检查通过。未执行消费 GUI 和真实部署。
- 首轮 94e70e3adf644e58a3359d1498df4860 初始化超时，确认结束后重跑 d4beb633bf124553a106e29f1b839cf1，EditMode 4/4 通过。覆盖两类路径、相同候选及源或 meta 改变和缺失、材质、TextAsset、ShaderImporter、字体及其导入器。Console 无错误，保留既有 CS0105 与初始化超时警告。Inspector 未应用草稿仍待 Windward 手测。
- Windward 追加复验受管 Shader 的只读预览、候选原样保留及源或 meta 改变时写前阻断，动态字体预览与写入分别核对。真实事务须另有授权。待反馈，未提交或发布。

## r1 框架证据与限制

- R01 / AC01 旧逻辑把所有持久 Dirty 对象视为待保存源文件。框架现场 9 个 Shader 命中，包括 TMP_SDF 和其他厂商资源，均为 NotEditable 外部主对象，ShaderImporter 干净。普通刷新前后 TMP_SDF 计数 1→1。另一个干净的移动版 Shader 创建临时材质并同步编译 Pass 后计数 0→0。检查项目中心未发现直接置脏 Shader 的调用。编译与测试后同组计数 1→3 或 2→6，单独脚本域重载前后 TMP_SDF 为 3→3，EditorJsonUtility 文本 GetHashCode 同为 2041179154，依赖哈希同为 a7d1a00888b5df487cb54690041c830c。仅作观察。未定位首次置脏调用，不能归因于编译、导入或某个插件。新建测试 Shader 显式置脏用于验证判据，不代表复现引擎触发源。
- R02 / AC02 [检查实现](../../../Packages/com.ember/Core/Editor/ProjectCenter/ConsumerPlanService.cs) 的工作区 SHA-256 为 03B5DC418522867FB966699972ED5CA0C50CF6343D68009F4E9816C6A5270ED2。按[检查规则](../../../Packages/com.ember/Documentation~/maintenance/project-operations.md#消费端资源检查)限制只读范围。EditorInput 供 Preview、Verify 使用，Apply 写前再 Verify。清单修复和恢复直接调用 CheckEditor，Continue 依据 AfterRefresh 复核。场景检查未动。未执行真实写入事务。
- R03 / AC03 MCP scripts compile=request，完成时间戳 1798809901328，域重载 1798809921157，ready，Core Editor MVID f9637e1c… → c7d0b50b-3f23-4fb4-9cfa-557145e14b0c。Console 无错误，有无关 EmberLevelAuthoringTests.cs:5 CS0105。EditMode dc39da32c1f4428b9c0fb692cd9d627b 4/4 通过，含 ReadOnlyImportKeepsDirtyButProtectsAuthorAndImporter 两阶段、OnlyCommittedFirstDeploymentAfterRefreshCanIgnoreTransientAtlas 和 SnapshotOnlyActionsKeepImportedFontTextureReadOnlyAndRejectAuthorAssets。测试后 Console 无警告或错误。测试仅清理自建夹具，未保存用户资产。未测引擎导入次数。
- R04 / AC04 域重载后直接运行 CheckAssetChanges(false,false,true 三次分别调用) 均通过。字体测试后普通刷新再查，普通阶段保护受管 LiberationSans.ttf 的 Font Texture，续办阶段通过。框架嵌入身份禁止消费预览，未绕过身份执行完整 GUI、保存项目、重启或消费写入。当前字体现场保留。

## Windward 回归步骤

1. 等获授权发布并通过正式 UPM 渠道接入包含上述修复的版本后，记录实际包来源、提交、活动模板、Unity 版本和 Console。保持模板版本不变。勿编辑 PackageCache。
2. 在项目中心选择当前可用的预览操作，记录操作名，连续预览两次。人工确认要保留的编辑已保存后再预览，普通刷新结束后再预览，重开编辑器再预览。每次只查看计划。核对目标 Shader 的对象与导入器状态、源和 meta。满足规则且无其他阻断时应正常显示计划，不要求 Dirty 消失。若对象始终干净，记录未复现。
3. 分别以可控场景、材质、Shader 导入设置做未保存修改，包括 Inspector 待应用状态。每次应准确拦截且修改仍在。由作者确认并保存或应用后再验证。记录是否出现受管字体或其他独立阻断。不要为通过检查丢弃修改。
4. 后续有授权的真实部署、补丁、补齐、基线修复或续办时，核对写前新增编辑会阻止继续，刷新后只按原回执续办。无相应操作时注明未覆盖。向本对话反馈 AC01–04 的环境、操作、诊断全文、截图及结果，失败保留现场。
