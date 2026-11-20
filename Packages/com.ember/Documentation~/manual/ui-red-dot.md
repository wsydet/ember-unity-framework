# 可选通用 UI 红点

红点由业务当前事实、传播森林和 UI 呈现三层组成。`Ember.RedDot.Runtime` 可以独立实例化，不需要 EUI、FeatureGate、Table 或产品单例。项目可由既有 Module 持有 Host，也可继承 `EmberRedDotModuleBase<TModule>`；没有新增自动启动的 Manager。base 的旧 `RedDotModule` 继续默认关闭。

## 1. 最小装配

```csharp
using Ember.RedDot;
using UniRx;

var inbox = new EmberRedDotManualSource("inbox");
inbox.Set("unread", EmberRedDotValue.Number(160)); // 先有事实，尚未发生 UI 事件
var root = new EmberRedDotNodeId("home/notifications");
var mail = new EmberRedDotNodeId("inbox/unread");
var definition = new EmberRedDotDefinition(
    new[] { new EmberRedDotNodeDefinition(root), new(mail, root) },
    new[] { new EmberRedDotContributionDefinition(
        new EmberRedDotContributionId("inbox-unread"), mail, "inbox", "unread") });
var host = new EmberRedDotHost();
var result = host.Activate(definition, new[] { inbox });
if (!result.Succeeded) { /* 显示 result.Diagnostics，不能继续显示旧树 */ }
long? exactCount = host.Query(root).TotalCount; // 160，与任何显示上限无关
var lease = host.Observe(mail).Subscribe(state => { /* 同步首值 + 后续语义变化 */ });
inbox.Clear("unread");
lease.Dispose(); // 只移除此消费者；来源仍由 Host 持有
host.Deactivate(); // 所有观察者收到失活；重激活会自动恢复
host.Dispose(); // 最终完成观察流
inbox.Dispose(); // 来源对象由其装配者释放
```

节点 ID 与贡献 ID 是不同的 readonly struct，使用 Ordinal 字符串比较，拒绝空白。节点标识不从页面名、按钮名或枚举名称推导。定义在构造时复制并冻结列表；来源 ID 在一次激活内唯一。节点是单父森林，允许根、空节点及中间节点本地贡献，拒绝重复/缺引用/环。一个贡献只挂一个节点；同一贡献显示在多个页面时，两处观察相同 NodeId。显式不同贡献即使读取同一 source/key 也各计一次，避免无意重复映射到同一汇总祖先。

激活先验证完整配置，失败清除旧树且不订阅候选来源。自定义配置导入器可用 `InvalidateConfiguration(diagnostics)` 返回自己的定位错误并使旧代失效。`LastActivationResult` 与 `Diagnostics` 是可查询的结构化结果，不能仅凭 Console 判定成功。

来源租约释放也可合法重入生命周期：Host先断开旧代并提交失活状态，再执行释放回调；较晚进入的Activate/Deactivate/InvalidateConfiguration决定当前代。被取代的外层Activate/配置导入返回ActivationSuperseded失败，不能覆盖新一代。Dispose是终态，释放期间的Dispose同样立即取消外层激活；已Dispose实例不能复活或保留新来源订阅。LastActivationResult保留较新激活结果，调用方仍应检查本次Activate返回值。

## 2. 事实、汇总与形态

`EmberRedDotValue` 存放非负 `long Count`、独立 `Dot`、`TextMarker`、`SpecialMarker`。标记有 token 与 Priority，token 由项目映射为文本/图片。`Number/Point/Text/Special` 提供便捷工厂；`Empty` 清除全部形态，数量 0 不会自动移除独立标记。通用 API 拒绝负数。

`EmberRedDotSample` 用 `Ready(value)`、`NotReady()`、`Unavailable(code,message)` 或 `InvalidConfiguration(message)` 表达当前读取。Ready 不允许 null 值。Host 的 `EmberRedDotState` 包含 Status、`long? TotalCount`、带原始贡献身份的只读 `Contributions`、`Signal` 与诊断。

| 层 | 语义 |
| --- | --- |
| 原始贡献 / TotalCount | 子树内有效贡献精确累加，不消费子 UI 或子策略输出 |
| AggregationPolicy → Signal | 仅决定此节点的呈现信号；可显示最大值/只显示点，不能改祖先真实汇总 |
| PresentationPolicy → Presentation | None / Dot / Number / Text / Special、显示数字、OverLimit、Token；纯计算 |
| Presenter | 只修改所声明 Badge 子树的显示属性，项目决定本地化、图标和动画 |

