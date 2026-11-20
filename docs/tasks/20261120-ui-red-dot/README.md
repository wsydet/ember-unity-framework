# 通用红点 UI：源码验收完成，待统一发版

2026-11-20，Asia/Shanghai。红点源码与真实 EUI 已通过本仓库独立验收A2，RD-A01～RD-A04全部关闭；与上任务UI功能开放、相关bundle换行修复一起准备本地提交。

用户最新安排：“发版可以暂停，先提交，我还有一个任务没有做完，到时候做完一起发版”。本轮不升框架/模板版本，不保存模板、不做父级同步、不构建正式bundle、不创建tag或推送；整体发布尚未完成。框架仍0.27.0、正式base仍0.12.0。后续任务完成后再统一发版。

通用内核提供实例Host、稳定节点/贡献标识、非负真实计数、独立标记、可注入来源/聚合/呈现策略、共享变化与代次释放。EUI桥、可选Module、FeatureGate组合分程序集，红点可独立使用；base保留旧API、序列化字段和GUID。Burner仅作行为参考，不收录其产品单例、页面命名或计时/存档规则。

A2本轮103个Editor、4个PlayMode用例通过；原五个失败探针及额外29组独立矩阵场景通过。本轮MCP主动编译/域重载完成，Console错误0。真实Page/Item由EUI中心生成，覆盖共享节点、换绑、缓存/回池、隐藏/从未激活目标销毁、两种FeatureGate组合，以及自定义来源、Max策略和特殊呈现。未做外部消费项目或人工产品签收，不把隔离样例当外部验收。

正式API见[随包手册](../../../Packages/com.ember/Documentation~/manual/ui-red-dot.md)。

- [当前交接](handoff.md)与[需求R3](requirements.md)
- [方案D1](design.md)、[I1历史](implementation.md)、[I2修复](implementation-i2.md)
- [当前验收](acceptance.md)、[A1失败历史](acceptance-a1.md)、[A2通过](acceptance-a2.md)
- [发版暂停与恢复步骤](release.md)
- [完整证据归档](archive.json)、[校验结果](verification.json)、[精确本地提交范围](commit-files.json)

测试fixture及资源属于Git中的可复现样例，应随本轮提交；未来正式模板保存时必须成套暂时保护并排除，不能把fixture写入base快照。字体、QualitySettings、EditorBuildSettings和slnx等原有草稿不纳入提交。

AC08正式模板Save/Bump/六子同步及AC10正式bundle/版本/tag/远端发布继续待后续。永久证据及当前任务临时目录均保留，没有清理临时材料。后续先重读本交接、比较新任务造成的实际差异，再按发布技能推进，不直接复用旧保存清单。
