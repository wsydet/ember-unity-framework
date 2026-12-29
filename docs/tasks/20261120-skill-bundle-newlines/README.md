# 技能包原始字节与换行修复：0.28.0统一发布记录

2026-11-22，Asia/Shanghai。原实现与独立验收结论保持；源码已随本地提交 `9a101c3f71649d03b13513ab990b0ad468768b69` 纳入本轮发布祖先，本任务与视口/背景、GM输入及字体成果统一交付 **v0.28.0**。旧“先提交、暂停发布”和额外发布授权等待仅为历史，不再是当前状态。

本版七模板已经正式封存并通过最终A2；正式bundle从真实源提交 `01e8e1a70ba2402f2d3f24c5fce33e5d3f362bc8` 生成13技能/35文件，PS7/PS5.1 Check通过。FeatureGate技能最低0.28.0且要求真实API，旧v0.27不具备新能力。最终提交/tag/远端身份以[0.28.0发布说明](../../dev/release-0.28.0.md)及统一发布回执（原路径 `../../../.utmp/ember-task-archives/20261120-ui-viewport-backdrop/release-review/index.md`）核对，归档由主对话发布后生成；本记录不预称远端已核验。

原各组计数、失败历史与证据包不改写；本轮没有外部消费升级、全量测试或完整Player构建。FONT02、UIV-A03旧非UI引用与默认patch限制按本版说明准确保留。原fixture仍保留Git并排除正式模板，原五草稿不混入发布提交。

## 原开发与验收记录（历史）

# 技能包换行修复完成记录

2026-11-20。当前工作区修复已通过独立复验，NL01—NL05全部满足，V1-NL-001已关闭。基线为e30a81c（已发布Ember0.27.0）；本轮未提交、推送或升版，原标签及历史发布记录保持。

生成器从已提交Git blob取得原始字节，以确定格式生成manifest，并由精确attributes保持产物检出字节。检查先验证产物原始SHA，再自动处理明确UTF8文本的旧CRLF/LF差异；比较使用Ordinal，BOM和其它字符必须相同，二进制不作换行转换。真实PS7及WindowsPS5.1的Check均直接成功，过程保持只读。

I1/V1的44项相关回归覆盖跨autocrlf与两运行时生成一致性，以及源变化、产物篡改/增删、二进制、源commit和链接约束；V2的16项定向独立检查确认BOM/soft-hyphen缺口关闭及合法CRLF保持。V1失败报告保留历史，未实际运行Linux/macOS。

[需求](requirements.md) · [I1实施](implementation.md) · [I2定向修复](implementation-i2.md) · [V1问题](acceptance.md) · [V2通过](acceptance-v2.md)。当前维护说明见[AI技能构建与检查](../../../Packages/com.ember/Documentation~/maintenance/ai-skills.md#框架-bundle-构建与检查)。

完整原始证据包：evidence-package.zip（原路径 `../../../.utmp/ember-task-archives/20261120-skill-bundle-newlines/evidence-package.zip`），SHA256 `50b815d60ca2beebc661f13a4ab04c411c321d9c4fda86187b86bb1c4fb5bc51`，8796282字节、2608文件。逐文件复制hash及ZIP CRC通过；[归档清单](archive.json)与材料目录（原路径 `../../../.utmp/ember-task-archives/20261120-skill-bundle-newlines/materials/`）可用于复核。仅清理本任务临时目录，原发布归档和两字体缓存/QualitySettings用户修改保留。
