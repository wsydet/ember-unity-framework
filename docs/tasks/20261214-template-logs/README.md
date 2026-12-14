# 七模板日志统一 · 20261214-template-logs

2026-12-14 上海，main b36f3fe8，Unity 6000.5.4f1，embedded Ember 0.33.0。沿用完整模式，主对话 /root 依次调度 template_design、template_implementation 两轮和 template_acceptance。用户授权七模板加载、保存、补丁升版、父同步，另授权单独保存日志配置入恢复基线。未提交或发布。

[需求](requirements.md) · [实施及版本](implementation.md) · [模板指纹](templates.json) · [独立验收](acceptance.md)

七模板已完成。视觉小说工作区已恢复，保留旧父基线。独立验收通过，5 例通过，寻物 2 例初始化失败。复核时加载 hidden-object，运行 EditMode HiddenObjectEffectPlayerTests 的故障用例，检查 NUnit 工作目录。补充探针及范围见验收记录。

本机项目根 .utmp/ember-task-archives/20261214-template-logs/ 保留 VN 原件、存档及下列文件。解压 evidence.zip 可查交接、设计、实施、验证脚本和 evidence/ 原始回执。index.json、saves.json 分别索引 vn/ 和 VisualNovelSaves/，config-r2.asset 为单独保存后的配置，restored.json 为恢复清单。仅清理当前任务工作目录。

## SHA-256

- evidence.zip  63E75F406E8D5EFCFEDABAA343C9C878411F3EEB2A73B2EF2B951187A6ED1D6C
- index.json  B990D9C2C8ABB61131D3989B8706F1BD10BA7A95CD6E730FA12CA38A9E69811E
- saves.json  4CC4616A6A2829E839B4070D2C5A0E9DCF8CF15D7383760FBED8418090DCBFDB
- config-r2.asset  74D577C6B9F6BC50E52E944C040660EAD9DA7FBDA716FAC13F6A0C56FDA491AB
- restored.json  AB4050F6D229294573693A3DBBE9D22C05A5F23B580CBBEF845AC61B42398810
