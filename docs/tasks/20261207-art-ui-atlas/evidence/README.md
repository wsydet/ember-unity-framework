# 实施证据索引

本页原列表为首次实施自检证据；最终结论见[独立验收](../acceptance.md)，返工后证据见[rework1](rework1/README.md)及acceptance-round2文件。完整过程、原operationId、原始备份及历史失败已进入[完整归档](../archive.md)，原工作流临时目录已清理；本目录保留交付必需结果。

- [正式模板重算hash](final-template-hashes.json)、[继承图](final-template-graph.json)：八版本与最低框架声明，重算=content=sealed，graph问题0。
- [全八结构审计](template-static-audit.json)：唯一GUID、目录GUID解析、四Atlas成员/packables与基准字节、15Sample与Runtime复用项。
- [序列化引用](template-reference-audit.json)、[精确旧地址](template-private-caller-audit.json)、[审查边界说明](template-private-caller-audit.md)：零缺GUID/旧地址；TMP Essentials外部依赖均基线已有，不是完全自包含声明。
- [最终编译Console](final-compilation-and-console.json)：本轮域重载/MVID与error0。
- [公共15用例](implementation-tests-batch2.json)、[编码+BUI复验26](implementation-tests-batch4.json)、[字体只读1](implementation-font-dirty-tests.json)、[VN皮肤4](visual-novel-skin-tests.json)、[最终契约+HO9](final-template-contract-tests.json)：相关部分用例，非全量、非消费/Player验证。
- [Atlas实际打包](base-final-atlas-receipt.json)：当前Windows目标，completed/packed=true。
- [151恢复](development-drafts-restored.json)、[编译后逐SHA与模板隔离核验](development-drafts-postcompile-verification.json)、[全局BuildSettings恢复](final-build-settings-restoration.json)：150原字节、GamePages只更新必要地址、零夹具泄漏。
- [隔离副本删除](isolation-cleanup.json)：历史仅环境准备，未部署/构建/运行，副本已删除。
- [BUI集成](bui-atlas-integration.md)、[自动编码边界](encoding-import-boundary.md)、[真实注册包](registered-packages-final.json)：共享入口、回执/失败边界与解析包位置。
- [逐文件候选发布范围](release-scope.json)：未暂存/提交/发布；提交后的技能bundle重建仍需用户按正式发布流程完成。
