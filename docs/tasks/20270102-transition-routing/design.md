# Ember 转场升级设计 · 已确认

2027-01-02，基于 main d82564dc3，Unity 6000.5.4f1，内嵌 com.ember 0.37.18。本文保留确认时的设计。实际接口见[接入说明](../../../Packages/com.ember/Documentation~/ui/transition-routing.md)，验证状态见[回交记录](handoff.md)。下文包内路径以 Packages/com.ember 为根。

## 1. 使用方式

**业务只决定情况。一次会话只解析一次，遮入和揭开使用同一实例。** 复用已登记的 TopMost Loading 页面作为宿主。原有独立 Curtain 与场景 Loading 继续共用唯一会话。无配置的项目保留原路径。

~~~text
EUI 开发中心 / 转场设置                         [检查] [应用]
  当前配置  EUITransitionSettings              宿主沿用 DefaultLoadingPageDef
  情况映射                                      [新增] [排序]
    默认          Default          → SoftWipe      [定位] [预览]
    进入游戏      GameEnter        → DiamondIntro
    离开游戏      GameExit         → SoftWipe
    切房          RoomChange       → SoftWipe      ▾ FastWipe
    序章复活      RespawnPrologue  → Mountain
    森林复活      RespawnForest    → Firefly
    山顶复活      RespawnSummit    → WindLeaf
  效果目录                                      [新建] [复制] [显示引用]
    SoftWipe      方块    侧扫 / 柔和曲线          进入 0.80 秒
    FastWipe      方块    同一侧扫资源             进入 0.28 秒
    DiamondIntro  方块    菱形
    Mountain      受控    远山入梦 Prefab
    Firefly       受控    一盏萤火 Prefab
    WindLeaf      受控    青风拂叶 Prefab
  当前效果  [遮入] [保持] [揭开] [暂停] [还原]
~~~

示例名称及数值仅供演示。项目自有章节、资源、效果都留在消费端。

- **只换映射**。把 RoomChange 的下拉改为 FastWipe 并应用。已在播会话不变，下次切房采用 FastWipe，GameExit 仍用 SoftWipe。改 SoftWipe 定义时，所有仍引用它的情况在各自下一次调用使用新参数。
- **新增情况**。项目声明一个稳定的情况键，登记显示名，在情况表选择目标效果，业务在适当时机返回该键。无需改包。
- **新增效果**。在目录创建独立效果键，复用方块资源或拖入受控 Prefab，配置参数并预览，再映射情况。只有新增视觉行为才需要项目代码。无需复制 Loading 页。

## 2. 源码核对和最小改动面

| 依据 | 现状及方案 |
| --- | --- |
| UIExtension/Runtime/EUIBinding.cs:362,607，EUIBindingBridge.cs:151 | Inspector 依赖具体 EUITransitionBlock，桥接只传开关与淡入淡出参数。保留旧序列化字段，增加可选宿主槽、显示背景节点及明确的受控组件引用。识别纯受控组件，使用目录时无需占位方块。 |
| UI/Runtime/EUIPage.cs:952,1041,1172 | 旧路径按层级找 IEUITransitionHandler 或首个 IEUIControlledTransitionEffect。新会话优先使用已选实例，不能再按层级选择。顺序保持主遮入 → OnCustomEnter → 覆盖等待 → OnCustomExit → 主揭开。SkipCustomTransition 仅跳页面附加动画。普通页面 Animator、淡入淡出和历史 handler 保持原规则。 |
| UI/Runtime/IEUITransitionEffect.cs、IEUITransitionHandler.cs、EUITransitionPlayback.cs | 基础效果提供进入、退出、立即隐藏与活跃状态；页面 handler 提供显示和隐藏；受控接口另接播放时钟及取消。默认时钟非缩放，暂停 DeltaTime 为零。HasActiveBlocks 无法证明全屏覆盖。 |
| UI/Runtime/Components/EUIBlockEnums.cs，UIExtension/Runtime/Components/EUITransitionBlock.cs:36,86,396,496,837,897,914，EUIBlockCurves.cs | Odin 值变化时 ApplyPreset 填真实排布、间隔等，ApplyCurvePreset 填六条曲线，Custom 保留手填；OnValidate 只清缓存。通用 handler 路径只对单块旋转传时长，受控路径可覆盖。共享现有参数填充、方块池、排序和采样，禁止仅改枚举。 |
| UI/Runtime/EUIManager.Curtain.cs:18–65，EUICurtainSession.cs | 已有 TopMost、独占、过期回调保护、页面销毁监控、错误传播、显式揭开和释放；打开完成后等待 EndOfFrame 和 NextFrame 再 MarkCovered。扩展该会话持有解析结果与实例租约，保留屏障。 |
| UI/Runtime/EUIManager.cs:158,674–717，EUIManager.SceneLoading.cs:11–49，Core/Runtime/State/EmberStateMachine.cs:168 | SceneCoordinator.WrapTransitionAsync 进入 EUI 包装器，已有外部持幕时复用。内置路径等待覆盖、工作完成、IsTransitionReady、下一帧及揭幕。QuickSceneLoad 消费后清零，传 SkipFakeProgress。保持现有事务及提交后取消边界。 |
| Assets/Game/State/BaseProductionStates.cs:13、GameMainState.cs:32，Assets/Game/UI/Runtime/Framework/EUILoadingPage.cs:54–136,173,298–341 | 模板设置 DefaultLoadingPageDef；Loading 负责实际与模拟进度、就绪、进度组附加动画。EUILoadingPage、Settings、Binding 和 Resources/UI/Common/Prefabs 下的 Loading 页、EUITransitionSurfaceItem.prefab 来自 base 模板，后者是资源。消费项目有自己的副本。运行包不得依赖 Game 类型。 |

