# 可玩窗口与渲染边界

可玩窗口是目标 display 的屏幕像素矩形，与地图的 world Region 分别配置。默认窗口由正式 Play 页的透明 InputSurface Rect 提供。消费端可以使用 `HiddenObjectRectWindowProvider` 连接自己的轴对齐 UI Rect，或使用 `HiddenObjectInsetsWindowProvider` 按 safeArea 的四边归一边距解析窗口。场景对象只由本次页面/入口持有，不写入关卡或冻结 Plan。

```csharp
// 由消费UI owner在布局稳定后绑定；input的Graphic须完整覆盖该矩形。
IDisposable lease = world.BindPlayableWindow(
    new HiddenObjectRectWindowProvider(playableRect, "consumer.playable.rect", revision: 1),
    input);
// 退出该UI owner时释放。旧lease不会撤掉后来绑定的新窗口。
lease.Dispose();
```

自定义来源实现 `IHiddenObjectPlayableWindowProvider.TryResolve`，返回底左原点的同 display 屏幕矩形、稳定 SourceId 和配置 revision。解析器与 safeArea/display 求交，再将最小边向内取 ceil、最大边向内取 floor；同一个半开矩形同时约束输入与渲染。拒绝空矩形、无穷值、旋转/倾斜 UI、多 display 不一致和输入面覆盖不足；没有静默回退到旧固定坐标。

窗口变化会取消本次按压、拖动、惯性和提示移动，增加独立 Viewport 暂停。尺寸改变使用有界分片复核；平移或已缓存规格不重新扫描初始布局。实际输出相机、本版本 clip、页面显示和窗口内 raycast 路由均准备好后才清除 Viewport 暂停，保留设置、失焦等其他暂停理由。计时不补扣等待时间，恢复后须等旧设备触点全部释放再接受新起手。窗口不合法时保留当前 Session 和 Plan，关闭物品显示并给出诊断，UI 仍可返回；修正后复核同一 Plan。

## 新入口、三模式与页面装配

`HiddenObjectEntryOptions(HiddenObjectScrollMode? scrollMode=null, HiddenObjectViewportSpec viewport=null, Rect? region=null, HiddenObjectPlayableWindowSettings windowSettings=null, IHiddenObjectEntryWindowFactory windowFactory=null)` 在新生成前覆盖值。模式、参考ViewportSpec、Region进入布局身份；窗口的运行期provider/Graphic/Rect不放入Plan或存档。选V不自动交换地图宽高，Both不扩图。H覆盖地图高度、V覆盖宽度，Both使用明确worldHeight；参考逻辑尺寸来自制作或消费配置，导出PNG分辨率不参与布局。H/V起点左/顶，Both左上；碰到一边保留另一轴速度，Hint按二维完整可见范围定位。

`HiddenObjectEntryPresentation(settings, factory)` 复制窗口数值并保留消费工厂引用，沿确认请求和同Plan重试传递。Options只传factory时自动选择ExternalProvider；直接构造Presentation时须显式传ExternalProvider设置，否则具名拒绝来源冲突。provider-only工厂只解析矩形，不替消费UI补足输入覆盖；`IHiddenObjectPageWindowFactory.Bind(world, defaultInput)` 才能装配本页面输入面/排版并返回当次lease。正式页统一通过World的page-input装配接点持有并释放，消费方不要再手动重复Bind。

正式UI入口 `Game.UI.HiddenObjectGameEntry.StartAsync(string levelId, HiddenObjectEntryOptions options=null, int? seed=null, object owner=null, Func<bool> isCurrent=null)` 返回UniTask。省略seed使用正式新局来源；返回不等于已经开局或通关，仍须正常确认、场景与第一可玩帧门，准备错误读取LastError。消费UI关闭时以同owner调用CancelPreparation，isCurrent排除迟到结果。正在玩的会话不热换模式。

该入口实际位于无asmdef祖先的 **Assembly-CSharp**，不能在独立asmdef反向引用预定义程序集。下面装配代码放在消费UI预定义程序集；独立业务模块消费Runtime/Scene合同或接收上层导航委托。

```csharp
var mode = HiddenObjectScrollMode.Both;
var windows = new Game.HiddenObject.Samples.HiddenObjectSquareWindowFactory(300);
var options = new HiddenObjectEntryOptions(
    scrollMode: mode,
    viewport: new HiddenObjectViewportSpec(1, Vector2.one * 300, 6.875f,
        "consumer.square.v1", version: 2, mode: mode),
    region: new Rect(-11, -7.5f, 22, 15), windowFactory: windows);
await Game.UI.HiddenObjectGameEntry.StartAsync(levelId, options,
    owner: this, isCurrent: () => this != null && isActiveAndEnabled);
// 关闭该消费UI时：Game.UI.HiddenObjectGameEntry.CancelPreparation(this);
```

