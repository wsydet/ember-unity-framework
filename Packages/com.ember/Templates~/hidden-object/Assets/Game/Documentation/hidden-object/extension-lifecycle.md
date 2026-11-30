# 生命周期与扩展

可选Gameplay HiddenObjectModule和Global HiddenObjectProgressModule均显式启用；继承GameInput/PlayerData/Guide启用，UiGame三步示例关闭，不新增必备Manager。

正式Main入口校验解锁和ID后只生成一次冻结Plan，创建HiddenObjectStartRequest(plan, presentation)并打开EUIHiddenObjectBriefingPage。请求包含唯一Id、Plan、当次运行窗口Presentation及从同核心激活逻辑取得的FirstTasks（首批任务索引），只允许Prepared→Confirmed→Claimed一次；返回只能取消尚未确认的请求。SceneParticipant在取消令牌下领取已确认请求，直接使用request.Plan建inactive候选，不重新Generate。Start交接模块并登记虚拟相机/输入Allow；SceneSession唯一拥有候选和世界，失败/迟到/退出统一Dispose，Module只持当前引用。消费者应使用正式导航确认流程；直接调用FSM也必须持有已确认的新请求，不能复用已领取请求。

纯HiddenObjectSession持Generation、结局、独立Pause位、实际时间、倒计时、任务/存活/道具。正式Module的PrepareSession创建prepared会话，HasStarted为false，禁止计时和操作；纯规则构造默认保持原先立即运行的行为。BeginPlay单次开门，不清暂停或重置时间。Play页真正Opened后报告展示就绪，World等待后续帧、Gameplay且无转场、输入通道可用、输入面实际UI射线可达、无接触中的鼠标/笔/触摸及PauseReasons=None，才记录FirstPlayableFrame/RemainingAtStart/ActiveAtStart并从真实时钟开始。启动帧不Tick，后续暂停仍持续更新采样点，无补扣。收集/道具校验代次与运行态，UI消费结构化delta，不二次推进。失败重试先捕获原Plan引用，正式回Main后创建新StartRequest持有原Plan及原Presentation，不调用Generate或读取新关卡值；新Session/world恢复全alive、计数0、初时/道具/误点/暂停/手势初态。返回选关后再进使用新seed，正式seed源防连续相同；作者显式seed不消费正式新局序列。生成期间绑定原页面owner与取消令牌，返回/关闭/旧代次结果不提交确认页或世界。旧回调用引用、代次及运行epoch隔离。

界面显示可用态读取IsInputAllowed；CanInteract还包含变更事件发布期间的事务防重入锁，不能在Changed回调内用它决定按钮启用。实际收集/道具仍通过会话方法校验CanInteract，不从界面绕开事务守卫。

透明Play Prefab的InputSurface沿唯一InputSystemUIInputModule/EventSystem接鼠标/触摸。按下锚定冻结H/V/Both的ScrollFrame，最大位移8逻辑像素识别拖动，拖回原点仍不点；下/上命中相同。第二触点取消点击，全部释放后才重新按下。暂停/失焦/改视口/关闭清指针惯性。Cinemachine继续驱动真实MainCamera，平移只改注册虚拟相机的位置与镜头。为兼容URP叠加UI，主输出保持全屏，虚拟镜头按最终有效可玩窗口矩形适配范围/偏移；世界持有主输出背景、清屏和视口的恢复责任，释放时恢复原值。

提示优先可见当前目标，0.35秒定位高亮，新按下接管；暂停取消定位。加时不改实际用时，清除保护全队列并集。消费端可扩展获取/补充业务服务，不绕过Session改存活集。IHiddenObjectUnlockPolicy可替换顺序开放。

PlayerData目录HiddenObjectProgress、DataTypeId ember.hidden-object.progress、槽0、业务版本1。严格codec拒绝缺字段/非法统计/重复ID/未知版本；NotFound建内存默认，其他失败显示重试且不覆旧档。Won冻结候选并以completion ID防重，Save成功才发布统计/解锁和“已保存”；失败重试同候选，不重复计次，CommitUncertain禁止后写并提示重启核对。退出Drain/确认结果/Stop后GameLauncher.Quit。未知历史ID保留，未完局不存断点。

设置复用帧率策略与EmberAudioManager，声音偏好只用HiddenObject.Settings.* PlayerPrefs。Guide保留默认程序集，UI桥接既有OpenUI/CloseUI/NotifyCustom；查看教学用TestGuideId重放，不改关卡进度。

Development可传 `-hiddenObjectProfile <小写字母数字横线短ID>`，仅选择PlayerData持久根Profiles子目录，不注入seed/点击/解锁/胜利。默认不传。只读实测写persistentDataPath/HiddenObjectEvidence，缺Profiler计数明确标无效。

正式Page/Item换肤后通过EUI中心重生绑定，保留用户逻辑。动态章节/关卡每实例一个EUIItem owner，关闭释放；不与父级重复创建。Editor工具按正式模板父链及模块门禁开放。

入场领取前复核导入资源签名。Editor资源变化使作者预览过期；运行中的资源签名变化会回选关并保留错误，不能用新资源重生成冒充原冻结局。难度只在制作端有效，确认页/正式Session均使用Plan最终参数，不提供玩家难度切换。

WorldItem根保留冻结布局TRS和静态宽相Collider，SpriteRenderer位于独立直接子节点VisualRoot；样例制作入口也创建这一结构。World集中推进HiddenObjectItemPresentation，当前完整world矩阵与Renderer一致后才进行alpha命中。表现不写Session事务。按压捕获world固定点和完整矩阵，拖动/第二触点/取消清捕获；正确立即逻辑移除，原Renderer可有有限尾段。终局先停止业务输入并从原Session派发保存，再最多等待.25秒反馈；页面等待核world/session owner，强退立即清理。OnDisable/退出/部分准备失败/重试释放精确owner，不清全局Tween或输入配置。消费接口、异常隔离、暂停恢复和包络证书见[item-effects](item-effects.md)。