## 3. 双标识及配置生效

| 方案 | 取舍 |
| --- | --- |
| 框架枚举加项目枚举 | 不能追加同一枚举。需要域、稳定类型别名、成员稳定值以及迁移表。直接按整数匹配会冲突。 |
| **两个独立的可序列化值类型，推荐** | TransitionSituation 和 TransitionEffectId 各自封装稳定身份，按类型比较。框架提供静态只读成员，项目可声明自己的静态只读键。无运行时代码生成。 |
| 配置生成常量 | 自动补全好，但增加编译、生成文件和删除迁移成本。保留后续选项，仅键声明变化才需生成。 |

沿用 Ember 资源和配置分层。仿照 UI/Runtime/Backdrop/EUIBackdropSettings.cs 使用 EmberBaseSO，EUI 开发中心只引用一份项目运行配置，编辑器专用 EUIBindingSettingData 不作为 Player 数据源。建议沿用现有配置加载入口，在项目初始化登记一次，和 DefaultLoadingPageDef 同生命周期。未登记时旧 API 零迁移。新配置包括独立情况声明、二列映射、效果目录。映射不保存资源或视觉参数。

键保存一次分配的稳定 GUID，字段私有，不提供 string/int 隐式转换。内置固定 ID，项目在 Inspector 新建键可复制静态声明，常规调用如 TransitionSituation.SceneChange 或 ProjectSituations.RespawnForest。直接用错误域编译失败。若项目从枚举迁移，显式登记 (域、稳定枚举类型别名、显式成员值) 到键，两个类型同值各自查表，禁止自动按序号转换。显示名、排序、C# 字段重命名不改变 ID。删除先列引用并要求替换或取消，已发出的 ID 不复用；合并时用显式旧新对照一次性迁移引用，保留备份。

配置加载、Inspector 应用或运行时显式替换时完整校验并构建两个只读字典，整版原子替换，失败保留上一有效版并显示失败。首版无效拒绝启用和新映射请求。不存在每帧反射、装箱或遍历。每次 Begin 同步固定版本、键、资源地址、实例定位、时长、曲线等深复制数据和页面定义。异步结果只交给原会话，游戏内章节或配置变化不重查。运行版读取已发布的配置，编辑器实时应用仅影响当前内存版本，外部改磁盘不保证自动热更新。

## 4. Inspector、资源与效果契约