这些是隔离样例参数，不保证任意池/任务/屏幕都可生成或容纳。`Samples/ConsumerWindows/` 的独立程序集实际引用Runtime、Scene、Unity.ugui。方窗工厂每次Bind创建独立透明InputSurface、layout和World binding，合成一份lease；factory自身不是IDisposable。layout只认识本例Play页具名HUD结构，以Content为唯一owner，重复占用具名拒绝；退出恢复原锚点/pivot/位置/尺寸/active并注销渲染订阅，不自动排版任意消费Prefab。

方窗边长像素=`L*safe.height/360`，左留边=.025*safe.height。样例右栏另需至少550个UI逻辑单位，即 `(safe.xMax-left-side)*720/safe.height-32 >= 550`；300方窗的safe aspect约须≥1.6667。容量不足返回ViewportWindowInvalid并保留同Plan/暂停，不能暗缩物品或让HUD出屏；安全区恢复后重新准备。消费者自己的UI可声明其他排版与输入覆盖合同。

## 相机后处理策略

默认策略 `camera.private-stack.suppress-bloom.v1` 在 World 借用 MainCamera 期间使用独立 `VolumeStack`。每次该相机开始渲染时正常混合当前 Volume，再仅将私有 stack 的 Bloom intensity 设为0。当前配置的色调映射（本模板实际为 Neutral）、Vignette及经认证的逐像素颜色处理继续生效，也可保留消费配置的 ACES；策略不自行切换色调映射。共享 Profile、Global Volume、URP资产、UI Overlay的后处理开关和相机栈不被改写。

**同一个 MainCamera 上的其他世界内容在借用期间也没有 Bloom。** 这是相机级策略，不能把它描述为单 Sprite 后处理隔离。Sprite 的世界位置/缩放/按压/拖动/尾段仍走同一片元裁剪；消费物品动效接口继续只返回 Pose/tint，不需要取得 Renderer 或业务事务权限。

该路径当前支持 URP Base、原像素比例、无后置 AA/动态重采样，UI Overlay 后处理关闭；已认证 RendererFeature 为当前 SSAO，以及仅在 Overlay 上工作的 EUIBackdropRendererFeature。EUI Backdrop 将相机画面读取到独立纹理供有界 UI 材质采样，不把模糊结果写回世界的 activeColorTexture；其正常玻璃 UI 能力保留。Overlay 后置 Bloom/模糊、畸变、时变采样、未知 RendererFeature 等可能重新扩散或移动窗口边缘，返回 `ViewportPostProcessUnsupported` 并保持窗口暂停，不能自动关闭所有消费效果。恢复受支持的组合后自动重新准备。任意外部 shader 也不会自动获得裁剪，须在 World Prepare 时提供符合 `IHiddenObjectViewportClipAdapter` 合同的独立 owned 材质适配。

私有 stack 的恢复由 exact camera/data/stack owner 管理。安装时先赋 owned 非空 stack 再切 ViaScripting，避免 URP 的即时混合改写借入 stack；释放时先使 owned stack 无效，才恢复原引用/原更新模式，避免将随后销毁的 stack 放入 URP 缓存。原 ViaScripting stack 的内容与引用只借不改；外部 owner 已替换字段时不覆盖它。退出、准备失败、重试替换及异常均须配对释放本 owner 材质、stack 与渲染订阅。

相机策略的渲染订阅独立于窗口是否显示，隐藏期间也能在 URP 自动回池之前检测外部 mode 变更。仅 mode 被外部改变时，移除 owned stack、保留外部新 mode；外部直接替换的新 stack 不被覆盖。借入 data 的公开销毁 token 会提前释放 owned，避免其 OnDestroy 将本任务随后销毁的引用留入 URP 缓存。相机所有权已被接管时会暂停并要求交还相机后重新入场；消费端应先结束 World 的借用再主动更换相机/stack，不在渲染过程中绕过 owner 同时操作该 stack。

该策略不保留同一输出中的空间 Bloom。若消费产品必须保留此类后处理，需要在全部空间处理之后执行最终窗口合成，并单独验证颜色、背景、输入投影和资源成本；当前模板不承诺这条替代管线已实现。

运行与制作的最终支持状态以模板验证记录为准；中间诊断用全局 Bloom=0 对照不能作为正式窗口通过证据。
