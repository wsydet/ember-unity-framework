# Ember 0.37.7 发布说明

新增 Ember Starter 自定义 Hub 模板，预置 Ember、Odin Inspector、DOTween 和 UniRx。UPM Manager 支持从 Starter 升级到正式 Git 标签。业务模板、公共技能和第三方依赖版本不变。

## 新建项目

授权团队成员在 Unity Hub 的自定义模板目录中单独放置本版 Starter 归档。选择 Unity 6000.5.4f1 和 Ember Starter 0.37.7 创建项目。Unity Registry 依赖首次解析可能需要联网。首次打开后确认四个预置包均从 Packages/EmberPackages 解析，Console 无编译错误，项目中心显示消费身份，再选择业务模板。不要将含商业插件的归档公开分发。

## 升级

已有项目使用 Ember/UPM Manager。Starter 项目在出现更高版本后，通过同一入口切换至正式 Git 标签，需要 Git 和框架仓库访问权限。保留本地第三方包及其文件。普通本地开发副本不会自动切换。框架升级不会部署业务模板。

[发布声明](../../Packages/com.ember/Dependencies~/release-0.37.7.json) · [完整依赖示例](../../Packages/com.ember/Dependencies~/manifest-0.37.7.json)

## 验证范围

Unity 6000.5.4f1 框架工作区编译及域重载完成，61 项定向 EditMode 测试通过。8 个模板的内容、封存、父指针及快照一致。旧版预览归档已由 Hub CLI 识别。未进行全量或干净标签复测，消费端首次解析及实际升级待验收。
