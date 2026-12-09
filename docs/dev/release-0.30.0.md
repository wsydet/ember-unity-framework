# Ember 0.30.0 发布说明

2026-12-09（Asia/Shanghai），基线v0.29.1。本版统一图片/UI Prefab交付规则与SpriteAtlas维护，改变字体输出布局并修复Windows Patch提交投影时序；正式发布身份以origin/main与annotated v0.30.0的peeled commit一致为准。本文描述发布内容与验证范围，候选准备不等于已提交或推送。

## 美术资源与图集

新增共享美术目录/交付规则：Runtime与Sample有明确资源输出，示例Prefab及私图退出默认Resources，正式公共对话框/组件和开发GM保持各自职责，BUI/Maker、图片表、EUI创建/重生成与模板作者工具共用同一套规则。入口见包内[美术资源与图集](../../Packages/com.ember/Documentation~/resource/art-and-atlas.md)。

SpriteAtlas提供只读检查、预览、生成更新、当前平台重打与可查询回执；保留已有GUID、有效成员和平台参数，不回退作者平台设置。同时新增保GUID迁移、准确消费者候选、同ID重入、原字节调用方变更与受保护回退；未知动态地址与表生成仍需明确审查，不自动猜测。

## 字体扁平布局

字体输出改为扁平目录，并以Importer.userData承载身份，补齐复用/歧义判定、旧引用迁移和重复执行幂等；hidden-object模板的UI Builder两处路径随之调整。hidden-object因此重新保存并封存为**0.1.5**，父ui-game 0.3.7不变。

其余模板的旧布局字库只做了只读审计，**未批量迁移**（8个正式模板各8个旧布局字体，7个ParentSnapshot各8个）。因此不能把本版理解为全部模板字库均已迁移；这些模板继续按原布局交付，升级不会自动改写已部署工程的字体资源。

## Windows Patch提交投影

模板补丁提交原先在"最后数据组"阶段扫描整个Assets，把基线误算为最后数据组、把部署记录当作辅助目标。本版改为数据阶段五根投影校验，并在全部落位后做最终辅助目标校验，部署记录`.meta`纳入保护；复用既有GUID、回滚与Recovery，不为补丁改变通用事务语义。

## 包内EditMode失败修复

修复上一版留下的包内测试失败，覆盖六类根因：构建目录依赖、FSM测试授权与元数据缓存、关卡及对象/房间图扩展的前置与idle等待、并发事务SessionState门禁前移、LoadScene `OneTimeSetUp`场景身份、Skill回滚时序。Windows同卷目录恢复对访问拒绝（5/32/33）最多再试两次（25ms/75ms），不改ACL、不用复制代替移动。

## 内容版本与依赖

| 模板 | 内容版本 | 兼容框架声明 | 父基线 | 封存内容hash |
| --- | --- | --- | --- | --- |
| base | 0.13.6 | 0.30.0 | 根 | 76054a1d41f84890a72fa222447b8b43 |
| ui-game | 0.3.7 | 0.30.0 | base0.13.6 | d43550f15f718fd8abc771bbe6daa8df |
| visual-novel | 0.23.5 | 0.30.0 | base0.13.6 | 9c71780e44e179d59d547c8c558e79f9 |
| hidden-object | 0.1.5 | 0.30.0 | ui-game0.3.7 | 07850205e132abd99793105c17bbac19 |
| lane-defense-2d | 0.2.5 | 0.30.0 | base0.13.6 | 7a487bc0c733c3497d25289b96dc2349 |
| platformer-2d | 0.14.5 | 0.30.0 | base0.13.6 | 69603150f446ac5eb2cb9f9f507c8f40 |
| topdown-2d | 0.2.5 | 0.30.0 | base0.13.6 | cb1f2ab8ed330714fd272315258acc8d |
| source3d-2p5d | 0.7.7 | 0.30.0 | base0.13.6 | 898ba553aa4aadc1117a241d5714c86c |

八个模板均按正式项目中心完成保存、封存与父级同步，内容hash与封存hash一致。框架由0.29.1升到0.30.0属minor变更，全部模板的兼容声明同步到0.30.0。

框架公共实现与第三方依赖沿用0.29.1基线，完整manifest仅改变框架自身tag。14公共技能/38文件bundle因技能源变化按真实提交重建，未伪造`sourceCommit`。

## 已验证范围与限制

编辑器基线Unity6000.5.4f1。每批代码改动后通过Unity MCP显式请求`refresh_unity(scope=scripts, compile=request)`，确认程序集重建与Ember.Core.Editor的MVID变化（b69798a1 → f928b196 → 9feb9891 → f9b7faa2 → 6e775784 → 4f532eaf），Console非MCP错误0。

包内EditMode共1585项，按程序集分组验收，0失败、1跳过：

| 分组 | 结果 |
| --- | --- |
| Ember.UI.Tests | 814（813通过、1跳过） |
| Ember.Core.Fsm.Tests | 130/130 |
| Ember.LevelAuthoring.Tests | 53/53 |
| Ember.BuildPipeline.Editor.Tests | 49/49 |
| 其余包内程序集（10个） | 424/424 |
| 工程Assets下测试程序集（9个） | 115/115 |

跳过项是`EmberTemplateFileSystemEditTests.Owned_LinksAreRejectedWithoutFollowingTargets("file")`，Windows无symlink创建权限（Win32 1314），属既有环境限制。

**单轮连续全量不可用**：`EmberBuildProfilePersistenceTests`修改活动Build Profile的脚本宏，Unity必须重编译并重载域，测试框架按设计中止整轮；三次尝试都停在1239/1585。因此门禁采用按程序集验收，并额外做了顺序回归：BuildPipeline+FSM+LevelAuthoring 232/232、BuildProfile夹具+五个LevelAuthoring类65/65。UI组曾在满载下一项`ControlledClock_…`触发180秒超时，单独运行1.2秒通过，重跑整组后无失败。

本版未做消费端部署、Player构建、非Windows与真实模态弹窗验证；引擎实际导入次数未知；新图集首次打包的原生崩溃与并发回收的外部锁持有者两项根因仍未定，不因本版通过测试而视为已修复。

## 发布准备边界

发布准备只执行正式模板封存与真实hash谱系核定、包版本加载、必要MCP编译与Console读取，以及精确候选的共享二进制/字体策略/技能bundle检查；未执行字体强刷、GPU诊断、全局SaveAssets或清dirty，引擎实际导入次数未知。消费项目升级、独立Windows/真机验收与Player构建均不在本版范围，由项目作者另行安排。