默认聚合的 Count=TotalCount，Dot=任意原始 Dot；标记按 Priority 降序、贡献 ID 与 token 的 Ordinal 顺序选胜者。定义列表或 UI 绑定顺序不影响结果。原始候选仍可从 State.Contributions 查询。

默认显示按 `Special > Number > 显式 Dot/数字降级 > Text > 不支持标记的 Dot 降级` 选择。所有形态默认允许，数字上限99（必须大于0），超限得到 Number=99、OverLimit=true，标准 presenter 显示 `99+`。只有 Text 显示文字；Dot+Text 显示点；Count+Text 显示数字。禁用 Number 时 Count 可降级为 Dot。Special 不受支持时可退到数值/文本/点；全部禁用显示 None。示例：160+warning 默认显示特殊，禁用特殊后显示99+，TotalCount始终160。

数量 checked 累加，超过 long.MaxValue 的节点及其祖先 Unavailable / CountOverflow，TotalCount=null、默认隐藏；未溢出的子节点可独立显示，值减回范围自动恢复。默认严格就绪：子树任一贡献失败，按 InvalidConfiguration > Unavailable > NotReady 失败关闭，健康分支独立可用。策略抛异常/返回 null 是局部 StrategyFault；该节点隐藏，健康原始 TotalCount 仍保留，父级仍按原始贡献计算。

## 3. 当前读取与变化源

```csharp
public interface IEmberRedDotSource
{
    string SourceId { get; }
    bool IsStatic { get; }
    EmberRedDotSample Read(string key);
    IObservable<EmberRedDotChange> Changes { get; }
}
```

`EmberRedDotSource(id, read, changes, isStatic:false)` 包装业务只读接口和变化流。`EmberRedDotManualSource` 提供 Set/Clear/SetReadiness；未设置合法 key 为 Ready Empty，同值不通知。key 可为空字符串表示来源唯一总体值，不能为 null；广播必须用 SourceInvalidated/ReadinessChanged，不能用空 key 暗示广播。

业务必须先提交完整事实再通知。Host 按唯一 source/key 共享首读和更新读取；相关 key 只重算其配置节点及祖先，无关 key 不读取，不按 UI 数量重复订阅，也不逐帧扫描。SourceInvalidated 与 ReadinessChanged 重读本来源全部已配置 key。Read 抛异常/null/非法 sample 失败关闭受影响分支，后续有效变化可恢复。动态流 OnError/OnCompleted 后该来源 Unavailable，不保留过期值、不自动 Retry，显式重激活可恢复。静态来源允许空/完成流，但本代 Read 不得变化。

所有调用及流回调使用 Host 创建时的 Unity 主线程；越线程访问抛明确异常。外部线程由装配者先 ObserveOnMainThread。首订阅同步当前，多消费者独立租约，所有节点先提交再通知；回调内 Query 读取同一提交。源变化重入排队合并，通知期间更换代次停止旧值分发，旧源迟到回调无效。观察者异常记录 ObserverFault，继续其余消费者。同步循环超过64轮会 ReentrantLoop 失活并断源，需显式 Activate 恢复。

自定义 EventBus 来源应在 `Observable.Create` 中调用 `EmberEventBus.Subscribe<T>`，并仅释放该返回租约；不要 ClearAllSubscribers。EventBus 报“发生变化”，领域只读接口提供“当前事实”，首值不依赖历史事件。真实接入见本仓库隔离样例 `Game.RedDotFixture.ObjectiveRedDotSource`；通用包不引用它。

## 4. Module 与服务所有权

`Ember.RedDot.Integration.EmberRedDotModuleBase<TModule>` 保持稳定 Host；派生模块实现 `ActivateRedDots(host)` 和可选 `ReleaseRedDotSources()`，显式声明 `[EmberModule(phase, Enabled=true/false)]`。构造不读资源/单例、不订阅，OnInit 激活成功后才注册 `IEmberRedDotService`，不覆盖已有外部服务。Reset/OnDestroy先失活通知、按同一实例身份注销、再释放本次源适配；普通重入复用Host，最终实例销毁才Dispose。

Collector 不保证业务模块顺序；唯一装配者负责准备依赖，或来源返回 NotReady 并在就绪后通知。已有游戏 Module 也可自行持有 Host，直接传 UI，无需服务定位或继承基类。

