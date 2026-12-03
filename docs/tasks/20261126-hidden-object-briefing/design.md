# 局部方案 D1 · 关前任务确认与可玩起点

有效需求R1，实施I11，2026-11-26 Asia/Shanghai。归属hidden-object模板，沿用现有导航/SceneFlow/EUI/PlayerData，不修改框架或父模板。原确认缺失且StartSession直接采样，导致UI/转场尚未完成就扣时。

1. 首页选关/结果重试统一进入正式 `EUIHiddenObjectBriefingPage`。在Main态生成一次冻结Plan；请求携带同一Plan、稳定本次请求ID及确认/取消/领取状态。页面显示关卡标题/ID、初始时限、首批任务图标/目标/数量、队列说明、开始与返回。首批开放集由同核心Session的激活逻辑取得，不再抽取计划。
2. 阅读阶段不创建游戏世界、实际会话或输入租约。返回取消待确认请求并回选关；重复进入/确认有导航与请求状态门禁。确认后通过既有Gameplay状态/SceneParticipant传递同一Plan，参与者只能领取一次，失败/中断由原Scope释放；导航运行epoch阻止跨PlayMode迟到回调改写新运行。
3. Session增加独立的prepared/start门禁。现有纯规则默认会话行为兼容；正式Module准备的会话尚未开始。清除Tutorial/Settings/Focus等暂停不会解除这个门禁。BeginPlay仅执行一次，不重置倒计时或用时，不补偿固定秒数。
4. 世界启动先建立摄像机/物品/输入/正式Play页，但不计时。Play页报告真正Opened/可交互状态；世界同时检查Fsm转场结束、Gameplay态、输入通道、透明输入面可命中、所有鼠标/触控/笔接触均释放，再于后续一帧开启。启动帧不Tick，记录frame/剩余初始值/实际用时0与请求ID；此后仍按真实单调时钟采样，暂停时更新采样点、不补扣。
5. 正式EUI中心Create/PrefabUtility布局/Binding生成，复用现有安全区骨架、中文字体、TaskItem及按钮。新增UI不覆盖原UIBuilder批量布局，不重建已有页面。消费文档写清确认入口和计划/起点契约。

验证限本轮增量：请求单次确认/领取/取消、prepared与各暂停理由组合；正式PlayMode三关5秒阅读/确认事件顺序/首可玩帧、重复输入/返回/重试/退出、真实鼠标/触控、教程/设置/失焦与跨PlayMode存档；16:9/16:10/20:9/640及安全区确认页。复用未变生成/库存/几何证据，不全量框架测试，不新增Windows构建。主动MCP编译/域/Console后验证，最终项目中心普通Save并核活动/保存，独立验收仍由主对话安排。
