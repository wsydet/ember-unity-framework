# Ember 0.29.1 发布说明

2026-11-30（Asia/Shanghai），基线v0.29.0。本版交付新寻物模板hidden-object 0.1.1；正式发布身份以origin/main与annotated v0.29.1的peeled commit一致为准。本文描述发布内容与验证范围，候选准备不等于已提交或推送。

## 寻物模板初版

继承ui-game0.3.2，保留两章三关示例、顺序解锁与真实FileIO长期进度。玩家先阅读冻结任务并确认，首次可操作才计时；支持属性条件任务、两种任务队列、二维拖动/点击、道具、结果与同Plan重试，新开局使用新seed。

分布先确定任务/基础库存，按占用大小优先摆放，使用软分区和有限扩容；基础齐全后锁图，以纯小型干扰物补空。保留作者尺寸、已确认密度和最多五屏；提供正式制作中心、可玩区/卷轴及物品动效扩展入口。示例采用基础图形，不含旧项目美术。

模板保持preview频道；消费项目先取得本版框架，再在项目中心显示预览模板并部署寻物模板。升级不会自动覆盖已有业务Assets，须预览并保留定制，不手改manifest/lock或PackageCache。使用与制作见[模板说明](../../Packages/com.ember/Templates~/hidden-object/Assets/Game/Documentation/hidden-object/README.md)和[制作中心](../../Packages/com.ember/Templates~/hidden-object/Assets/Game/Documentation/hidden-object/authoring.md)。

## 内容版本与依赖

| 模板 | 内容版本 | 兼容框架声明 | 父基线 |
| --- | --- | --- | --- |
| hidden-object | 0.1.1 | 0.29.0 | ui-game0.3.2 / e0cdcc1f8db23a24b444ed4a188660b2 |
| base | 0.13.2 | 0.29.0 | 根 |
| ui-game | 0.3.2 | 0.29.0 | base0.13.2 |
| platformer-2d | 0.14.2 | 0.29.0 | base0.13.2 |
| source3d-2p5d | 0.7.2 | 0.29.0 | base0.13.2 |
| visual-novel | 0.23.2 | 0.29.0 | base0.13.2 |
| lane-defense-2d | 0.2.2 | 0.29.0 | base0.13.2 |
| topdown-2d | 0.2.2 | 0.29.0 | base0.13.2 |

hidden-object内容与封存hash均af8546053deae55359a463e0f159d4d1，普通保存内容不变，仅通过正式服务封存patch。其他七模板内容/版本/父谱系不变，同major/minor补丁保留0.29.0兼容声明；未批量重封、重新Load或父同步。

框架公共实现/API与第三方依赖不变，完整manifest只改变框架自身tag。14公共技能/38文件bundle沿用真实源提交3e20e2e9890d7d1e8728f111aa82a65f3cf814cc，没有伪造新sourceCommit。当前开发Assets是加载寻物后的工作副本，含既存夹具删除和本机状态，保留在工作区但不加入本次提交；包内完整快照与必要ParentSnapshot包含消费所需实现和依赖。

## 已验证范围与限制

编辑器基线Unity6000.5.4f1。复用当前相同实现/资源/生成器、内容及父hash绑定的初版V01–V08实施和独立A1证据：真实InputSystem/EventSystem完成三个实际样本、正常失败同Plan重试/新局、关前计时、真实FileIO三条记录退出重进。不是人工手感、手机或独立Windows验收；不以本轮包版本编译冒充新玩法全量测试。正式记录见[交付](../tasks/20261126-hidden-object-distribution/delivery.md)、[独立验收](../tasks/20261126-hidden-object-distribution/acceptance.md)及[后续待办](../tasks/20261126-hidden-object-distribution/backlog.md)。

**旧第三关seed -1413436804在64M下仍AdaptiveQualityUnmet，未修复。** 系统拒绝发布不合格World；正常UI另开局-1133619150成功只证明该次恢复。随机成功率未知，不能保证下一次成功或称失败罕见。Adaptive整job64,000,000计费访问上限不是内存或时间；每native模型/FixedLegacy32M、原质量/供给/独立终验、64MiB owned/32MiB冻结alpha、结构及累计active8秒止损保持。

8ms分片目标仍未通过：历史冷9.5708ms、本次正常第三关8.8907ms。该次正常生成wall约5.061秒、core CPU约1.218秒。完整81矩阵/300压力、冷暖P95/分配、正式自然违规空区补物、补物取消回滚及完整GUI/设备/自定义效果组合按用户决定延期，未签全33AC。本轮不重开这些验证，不新增Windows/真机/消费项目部署或构建。

发布准备仅执行正式模板封存/真实hash谱系核定、包版本加载/必要MCP编译与Console，以及精确候选的共享二进制/字体策略/bundle检查。候选检查与后续独立发布审查、提交及网络结果分别记录，未执行字体强刷、GPU诊断、全局SaveAssets或清dirty；引擎实际导入次数未知。原5GB玩法证据只读保留，不随包重复复制。

完整hidden-object快照（含ParentSnapshot，共2548文件）已在core.autocrlf=false/true两种干净Git检出中逐字节核对，均无LFS指针；正式校验器对两份检出的实际子内容/父快照均返回上述封存hash。保护来自包内既有`.gitattributes`的`Templates~/** -text -filter -diff -merge -whitespace`，不是只以SharedAssets二进制检查替代模板检验。
