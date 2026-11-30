# 寻物模板初版交付

2026-11-30，Unity 编辑器验收。用户确认的初版 V01–V08 已由实施自检和全新对话独立验收通过；本记录承接原任务的有效范围变更，不代表原 R6 全部 33 项 AC、随机成功率或性能矩阵通过。证据归档状态见[归档索引](archive.md)。

模板可作为消费端制作寻物游戏的初版基础：继承 UI 模板，提供两章三关示例、顺序解锁和长期进度、关前任务确认、属性条件任务、拖动与点击、胜负与道具，以及可配置生成和消费端扩展入口。示例使用基础图形，没有迁移旧项目美术。

## 本次确认的能力

| 验收项 | 结果与覆盖 |
| --- | --- |
| V01 编译 | 最后一次显式 Unity MCP 编译及域重载完成；独立验收核加载程序集与冻结一致，Console error 为 0。 |
| V02 正式入口 | 从 FrameworkScene 正式进入首页、选关；两章三关及顺序解锁正确。独立验收新增一次真实首页→选关输入烟测。 |
| V03 关前确认 | 准备和任务阅读期间不创建计时会话；玩家确认并首次可操作时 active=0，初始时间完整。第三关阅读约48秒未扣时。 |
| V04 三关玩法 | 通过 InputSystem/EventSystem、正式物品命中与结算完成三个实际样本；覆盖拖动、点击、误点、任务推进和胜利。 |
| V05 重试与新局 | 正常失败后重试保持同 Plan/seed，重置局内状态；新开局取得新 seed。 |
| V06 真实进度 | 真实 FileIO 独立验证档保存三条完成记录；退出 Play 并从 Framework 重进后读回 records=3，统计和解锁保持。原用户档未被验证进度覆盖。 |
| V07 交付卫生 | 55项任务私有源已隔离留档；临时接线、输入设备和持有对象释放。原字体数据、场景内容、输入及受保护磁盘内容核对一致。 |
| V08 保存与验收 | 正式普通 Save completed，Active=Saved；378项源、236项资源指纹冻结一致。独立 A1 已通过当前范围。 |

三关由实施 I5 与 I7 的真实行为原件组成；独立验收审查动作、生产 EventSystem 调用栈、截图、存档 commit 和实体进度文件，没有再生成或重玩三关。自动化输入经过实际输入系统；这不是人工手感、手机或独立 Windows 包验收。

| 关卡 | 实际 seed | 完成任务 | 误点 | 局内 active 秒 |
| --- | --- | --- | --- | --- |
| c01-l01 | -771004023 | 3/3 | 1 | 4.1380343 |
| c01-l02 | -699297438 | 5/5 | 0 | 5.4000623 |
| c02-l01 | -1133619150 | 6/6 | 0 | 5.1454644 |

第三关原始轨迹是 **10次正确点击、2次拖动，共12项动作**；一个物品可推进多项任务。实施正文原“11次正确点击”已按 A1-V1-001 更正，原正文备份和原始轨迹保留。

## 生成方案与已知限制

保留用户认可的物品大小、密度和最多五屏效果。生成先确定任务与基础供给，按占用大小优先摆放，采用软分区和有限扩容；基础物品齐全后锁定地图，再追加不匹配任务的小物品补空。受控案例实际完成180→189件并修复原有大空带，见[补空验证](controlled-fill-verification.md)；该结果是受控组件验证，正式自然触发的大空区案例仍待。

用户批准 Adaptive 每关总工作上限为 **64,000,000计费访问单位**；每个 native 模型及 FixedLegacy 的32,000,000保持独立。原质量、尺寸、密度、结构、内存和累计执行8秒止损不变。该上限是内部工作量，不能换算为内存或固定耗时。

**旧第三关 seed -1413436804 在64M下仍被 AdaptiveQualityUnmet 拒绝，尚未修复。** 系统不会发布不合格 World；可返回后正常新开局。一次正常 UI 新开局 -1133619150 成功仅证明该次恢复，随机成功率未知，不能保证下一次成功或称失败罕见。

8ms分片目标仍未满足：历史冷案例9.5708ms，本次正常第三关最大8.8907ms。该次正常生成 wall 约5.061秒、core CPU约1.218秒。完整矩阵、压力、性能、自然补空、取消回滚及完整编辑器/设备/自定义效果组合验证按用户收束决定延期，详[后续待办](backlog.md)。

## 保存与使用入口

Unity `6000.5.4f1`；embedded Ember `0.29.0`；`hidden-object 0.1.0` 继承 `ui-game 0.3.2`。正式普通 Save operation 为 `545c5231938e4218a30d913c12bee1f6`，filesCommitted 与 cleanup 完成；Active、Stored、Editing 内容 hash 均为 `af8546053deae55359a463e0f159d4d1`，正式比较差异/错误/警告均0。

本地保存保持0.1.0，未 Bump、提交、发布或部署到消费项目；没有新增 Windows 构建。仓库原有未提交工作保留，以冻结文件指纹说明本次基线。后续消费项目接入仍需走正式获取和部署流程。

- [模板使用说明](../../../Packages/com.ember/Templates~/hidden-object/Assets/Game/Documentation/hidden-object/README.md)
- [制作与配置](../../../Packages/com.ember/Templates~/hidden-object/Assets/Game/Documentation/hidden-object/authoring.md)
- [属性任务](../../../Packages/com.ember/Templates~/hidden-object/Assets/Game/Documentation/hidden-object/properties.md)
- [可玩区域与卷轴](../../../Packages/com.ember/Templates~/hidden-object/Assets/Game/Documentation/hidden-object/playable-window.md)
- [可自定义物品动效](../../../Packages/com.ember/Templates~/hidden-object/Assets/Game/Documentation/hidden-object/item-effects.md)
- [独立验收全文](acceptance.md)
- [状态与已知问题](status-and-known-issues.md)
- [完整证据与恢复索引](archive.md)


## 0.29.1 发布候选承接

2026-11-30，寻物内容经正式项目中心patch封存为0.1.1，hash与本记录0.1.0普通保存一致；框架候选0.29.1，其他模板不变。正式使用说明链接指向包内快照，当前加载开发Assets及夹具删除不作为发布提交范围。此增补不改历史验收和冻结档；提交/tag/推送是否完成以发布任务及远端身份为准，见[0.29.1说明](../../dev/release-0.29.1.md)。
