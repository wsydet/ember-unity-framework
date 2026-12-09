# 版本发布准备（独立验收通过，未发布）

候选框架版本为 **0.30.0**。package.json、CHANGELOG、README与Dependencies候选manifest已准备；不存在本次提交、tag或发布。候选manifest的0.30.0引用须等用户另行完成发布后使用，不能当作当前远端可获取版本。

正式模板维护仅在Assets实施，通过项目中心Load、Save、Bump、parent_sync及DeclareFrameworkVersion完成；不手改Templates~/ParentSnapshot~/内容hash。所有八模板最终版本、父版本/hash、sealed和最低框架声明已列入[实施报告](implementation-report.md)与正式重算证据，父链/图集/目录/引用审计已完成。

技能维护源是框架 `.agents/skills`。本轮已更新ember-eui-build、ember-ui-normalize、ember-add-font的真实源；不是只改发现副本。AISkills发布bundle依赖真实sourceCommit，本任务禁止Git提交，不伪造该字段；用户另行提交后按正式发布技能重建并校验bundle/catalog，再发布。

独立第2轮复验已通过，AAT-001关闭，八模板父链、GUID/地址/成员、相关契约及151开发现场恢复证据已复核，详见[验收记录](acceptance.md)。用户另行决定暂存、提交、推送、tag与对外发布，本轮不执行。消费端升级由用户按交接文档处理，不在本次工作区执行部署。

[逐文件发布候选范围](evidence/release-scope.json)区分框架源码/测试/文档/版本、正式模板快照、活动base美术源、真实技能源及交付。暂存为0，HEAD仍cbc1354aecad970873ece66bed55cba1e19ac3bf。现有开发夹具原字节保留；共享GamePages只保必要地址迁移。不要将151开发差异再次整体Save进base。


AAT-001返工1已正式封存传播：base0.13.6/ui-game0.3.7/VN0.23.5/HO0.1.4/lane0.2.5/platformer0.14.5/topdown0.2.5/source3d0.7.7。新增完整候选审计与3定向用例通过，151已精确恢复，独立复验已通过；仍停止发布前。