## 5. EUI 绑定

正式 Page/Item/Binding 先通过 UI 开发中心制作，读取真实生成字段后在用户文件接线。生成区不做红点推断。`Ember.RedDot.UI` 不依赖 FeatureGate。

```csharp
// OnInit：使用生成 Binding 取得的对象；ownerRoot 是 Page/Item 根
scope = new EUIRedDotBindingScope(service, ownerRoot); // 初始暂停
TrackDisposable(scope);
scope.Bind("mail-entry", mailNode, new EUIRedDotTarget(
    badgeRoot, dotObject, numberTmp, textTmp, specialObject,
    mapText: token => localizer[token], mapSpecial: token => SetIcon(token)));
// OnShow
scope.Resume();
// OnHide / OnClose
scope.Suspend();
// OnDispose（TrackDisposable 也会幂等清理）
scope.Dispose();
```

Bind(slotId,nodeId,presenter,policy?,options?) 的 slot 只在本 scope 内唯一。同槽重绑替换，旧返回租约不能解绑新槽；相同节点可有多个 slot/页面。同 Badge 只能有一个红点属性所有者，不可绑定 ownerRoot、祖先或其外部对象。标准 target 的 Dot/Number/Text/Special 控件必须是 Badge 子节点，先清旧形态再显示。自定义 `IEmberRedDotPresenter` 公开 Root/IsAlive/Present/Clear，遵守其 Root 子树属性所有权。Scope 不写按钮 interactable、业务 Enable 或页面根。目标销毁释放本槽；从未激活的目标也接入 UniRx 销毁监测。

标准target的mapText/mapSpecial/formatNumber回调可以直接或间接Suspend、Dispose、SetService或重绑；每个回调返回后会重新核对target呈现修订及Scope槽代次，失去所有权的旧调用不再写文本、子控件或Badge。Clear同样使进行中的旧呈现失效。自定义presenter保留公开接口，若在自己的回调之后继续写属性，也应按自身租约/修订检查有效性；不能在释放后主动恢复旧目标。

Suspend 释放 UI 监听并清 Badge，Host 和来源仍活跃；Resume 同步首值。SetService 更换来源服务，Refresh 重刷当前。Badge 因清零或 gate 容器隐藏不能自行 Suspend，否则不能恢复。None/失效会清上次形态，不能保留旧数字。

| EUI 活动 | 用户逻辑 |
| --- | --- |
| OnBind | 只使用中心生成引用，不订阅 |
| OnInit | Scope/target，一次性资源；TrackDisposable；初始暂停 |
| OnOpen / OnReopen | 按实体更新强类型 NodeId/slot；Reopen 不保证重放 OnShow |
| OnShow / OnHide | Resume / Suspend，重新显示首读当前值 |
| Item OnClose / ResetForPool | Suspend + Unbind 实体槽；下一 BeginUse 在 OnOpen 重绑，OnInit 不重放 |
| OnResetDefault / OnReset | 不误清 OnOpen 刚选择的实体；Item 在 OnOpen 后调用 OnReset |
| Page 缓存 / Cleanup | Closed→Reopen 可保留 Logic；engine Cleanup 后缓存 GO 再开会重建 Logic |
| OnDispose | 释放本 scope/Item/拥有资源；幂等 |

本仓库真实样例是中心制作的 `RedDotFixturePage` 与 `RedDotFixtureRowItem`，业务位于 `Assets/Game/Module/RedDotFixture/Tests/`，UI 用户逻辑位于 `Assets/Game/UI/Runtime/Module/RedDotFixture/`。两类领域源、Max策略与“!”特殊 presenter 都通过公开接口装配。它们受 UNITY_INCLUDE_TESTS/独立测试 Phase 隔离，不是 base 或外部消费接入；正式模板 Save 前必须成套保护移出。包内默认实现可直接用于消费项目，不要求复制测试夹具或增加专用技能。

## 6. 可选功能开放组合

| 显式策略 | 装配 | 关闭时父汇总 | 恢复监听 |
| --- | --- | --- | --- |
| 默认：聚合前抑制 | `Ember.RedDot.FeatureGate.EmberFeatureRedDotSource(source,gate,keyToFeature)` | 贡献为Ready Empty，不计入 | gate持续监听，Open立即重读真实业务事实 |
| 只隐藏入口 | 原始source + `EUIFeatureBindingScope.Hide`控制Badge外层入口容器 | 仍计入 | 内部红点继续监听，不绑定相同active属性 |

