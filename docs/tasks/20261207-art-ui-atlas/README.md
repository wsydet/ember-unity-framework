# 美术资源、UI Prefab 与图集体系修复

任务 `20261207-art-ui-atlas`，2026-12-08（Asia/Shanghai）。**框架及全部八模板修复已通过独立复验；停在发布准备阶段，未发布。** 原始基线为 main / cbc1354aecad970873ece66bed55cba1e19ac3bf；本轮未暂存、提交、推送或打 tag。

## 交付

- [有效需求与范围R2](requirements.md)：用户明确移除消费/隔离Player表现验证，消费端由用户自行处理。
- [实施及最终版本](implementation-report.md)：正式模板保存、封存、继承结果与验证。
- [目录分类与日常图集入口](art-and-atlas-guide.md)：五个公共图集组，source3d另有专属SceneUI组，大图/动态纹理/字体/世界美术边界。
- [可预览、幂等与受保护回退的迁移指南](migration-guide.md)。
- [发布准备与准确剩余步骤](release-preparation.md)：提交后的真实sourceCommit技能bundle重建、推送/tag/发布均未执行。
- [Call-Me-Heartless后续升级材料](cmh-upgrade.md)：本轮未修改消费项目。
- [独立验收与AAT-001返工闭环](acceptance.md)：AC01–AC07通过，保留原失败与限制。
- [关键实施证据](evidence/README.md)、[返工证据](evidence/rework1/README.md)。

## 结论与边界

候选框架0.30.0；base0.13.6、ui-game0.3.7、visual-novel0.23.5、hidden-object0.1.4、lane-defense-2d0.2.5、platformer-2d0.14.5、topdown-2d0.2.5、source3d-2p5d0.7.7。实际候选归属、图集覆盖、GUID/地址、正式hash/父链及相关测试通过；编译/域重载完成，Console错误0，保留原开发夹具警告1。

151项开发内容已恢复并独立逐SHA复核，BuildSettings无差异。任务隔离副本和短暂存均已删除。历史短暂存清理有一项失败的链接检查，未追认通过；当前可核保护文件无损，详验收记录。两次新图集首次打包曾原生崩溃，重启后的新操作打包成功，保留失败回执；根因未定，依用户指令不继续追查，不保证以后首次打包不再崩溃。

TMP Essentials为既有前置，未知拼接/外部/存档地址仍需人工核查；无包体、内存或批次收益承诺。发布、新项目消费验证与消费项目迁移由用户后续安排。

完整本地过程、原始日志、保护备份及阶段记录的归档位置、SHA-256和清理结果见[归档索引](archive.md)。本目录和关键证据可独立阅读，不依赖原聊天或临时工作目录。
