# Ember 0.34.2 · 2026-12-15

随包提供 hidden-object 0.2.0。独立 Editor 程序集引用 Game.HiddenObject.Runtime、Game.HiddenObject.Editor 和 Ember.Basic.Runtime 后，可调用 `HiddenObjectOutlineBaker.Bake(item, logicalPixelsPerWorld)`。详见[制作文档](../../Packages/com.ember/Templates~/hidden-object/Assets/Game/Documentation/hidden-object/authoring.md)。

制作窗口使用关联关卡的参考密度，保留已认证物品的更高精度。默认目录 32 件物品仅更新资源签名及几何认证印章。导入策略、认证阈值和运行时生成规则不变。

## 接入

先备份本地定制和目录，再通过 UPM Manager 获取 v0.34.2。已有 0.1.11 项目跨次版本升级，不能使用同次版本补丁更新。请在隔离副本中通过项目中心加载新模板并合并本地定制，核对资产引用，避免覆盖生产数据。升级包本身不会刷新已部署源码。第三方依赖不变。

## 验证

Unity 6000.5.4f1 定向 EditMode 8/8 通过，覆盖独立程序集、目录重载、孔洞命中、窗口及关卡认证。未运行全量测试、Player 构建或消费端验收。消费端请用四件实际物品复验，导入环境变化时重烘并验证签名。
