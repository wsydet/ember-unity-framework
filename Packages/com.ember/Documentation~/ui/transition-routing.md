# 按情况选择转场

命名空间为 Ember.UI。已有项目继续使用直接传入 EUIPageDef 的 [Loading 会话](loading-sessions.md)。需要让多个入口共享视觉时，在一个 TopMost 宿主上配置转场，保持原有的进度逻辑与场景事务。

## 第一次接入

1. 在 Ember → UI 开发中心 → 转场设置中创建或选择 EUITransitionSettings。项目持有运行时资产引用。编辑器记住的选择不替代游戏初始化。
2. 在原 Loading 页根的 EUIBinding 中展开“转场宿主”。为效果指定铺满视口的挂点，明确指定应随遮幕隐藏的背景节点。背景、进度组与各效果使用独立节点。不要把页根或挂点当背景。未登记的 Image 不会由框架猜测并隐藏。
3. 在效果目录新建效果。资源方式填写当前 EUI 资源提供者可加载的 Prefab 地址，根上放唯一受控组件。组件槽方式在宿主登记唯一槽名和独立子节点的组件，在定义中选同名槽。两种来源只能选一种。自定义主视觉不需要额外挂方块。
4. 为 Default 指定可覆盖全屏的效果。给 RoomChange 与 GameExit 选择同一个 SoftWipe，再复制效果为 FastWipe，保留相同资源，缩短进入和退出时长。仅修改 RoomChange 的映射并应用，下一次切房会使用 FastWipe，退出仍使用 SoftWipe。编辑 SoftWipe 只影响仍引用它的情况。
5. 在游戏初始化阶段设置 EUIManager.DefaultLoadingPageDef，再向已初始化的 EUIManager 提交设置。运行时修改配置后再次提交。应用失败时修复报错对应的行，切勿在失败后无条件发起世界恢复。

~~~csharp
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Ember.UI;

public static class ProjectCurtain
{
    // 示例 GUID 只在首次声明时分配。实际值取自项目已登记的情况。
    public static readonly TransitionSituation ForestRecovery =
        new TransitionSituation("f5121fbf38d2479886bffbc44276104e");

    public static void Configure(EUIPageDef host, EUITransitionSettings settings)
    {
        EUIManager.DefaultLoadingPageDef = host;
        EUIManager.Instance.ApplyTransitionSettings(settings);
        EUIManager.Instance.SceneSituationSelector = request =>
            request.Type == Ember.Core.TransitionType.InPlace
                ? TransitionSituation.RoomChange : TransitionSituation.SceneChange;
    }

    public static async UniTask RunAsync(TransitionSituation situation,
        Func<CancellationToken, UniTask> recover, CancellationToken token)
    {
        if (recover == null) throw new ArgumentNullException(nameof(recover));
        token.ThrowIfCancellationRequested();
        using var curtain = EUIManager.Instance.BeginCurtain(situation,
            options: new EUICurtainOptions
            {
                SkipFakeProgress = true,
                SkipCustomTransition = true
            }, cancellationToken: token);
        try
        {
            await curtain.Covered;
            using var work = CancellationTokenSource.CreateLinkedTokenSource(token, curtain.Aborted);
            work.Token.ThrowIfCancellationRequested();
            await recover(work.Token);
            work.Token.ThrowIfCancellationRequested();
            await curtain.RevealAsync(token);
        }
        catch (OperationCanceledException)
        {
            curtain.Cancel();
            throw;
        }
        // using 在成功、取消或其他异常时均释放，原异常继续上抛。
    }
}
~~~

例中 recover 须在失败或取消返回前把游戏恢复到可显示状态。不可逆提交后由项目使用独立收尾令牌，等待世界稳定再揭开。若需要遮挡错误恢复，请在释放前完成。不要在外层仍持幕时等待内部 WhenInteractive。

## 身份、版本与资源

示例假定所有 InPlace 都是切房。项目可按实际业务判断，未设置选择器时，启用映射的内置场景遮幕使用 SceneChange。独立重生调用 `ProjectCurtain.RunAsync(TransitionSituation.Respawn, recover, token)`。直接调用 `CoverAsync()` 默认选 Default，调用者负责揭幕与释放。沿用旧页面签名时无需配置映射。

编辑器可检查 AssetDatabase 路径和 Resources 相对地址。外部提供器地址须在 Play 中验证。方块遮幕纹理应无 Alpha 通道，或可读且全部像素不透明。编辑器预览只展示方块主效果，宿主背景、附加动画和自定义组件须在 Play 中检查。

- 情况表示何时播，效果表示播哪一套视觉。两者为独立值类型，GUID 持久化，显示名称和排序不参与身份。新增情况时登记键、选择效果并由业务返回该键。新增效果只需创建定义和资源，再选中映射。不要在每次调用时生成新键。
- 迁移已有枚举时按声明类型和成员分别显式映射，禁止按整数跨枚举查找。重命名保留原键。删除共享项前先检查全部引用并替换，旧键不再分配。
- 每次会话绑定一份解析结果。不要在会话中直接修改正在播放的组件、材质或曲线。对运行配置的下一次提交只影响后续会话。未映射的有效情况只尝试 Default 一次。无效键、错误槽、资源缺失或不符合覆盖协议会失败，不得捕获错误后假定已经遮挡。
- 方块排布、曲线、外观与池由 EUITransitionBlock 管理。用组件面板切换预设，让组件填充实际参数，再调整方向与曲线。自定义方块参数、页面 OnCustomEnter/Exit 和自定义主效果是三个不同入口。按次时长优先于效果定义，再沿用组件时长。负值继承，零为瞬时，仍须经过渲染屏障。
- 主效果遮入 → 页面附加进入 → 覆盖等待 → 页面附加退出 → 主效果揭开。SkipCustomTransition 仅跳过页面附加动画。快速转场的 SkipFakeProgress 只控制进度。暂停由 SetPaused 控制，受控实现使用 playback.DeltaTime 和 Cancellation，默认非缩放时间。
- 自定义组件同时实现 IEUIControlledTransitionEffect 与 IEUITransitionLifecycle。PrepareTransition 清理旧状态并设定透明初态。进入完成时 IsCovered 必须准确反映遮挡，等待时由 TickCovered 推进环境动画。隐藏和 ResetTransition 可重复清理，取消时释放临时材质、事件和粒子。覆盖声明不能替代实际画面检查。

## 迁移与回退

若启用保持时显示背景，背景与主效果须分属独立子树。在共同父节点下让背景分支排在效果之前，避免独立 Canvas 排序覆盖该顺序。资源实例追加在挂点末尾。若校验拒绝播放，应同时修复已缓存的宿主实例或在安全时机重建页面。

保留原页面、正式资源和业务条件。先为本项目配置默认映射，再迁移场景和独立入口。已覆盖的外层会话可以让内部场景请求共享遮幕。直接传页面的旧调用继续使用原页面逻辑。需要回退时先结束当前会话，清除项目情况选择器，调用 ClearTransitionSettings() 并恢复旧页面调用。保留自定义资源，按需恢复原宿主的序列化设置。
