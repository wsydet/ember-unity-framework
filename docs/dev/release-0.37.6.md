# Ember 0.37.6 · 2026-12-30

## 关卡工作区

- 世界窗可组合 EmberTonePanel，支持章节默认值、房间继承、指定基调或明确无基调。背景与后处理可分别关闭或恢复。旧房未启用时保留原画面。
- 制作工具可在原分类内使用 EmberTonePalette，按当前基调、指定基调或全部筛选。具体素材键与共享行为分开，切换基调保留已有放置。
- 可选 IEmberMakingDoorWorld 支持同一制作请求、宿主与槽内往返及跨章节切换。项目提供有向路线和落点，进入前后复核，离开触发区后才再次响应。接入时停用重复的自动暂停驱动。旧手动暂停切房继续可用。
- IEmberCanvasRevision 仅在项目能同步维护静态版本时启用。EmberWorkspaceTiming 提供可关闭的分段计时。Windows 编辑器优先使用系统 SHA-256，其他平台与不可用环境沿用托管实现。逐文件复核和 0.5 秒核验周期保持不变。

## 获取与验证

UPM 使用 `https://github.com/wsydet/ember-unity-framework.git?path=/Packages/com.ember#v0.37.6`。参见[发布声明](../../Packages/com.ember/Dependencies~/release-0.37.6.json)和[依赖示例](../../Packages/com.ember/Dependencies~/manifest-0.37.6.json)。模板、公共技能和依赖版本不变。升级后核对项目中心签收与窗口绑定，按项目适配原工作图、资源预设与运行世界。

Unity 6000.5.4f1 框架工作区已编译并完成域重载，81 项定向 EditMode 用例通过。8 个模板的磁盘内容、封存、父版本与快照一致。未进行全量、非 Windows 或干净标签复测。

42×24、265 件编辑夹具三次中位耗时，来源核验 31.97 → 14.87 ms，预览 184.25 → 124.56 ms，提交 404.47 → 274.34 ms。预览加提交仍超过 300 ms。原生四窗拖动、释放首绘、周期长帧是否消除及真实 Game 过门仍需消费端联合验收。
