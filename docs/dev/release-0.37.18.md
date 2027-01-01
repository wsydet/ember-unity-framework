# Ember 0.37.18 · 项目中心资源检查

消费项目预览时，已核实的只读 Shader 导入结果和动态 TrueType 字形图集可以保持 Dirty。写入时，受管 Dirty Shader 源文件和 meta 必须与最终候选逐字节一致。动态字体图集在写入阶段仍受保护。作者资源、场景、导入器和待应用设置仍会阻止操作。详见[检查规则](../../Packages/com.ember/Documentation~/maintenance/project-operations.md#消费端资源检查)。

## 接入

待 v0.37.18 正式发布后，通过 Ember UPM Manager 升级框架。无需为本修复重新部署模板。模板、公共技能和第三方依赖保持不变。参见[版本声明](../../Packages/com.ember/Dependencies~/release-0.37.18.json)和[依赖清单](../../Packages/com.ember/Dependencies~/manifest-0.37.18.json)。

## 验证边界

Unity 6000.5.4f1 已完成脚本编译和域重载，Console 无错误。定向 EditMode 测试 4/4 通过。未执行全量测试、Player 构建或消费端验收。[Windward 复验记录](../tasks/20270101-consumer-dirty/handoff.md)列出了操作步骤和限制。
