# Ember 0.28.3 发布说明

2026-11-23（Asia/Shanghai）。兼容补丁基线 v0.28.2，包 `com.ember 0.28.3`，目标标签 **v0.28.3**。发布身份以 `origin/main` 与 annotated `v0.28.3` peeled commit 一致为准；网络推送及远端核验另有回执。

本版修复模板部署遗漏项目级背景模糊专用图层的问题。仅复制模板资产时，TagManager不在五个模板业务根中，导致安装配置里的层名无法解析，模糊回退为Solid。

## 交付行为

- 首次部署、相同版本/hash的“补齐缺失”、显式完整重新部署及模板补丁更新，按最终安装配置补齐专用GameObject Layer；默认是 `EUIBackdrop0`—`EUIBackdrop3`。已有同名层保留原索引，缺失时优先填高位空闲用户槽，避开FrameworkScene相机掩码。
- 保留业务图层、相机掩码、UI资产、标签、Sorting Layer、URP Rendering Layer及其余项目设置。TagManager与业务/部署身份共用事务，失败一同回滚。
- 空闲槽位不足、重复/内建层同名、相机冲突或不可识别的序列化配置在提交前明确阻止。没有安装配置或空池不处理；开发编辑Load和独立技能更新不修改项目图层。

正式使用说明与当前YAML名称格式、运行时自定义相机等边界见 [Popup背景文档](../../Packages/com.ember/Documentation~/ui/popup-backdrop.md)。

## 版本、模板和依赖

这是向后兼容的部署修复，不改变模板初始内容或运行时API。七模板内容/封存hash和六份ParentSnapshot沿用v0.28.2；兼容声明保持0.28.1。不Load/Save/Bump，不将当前Assets草稿保存到模板。

| 模板 | 内容版本 | content/sealed hash |
| --- | --- | --- |
| base | 0.13.1 | `fff38d81226dc2f71272b6f96503463c` |
| lane-defense-2d | 0.2.1 | `ff212226a16d8df7e574d5b22911bbe4` |
| platformer-2d | 0.14.1 | `c2db6d0f51b94bbb078821186232b5f1` |
| source3d-2p5d | 0.7.1 | `4c0aae98247c2b0cf203c1c82a85a10b` |
| topdown-2d | 0.2.1 | `29ffd5d4c34aa3024f52d30352d23211` |
| ui-game | 0.3.1 | `0edfaca067eb1ec566ba30a6e4d70758` |
| visual-novel | 0.23.1 | `9196c5dfffee821df9f815c03dee9279` |

第三方依赖和可选包目标保持0.28.2。14公共技能/38文件bundle继续使用真实sourceCommit `3e20e2e9890d7d1e8728f111aa82a65f3cf814cc`，不重建技能来源；本版声明的技能revision指向v0.28.3。共享资源使用正式候选字节，工作区原有字体草稿不纳入发布。

## 验证及限制

同一任务源码SHA-256匹配，复用本轮已完成的35个不同EditMode用例：首次/补缺/完整替换/Patch、名称复用/幂等、业务层保留、槽位耗尽、相机冲突和设置提交后的故障回滚。原生图层检查在真实Editor中临时写入新名称，经普通Refresh立即解析为31；finally恢复原始字节和原生层状态。12份设置/字体文件验证前后SHA一致。

中途测试夹具的编译和故障注入问题已修正并定向复验，失败记录保留；旧程序集7项结果不计验收，35项不描述为一次全量绿测。包版本更新后的发布核验、正式模板实际hash、候选二进制/字体/bundle检查及时间账本见[任务记录](../tasks/20261123-template-rendering-layers/README.md)和[发布核验](../tasks/20261123-template-rendering-layers/release.md)。

未全量重测，未构建Player，未在Linux/macOS或移动真机验证。当前修复检查FrameworkScene序列化相机；运行时自建/改掩码、自定义Renderer或管线装配仍须满足后端契约。没有显式字体Import或ForceUpdate调用，实际引擎导入次数unknown。

## 消费升级

通过 `Ember/UPM Manager` 升级框架到0.28.3，不手改manifest/lock或PackageCache。框架升级不会自动修改已部署项目的设置；既有项目在模板版本/hash匹配时执行项目中心“补齐缺失”，即可保留本地业务并补齐图层。新项目首次部署自动配置。不要为获取这项修复完整重新部署有定制的UnityFarm。

消费端需确认四个Layer名称/索引、实际玻璃页面的Blur ready和纹理输出、关闭后的临时相机/纹理释放。本轮发布不包含消费升级；收到新包接入后的验收反馈前，任务保持待消费端验收。

发布声明：[release-0.28.3.json](../../Packages/com.ember/Dependencies~/release-0.28.3.json)、[manifest-0.28.3.json](../../Packages/com.ember/Dependencies~/manifest-0.28.3.json)。
