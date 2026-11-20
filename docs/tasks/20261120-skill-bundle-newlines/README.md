# 技能包换行修复完成记录

2026-11-20。当前工作区修复已通过独立复验，NL01—NL05全部满足，V1-NL-001已关闭。基线为e30a81c（已发布Ember0.27.0）；本轮未提交、推送或升版，原标签及历史发布记录保持。

生成器从已提交Git blob取得原始字节，以确定格式生成manifest，并由精确attributes保持产物检出字节。检查先验证产物原始SHA，再自动处理明确UTF8文本的旧CRLF/LF差异；比较使用Ordinal，BOM和其它字符必须相同，二进制不作换行转换。真实PS7及WindowsPS5.1的Check均直接成功，过程保持只读。

I1/V1的44项相关回归覆盖跨autocrlf与两运行时生成一致性，以及源变化、产物篡改/增删、二进制、源commit和链接约束；V2的16项定向独立检查确认BOM/soft-hyphen缺口关闭及合法CRLF保持。V1失败报告保留历史，未实际运行Linux/macOS。

[需求](requirements.md) · [I1实施](implementation.md) · [I2定向修复](implementation-i2.md) · [V1问题](acceptance.md) · [V2通过](acceptance-v2.md)。当前维护说明见[AI技能构建与检查](../../../Packages/com.ember/Documentation~/maintenance/ai-skills.md#框架-bundle-构建与检查)。

完整原始证据包：[evidence-package.zip](../../../.utmp/ember-task-archives/20261120-skill-bundle-newlines/evidence-package.zip)，SHA256 `50b815d60ca2beebc661f13a4ab04c411c321d9c4fda86187b86bb1c4fb5bc51`，8796282字节、2608文件。逐文件复制hash及ZIP CRC通过；[归档清单](archive.json)与[材料目录](../../../.utmp/ember-task-archives/20261120-skill-bundle-newlines/materials/)可用于复核。仅清理本任务临时目录，原发布归档和两字体缓存/QualitySettings用户修改保留。