decorator 的 Locked/NotReady/Unavailable/InvalidConfiguration 或缺失gate均抑制已映射key；未映射key原样传递，每key最多一个FeatureId，相同FeatureId多key共享一条Observe。`GetSuppressionReason(key)` 提供关闭原因。抑制不写底层值，不将整个健康根毒化为NotReady；底层流若关闭期间终止，Open后明确Unavailable。释放decorator监听不Dispose业务源或gate。不用FeatureGate的项目无需引用此程序集。

gate观察流发生错误或完成时，仅将该feature的映射key视为FeatureUnavailable并保持Ready Empty，未映射key和其他健康feature仍接收底层变化。底层source真正OnError/OnCompleted则保留SourceFault/SourceCompleted，影响其所有未被gate抑制的贡献，不能吞掉业务来源故障。相同decorator供多个Host观察时共享一个上游会话和当前终止事实，最后一份租约释放才断开；新一轮显式激活重新建立会话。

## 7. 旧 base 迁移

保留 `Game.Module.RedDotModule/RedDotConfig/RedDotNode`、原四脚本GUID、序列化items/datas/id/uis/showAs*字段和枚举数值1/2。配置外→内链转换为 `legacy/node/<int>`，贡献为 `legacy/contribution/<int>`；重复项/功能、缺引用、空链、null项、环或冲突父级整份失败。Initialize签名保留，新增TryInitialize/LastActivationResult。初始化失败清旧代，不继续显示旧树。

```csharp
RedDotModule.Instance.Initialize(existingConfig); // 原SO直接加载
RedDotModule.Instance.SetRedNode(RedDotType.Mail_Unread, 160); // 原业务调用保持
var node = RedDotModule.Instance.GetNode(RedDotUIItemType.Main_Mail);
int legacyDisplay = node.Num; // 兼容旧形态/最大99，非真实计数
long? exact = node.State.TotalCount;
var lease = RedDotModule.Instance.RedDots.Observe(
    new EmberRedDotNodeId("legacy/node/1")).Subscribe(state => { /* 已包含当前首值 */ });
```

兼容层正数→Count，0→Empty，-1→Dot，-2→Text(New)，-3→Special(legacy-special)，其它负值令当前贡献InvalidValue失败关闭，下一有效写入恢复。`QueryContribution(type)` 可直接读原功能sample。`GetRedNodeNum(type)`仍是其终点节点兼容显示投影，优先Special>Number>Dot>Text、数字cap99；不要改当纯贡献数。

旧NumChanged仅在兼容显示投影变化时通知；新Observe在完整State变化时通知且有首值。Parent/Children可查询，Children是副本，改List不改引擎。SetNum只允许当前节点的已配置本地贡献。重建/Reset使旧facade Num=0并最后通知一次，清其事件/内部订阅；旧SetNum无效，须重新GetNode。稳定service/node的EUI Scope可自动恢复。

兼容层先结束整代全部facade、断开其订阅和旧Host，再发送旧NumChanged最后清零通知。通知中可以重新TryInitialize或Reset；较新请求生效，被取代的外层TryInitialize返回false，不写入新代字典。LastActivationResult属于当前最近激活；旧事件/旧facade不能影响回调中建立的新节点。

新增局部 `Game.RedDot.Runtime.asmdef` 保持autoReferenced，预定义Assembly-CSharp可继续调用；消费端自定义asmdef需明确添加Game.RedDot.Runtime及使用的公开框架程序集引用。模板快照须由正式Save/Bump/父同步分发，单升级框架包不会自动替换消费项目Assets。迁移及发布不得直接改PackageCache、Templates~或ParentSnapshot~。

## 8. 诊断与验证边界

常见Code：DuplicateNode/Contribution/Source、NodeMissing、ParentMissing、Cycle、ConflictingParent（旧链导入）、SourceMissing、UnknownNode/Contribution、DataNotReady、SourceFault/Completed、ReadFault、InvalidValue、CountOverflow、StrategyFault、ObserverFault、Inactive、Disposed、ReentrantLoop。Host每代去重保留诊断，节点状态包含其依赖的定位。Unknown Query/Observe不可见且返回InvalidConfiguration，不创建拓扑。

新增/相关测试按 [Unity验证规范](../maintenance/unity-validation.md) 定向运行；本仓库样例不能代表外部消费验收。模板封存、六个派生父同步、bundle和版本发布由任务后续发布阶段独立复核。