- UI.Runtime 定义键、配置、解析、会话和可选协议。UIExtension.Runtime 实现方块适配、EUIBinding 与 Bridge。UIExtension.Editor 用现有 Odin、Undo、预览驱动 EUITransitionBlockPreviewDriver。保持单向引用。首选不改 Core、Scene 和模板快照。需要新增模板接线时仅在正式活动 Assets 经 EUI 中心处理，不手改生成块，不默认重封所有模板。
- 目录每行引用一个可复用效果资源，或宿主下有稳定槽标识的独立组件。Prefab 路径用现有 EUIViewEngine.ResourceProvider.LoadPrefabAsync 与配对 Release，明确指定组件或唯一根入口。宿主按序列化引用绑定，跨资源不存场景对象。多个候选不明确即报错。只激活选中者，宿主自带旧方块和背景按节点显式管理并恢复。
- 方块资源保存完整组件参数。通过现有 Inspector 配置侧扫、菱形、螺旋、棋盘格、对角擦除、随机飞入、逐行扫描、锯齿交错、单块旋转缩放及自定义。目录允许引用同一资源并独立覆盖时长；其他差异可用独立效果 Prefab 变体。保留组件字段与数字枚举。曲线、方向、间隔、外观在资源上编辑，避免复制参数表。运行时只驱动实例，不修改共享资源。
- 进入、退出分开取值，按次非负值优先，其次目录显式覆盖，再次组件默认。负值表示继承，零表示瞬时但仍经过渲染屏障，NaN 和无穷拒绝。方块退出默认负值沿用组件进入时长。页面附加动画保留自己的时长。
- 自定义主视觉复用 IEUIControlledTransitionEffect。补一个可选的会话生命周期接口，提供预置首帧、覆盖就绪、保持期时钟及回收复位。静态覆盖无需持续更新；粒子、Shader 等按播放时钟更新，暂停冻结，取消立即停止。映射模式必须有可信覆盖契约，方块由内置适配器核验终态，全自定义由项目提供就绪检查，缺失时禁止用于要求遮挡的事务。旧接口可继续用于原页面。就绪声明不能替代画面验收。
- 校验定位至具体列表行及资源。重复情况、重复效果、空键、悬空引用、缺失资源、非受控组件、错误槽和无效 Default 阻止应用。复制效果生成新 ID；共享删除先列全部情况。映射行可跳转及播放。预览隔离在临时可销毁的 UI 实例，使用同一参数和采样，结束、异常、重载还原选择、材质、时钟与层级。仅支持运行时逻辑的自定义效果明确提示使用 Play 预览。

## 5. 正式入口和生命周期

| 发起方 | 拟定行为 |
| --- | --- |
| 游戏进入、离开游戏返回菜单 | 模板或消费端在现有初始化接线中登记强类型场景情况选择器，使用 SceneTransitionContext.FromState、ToState 等决定 GameEnter / GameExit。启动时 UI 尚不可用的阶段保留启动保护。进程退出继续使用 EUIQuitCurtainCover 的独立封屏，不能用可取消动画替代。 |
| 场景切换 | 在现有 RunSceneTransitionWithLoadingAsync 的内置持幕分支调用选择器，缺省 SceneChange。InPlace 可由项目显式给出 Respawn 或 Teleport，不推断业务含义。保持 SkipSceneLoad 等原来无需持幕的分支。Core 不引用 UI 键。 |
| 快速转场 | 沿用本次情况与原 quick 消费时机，只跳过模拟进度。SkipCustomTransition 不得跳过主效果。 |
| Loading | 增加按情况的 RunWithLoadingAsync / CoverAsync 入口，默认选择 Default，复用现有工作完成、真实进度、模拟进度、最短显示、输入遮挡与提交点。显式传页面的旧 RunLoadingPage、RunWithLoadingAsync、BeginCurtain 保持原语义。 |
| 切房、传送、独立重生 | 游戏主动传 RoomChange、Teleport 或项目情况。已有外层 Covered 会话时，内部场景请求只绑定进度和工作，由原所有者揭幕。并发独立请求继续拒绝。 |

**拟议 API 示例**，方法接收项目已经计算好的情况。示例要求恢复操作在取消或失败返回前已完成回滚或进入可显示的安全状态；一旦不可撤销，由项目保证完成恢复并使用独立收尾令牌。

~~~csharp
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Ember.UI;

static class RecoveryFlow
{
    public static async UniTask RunAsync(TransitionSituation situation,
        Func<CancellationToken, UniTask> recover, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (recover == null) throw new ArgumentNullException(nameof(recover));
        using var curtain = EUIManager.Instance.BeginCurtain(situation,
            options: new EUICurtainOptions {
                SkipFakeProgress = true, SkipCustomTransition = true
            }, cancellationToken: token);
        try
        {
            await curtain.Covered;
            token.ThrowIfCancellationRequested();
            await recover(token);
            await curtain.RevealAsync(token);
        }
        catch (OperationCanceledException)
        {
            curtain.Cancel();
            throw;
        }
        catch
        {
            curtain.Dispose();
            throw;
        }
    }
}
~~~

- 正常调用不暴露效果 ID 重载。效果直播限定 Editor 预览。新重载参数为值类型，保留原页面签名，并检索旧调用中无类型 default 字面量产生的重载歧义。
- **回退仅一次**。合法但未映射的情况查 Default。空键、明确映射的效果损坏、资源加载失败、默认项失效或宿主缺失直接失败。已启用但损坏的配置不能当成从未配置。同步失败抛出，异步失败令 Covered 或 RevealFinished 失败。禁止吞错后按成功推进。
- 占有唯一会话后才加载，校验请求代次、页面、效果和取消状态，过期成功回调只释放自己的资源。保持原获取阶段取消语义；覆盖后调用者负责工作与揭幕令牌。暂停、取消、关页、销毁、退出、异常均走幂等释放，解除输入锁、事件与临时材质并清理池中可见对象。仅复用能可靠复位的实例，否则销毁。持幕时监控实例存活，失效通知拥有者取消仍可撤销的工作；已交给游戏的事务由游戏负责收尾。

