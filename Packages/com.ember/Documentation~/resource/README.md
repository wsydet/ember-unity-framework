# Resource — 资源管理

资源入口是 `EmberResourceManager`，由 `IResourceProvider` 隔离后端。源码位于
[Resource/Runtime](../../Resource/Runtime)，默认实现为 `ResourcesProvider`。

Editor端图片分类、共享导入、SpriteAtlas检查/预览/更新/打包和可回退迁移见[美术资源与图集](art-and-atlas.md)。这些服务不进入Player程序集，也不改变默认加载后端。

## API

| 方法 | 行为 |
|---|---|
| `Initialize(provider, onComplete = null)` | 初始化后端，成功后注册服务并广播 ResourceReady |
| `LoadAssetAsync<T>(path, onComplete)` | 回调式资源加载，未就绪返回 null |
| `LoadAssetHandle<T>(path)` | 返回 `EmberAssetHandle<T>`，可查询状态、取消、释放 |
| `LoadFileAsync(path)` | 返回 `EmberFileHandle`，读取 bytes/text/filePath |
| `LoadFileSync(path)` | 同步读取小文件字节 |
| `LoadSceneAsync(sceneName, mode = Additive)` | 返回 `AsyncOperation`，Scene 模块负责激活时序和完成通知 |
| `UnloadAsset(path)` / `UnloadUnusedAssets()` | 委托后端释放资源 |

`IResourceProvider` 提供同名加载/释放方法和 `Progress`，后端初始化使用 `Initialize(Action<bool>)`。
该接口没有旧版的 `LoadSceneAsync(string, Action)` 签名。

## 初始化与重试

在 Unity 主线程调用 `Initialize`，Provider 也应在主线程返回结果。回调可能同步发生。

| 调用时机或结果 | 管理器行为 |
|---|---|
| 首次初始化尚未完成 | `IsInitialized` 为 false，本次后端尚未注册。此时再次请求立即回调 false，原请求继续 |
| Provider 成功且服务注册成功 | 先保证 `IsInitialized` 为 true、`Resolve<IResourceProvider>()` 返回该后端，再广播一次 `ResourceReady` 并通知成功 |
| 已就绪时再次请求 | 回调 true 表示现有服务已就绪，保留原后端，不再次广播 |
| Provider 返回失败或服务被其他注册占用 | 回调 false，不发布本次后端。排除冲突后可换后端重试。延迟工厂同样占用注册位置 |
| 初始化中销毁 | 结束本次请求并回调 false。重复回调、旧请求迟到的结果均忽略 |

初始化期间可以通过 `Progress` 查询候选后端的进度。判断能否加载资源请用 `IsInitialized`。
Provider 在给出结果前同步抛错时，管理器记录异常并通知失败。

### 外部注销或替换服务

管理器只撤销自己持有的注册。外部注销后重新登记的服务由外部负责，即使使用同一实例。
管理器失去注册后，`IsInitialized` 立即变为 false，`Progress` 返回 0，加载和卸载入口
停止使用旧后端。若在 `ResourceReady` 监听器中失去注册，本次完成回调也返回 false。

此时重复 `Initialize` 返回的回调结果为 false，直接启动会失败。先通过管理器生命周期
的 `Destroy()` 或单例销毁清理旧状态，若仍有外部注册，请其所有者撤销注册，再重新初始化。
普通初始化失败可直接重试，无需执行这一步。

### 默认启动

