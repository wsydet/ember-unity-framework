# 20261214-hidden-test-init 实施 r1，需求 r2

2026-12-14，原 /root/template_implementation 按追加授权完成。框架 Unity 6000.5.4f1 实例 ember-unity-framework@dfae45d36eab59e6，embedded 0.33.0，protocol 1，Check 返回空。未提交、未发布。

## AC1 修复

正式 Load hidden-object 0.1.8 后，仅改 Assets/Game/Module/HiddenObject/Tests/HiddenObjectEffectPlayerTests.cs。移除类级静态 ROOT，唯一写报告的 DefaultCertificate_ActualMatricesRecaptureDuringRecoveryAndWrong 在写出前才查询 NUnit WorkDirectory。空白或 null 时回退 Path.GetTempPath()，用 Path.Combine 拼接原子目录和文件名。保留所有测试、断言和报告内容及文件 BOM。未改业务逻辑。

## AC3 真实 NUnit

evidence/nunit.json 包含作业 60194d7900c2432b99c0f167fc6a0891 的 EditMode 结果及叶节点。3 passed，0 failed，0 skipped，总计 1.309 秒。ConsumerInvalidOutput_IsNeverAppliedAndDisposesWithoutSessionAccess、ConsumerResetFault_IsContainedOnCancelAndResumeAndDisposesOnce 两条原先失败用例实际执行，输出预期故障降级警告。DefaultCertificate_ActualMatricesRecaptureDuringRecoveryAndWrong 通过，临时目录 HiddenObjectTests/HiddenObjectEffectPlayerTests/default-certificate-recapture.txt 于本次 13:15:01 生成，474615 samples、864 captures。报告副本在 evidence/。未全量测试。

两次加载均通过 MCP 主动请求 scripts 编译，项目中心观察到完成与新域。源码修改、VN 恢复均用普通 AssetDatabase.Refresh() + RequestScriptCompilation()，验证更新 MVID 和 idle，四次编译后 Console 均无错误警告。Game.HiddenObject.Tests 新 MVID f7d3150b-3a10-48c9-a807-9d53666b8e9f。证据见 evidence/ 下两个 *-load.json、hidden-test-edit.json、vn-restored.json。无显式字体重导入，实际引擎导入次数未知。

## AC2 保存、封存和恢复

evidence/results.json、各 operationId.json 和 progress.md 记录 6 次独立操作，全部 completed。长调用按原 ID 查询，未重放。Save 预览仅包含测试文件，该文件 SHA-256 73FF9094E33D9CF6227233B3ED0647E78700E71A99FA1764DFC7C29B8271738B 与实测源码相同。普通保存后版本 0.1.8、封存 hash 04649c14469065b182048c613bde2a49 不变，实时 hash ac9f64be84e613ddc779e0d06e147812。按用户 r2 授权正式 patch Bump 为 0.1.9，实时与封存 hash 均 ac9f64be84e613ddc779e0d06e147812，父级保持 ui-game 0.3.11。模板记录见 evidence/template-before.json、template-save.json、template-after.json。恢复 VN 后另做只读 Load 预览，0.1.9 状态 preview，无 blockers，未再次切换，见 evidence/loadable.json。

独立备份在 .utmp/ember-task-archives/20261214-hidden-test-init/，vn/、index.json、VisualNovelSaves/、saves.json、setup.json、status.txt、restored.json。正式切回 visual-novel 0.23.11 后，在原场景恢复后核实待覆盖 40 项均仍为原模板投影，恢复 21 C#、10 Markdown、8 字体和 1 日志配置。含五根、Editor、根 meta、.agents 技能和状态、EditorBuildSettings 共 15676 项对照差异 0，仅忽略中心管理的 loadedAt 和 installedAtUtc 值，未回写时间戳。存档 39 份按路径和 SHA-256 全匹配。唯一 FrameworkScene 已加载且活动，场景及日志配置 clean，VN 编辑身份与 hash 未变，未保存或升版 VN，未恢复瞬态 Selection/Undo。见 evidence/setup-final.json 和 restore-check.txt。git 状态与备份相比只新增寻物测试源码一条，既有寻物模板 metadata 与 seal-manifest 已由项目中心更新。