## 6. 透明首尾与白闪排查

只读检查 Windward 的 WindwardLife.cs:182–186，死亡走直接指定 Loading 页，跳过模拟进度和附加动画。其 EUILoadingPage.prefab 中 Background 的覆盖色为 RGBA (0.94, 0.96, 0.98, 1)。EUIPage.Init 在激活前把根透明度置零，随后执行 OnOpen / OnShow；受控遮入开始前根 alpha 被置为 1。若背景已显示而主效果仍透明，可能出现近白帧。退出也需核对最后一次采样、关闭回调及失活之间的可见性。静态证据无法锁定根因。

1. 在正式宿主记录实例化、激活、初始化、OnOpen、OnShow、加载回调、首尾采样、覆盖屏障、关闭、重用的帧号及根与子 CanvasGroup、背景和效果状态。冷开、热开、延迟加载各看一次。
2. 映射模式显式选择透明或有色背景。透明模式仅控制已声明的宿主背景与旧效果，绝不扫描删除 Image。加载中保持视觉隐藏，输入拦截独立。先复位和采样零点再显示，保持阶段禁止漏底；最后一帧直接露出游戏，先隐藏宿主再还原背景和旧实例。配置有色背景按明确时序进退。未登记的旧页面不变。
3. 对照原背景和透明背景、原时序和修正时序，在相同场景逐帧读回最终合成画面，保留每帧图像、区域差分、状态时间线和首个异常帧。使用可识别的双色底图并在保持期换底，核对边缘、中心、全屏及不同宽高比。启用与禁用附加动画都测试。仅框架可复现问题在包内修复，角色局部闪白、碎光、音效、镜头与复活动画均不改。

## 7. 迁移、定向验收与发布

旧项目可不登记配置。迁移先备份当前页面，通过 EUI 中心指定宿主槽与背景，复用原效果并新增 Default 映射，验证后逐入口迁移。清除登记并恢复原页面调用可回退，项目原资产与业务逻辑保留。不自动升级 Windward。

| 需求 / 验收 | 设计确认后执行 |
| --- | --- |
| R01 / AC01 | EditMode 验证两域签名隔离、扩展键、同数值不同枚举、重排、序列化重载、重命名和迁移冲突。 |
| R02 / AC02 | 共享 SoftWipe，只换 RoomChange 映射，再修改共享定义，验证下一次调用和未引用项。检查无生成文件变化。 |
| R03 / AC03 | 在异步加载、遮入、保持期间分别换表，核对会话快照、实例和揭开效果不变，下一次生效。 |
| R04 / AC04 | 交替播放侧扫、菱形、同预设两档、自定义方块及纯受控效果，多实例乱序。对照 Odin 预览与 Play，回归 EUITransitionBlockPreviewTests 相关用例。 |
| R05 / AC05 | 正式 Scene 包装器、快速、原位、外层持幕、独立复活。断言主效果顺序、场景提交与进度。 |
| R06 / AC06 | 按上节做短路线逐帧最终画面检查。无未配置白黑帧，背景切换在 Covered 及保持期间不可见，透明揭开后无残留。 |
| R07 / AC07 | 暂停与缩放、取消和异常分阶段注入、默认缺失、资源迟到、销毁、重复与并发。检查输入、对象数、资源引用、订阅及重开。 |
| R08 / AC08 | 无配置与旧序列化、直接页面 API、普通动画、旧 Loading 和快速路径。定向选择 EmberTransitionLoadingTests、EmberLoadingProgressContractTests 相关用例；只做短测，额外长测另行授权。 |

代码完成后按 Ember 规范通过 Unity MCP 主动请求编译，核对域重载、Console，再运行定向检查。未取得实际帧证据不判视觉通过。消费端章节、真实艺术资源和白闪复现留给 Windward 单独接入验收。

**合并发布范围已确认**。用户要求 ET1 和转场升级一起发布。建议按新增兼容 API 预选 0.38.0，最终按发布基线、版本规范和模板兼容矩阵核定。发布前查远端分支与标签，核对跨次版本兼容、模板封存、ET1 源码清单及签收、转场定向回归、资源与 Starter。只提交相关成果，排除无关字体、工程设置、本机 Skill 发现副本等。发布成功后同步本机 Ember Starter。保留 ET1 消费端重签前置条件，不启动 WTL。