正常启动时，管理器在 `IEmberManager.Init()` 中同步建立默认的 `ResourcesProvider`。
需要自定义后端时，请在该阶段前通过管理器完成初始化。启动流程不会等待仍在进行的请求。
若此时仍有未完成请求或默认后端无法取得注册，启动失败并进入[管理器清理流程](../../Core/Runtime/Manager/README.md#启动失败时的清理责任)。

## Handle 与加载槽

`EmberAssetHandle<T>` 提供 Asset/IsDone/Succeeded/Error/IsCancelled/IsDisposed、Completed、Cancel 和 Dispose。所有请求与 Provider 通知在 Unity 主线程调用。Completed 成功传 T，失败/取消传 null；若已完成，订阅时立即通知，Dispose 后新增订阅忽略。单个回调异常被隔离并继续其他订阅。

```csharp
var handle = EmberResourceManager.Instance.LoadAssetHandle<UnityEngine.Sprite>("UI/Icons/coin");
handle.Completed += sprite => { if (sprite != null) { /* 显示 sprite */ } };
// 先卸下 Graphic 等对象上的拥有引用，再 handle.Dispose()。
```

Cancel 先进入 IsDone/IsCancelled 终态，再调用后端取消 hook 和一次 Completed(null)，不等于物理中断或释放。仍须 Dispose。Dispose 幂等，pending 先取消，成功/失败/取消均释放该请求 token 一次；成功 Dispose 不重复完成通知，清 Asset 且 Succeeded=false。释放捕获原 Provider 的 token，不通过 Manager 当前后端按路径卸载。

`EmberAssetHandleSlot<T>` 持有当前成功资源和 pending 请求：LoadAsync(path, onLoaded, reapplyIfCurrent=true) 按 Ordinal 精确地址去重，不 Trim/变更大小写。同成功地址同步回调；同 pending 地址替换回调，旧回调不再通知。不同地址失效旧代次并取消/Dispose pending。失败保留旧成功资源、LastError 给原因，失败地址不缓存，可重新请求。同步完成也不会漏接。reapplyIfCurrent=false 保留旧语义：回调 null。

CurrentAsset/CurrentAssetPath/LoadingAssetPath/TargetAssetPath/IsLoading 为查询入口。CancelLoading 只退休 pending；Clear 清空并可复用；Dispose 永久封闭。切换成功先提交新 current，再回调切换显示，finally 释放旧 handle；回调允许重入/抛错。Clear/Dispose 前必须先卸下显示引用。Slot 不是全局引用计数缓存。UI 每次请求结果、显示策略及池化见 [运行时扩展](../ui/runtime-extensions.md)。

### 外部 Provider 的每请求凭证

保留 IResourceProvider 原签名，用公开工厂和终结入口实现：

```csharp
// token 是本次后端操作的独立引用；示意接口由后端实现。
var handle = EmberAssetHandle<Sprite>.Create(path,
    cancel: token.Cancel,
    release: token.Release);
token.OnCompleted(sprite =>
{
    if (!handle.TryComplete(sprite, sprite != null, token.Error))
        token.ReleaseLateResult(sprite);
});
return handle;
```

Create 返回 pending，TryComplete 只接受一次 pending→terminal，重复/迟到返回 false。拒绝不接受资源所有权，Provider 仍负责自己的后端 token；无法物理取消时，已 release token 后迟到取得的引用也必须由 Provider 清理。cancel/release 独立且幂等，每个同路径请求都要拥有自己的凭证，不能双重释放同一个未增引用 token。不要按共享 asset 实例 Destroy。此合同不改变 EmberFileHandle 或场景加载，也未交付 Addressables/YooAsset 后端。

`EmberFileHandle` 保持原有状态和 GetBytes/GetText/GetFilePath，事件参数为文件句柄，勿与资产事件的 T 参数混淆。

## 选择 Resources 加载方式

需要异步加载时，在管理器首次 Init 前通过主线程完成注册。已经就绪时再次初始化会保留原后端。

```csharp
var provider = new ResourcesProvider(useAsync: true);
EmberResourceManager.Instance.Initialize(provider);
```

初始化仍同步完成。有效路径的资产回调、资产句柄和文件句柄由 Unity `Resources.LoadAsync<T>` 驱动。空路径立即失败，`LoadFileSync` 仍同步。相同实例按原始路径和请求类型合并进行中的加载，文件与同路径的 `TextAsset` 共用请求。完成前先移除合并记录，失败回调中可直接重试。

每个句柄独立取消和释放。文件句柄的 `IsCancelled` 与 `IsDisposed` 分别表示已取消和已释放。取消待处理请求时，`Completed` 收到失败句柄。释放后不接受新订阅。无句柄的回调无法单独取消。最后一名等待者取消后，原生加载仍可能继续，迟到结果按请求身份丢弃。

诊断可读取后端的 `UseAsync`、`PendingRequestCount`（仍有等待者的批次）和 `StartedRequestCount`（该实例发起的异步调用次数）。`Progress` 表示后端初始化进度。当前没有优先级调度、逐帧预算、预加载队列或额外的完成结果缓存。

## 默认后端的实际边界

- 资源使用相对于任意 `Resources` 目录的路径，不带扩展名。
- 无参构造保持原同步行为，资产和文件通过 `Resources.Load<T>` 读取，回调可在调用返回前执行。
- 文件加载以 `TextAsset` 获取字节；没有真实磁盘文件路径时 `GetFilePath()` 可以为空。
- `UnloadAsset(path)` 当前为空操作；`UnloadUnusedAssets()` 调用 Unity 释放未使用资源。
- Resources 的资产 Handle Dispose 仅放下强引用，不 Destroy/UnloadAsset 共享 Sprite/Texture，不提供逐请求物理卸载。
- 默认场景加载使用 Unity `SceneManager.LoadSceneAsync` 并返回其操作。
- Addressables/YooAsset Provider、下载和热更新尚未实现。

完整生命周期见 [Manager 文档](../../Core/Runtime/Manager/README.md)；场景激活见 [Scene](../scene/README.md)。
