# Ember API 速查手册

## 项目中心模板与 Skill 自动化

Editor-only `Ember.Core.Editor.EmberProjectOperationService` 提供协议v1的`GetCapabilities/Preview/Apply/GetOperation` public JSON入口；保留原`EmberProjectSetup`正式事务和GUI签名。覆盖Save/Load/Bump/父同步/模板Skill及通用Skill，具名授权正常动作无模态，dirty/冲突/owner问题结构化返回。完整字段、幂等和重载/Recovery语义见[无模态协议](../../Packages/com.ember/Documentation~/maintenance/project-operations.md)。公共`ember-template-version`最低0.28.1且要求真实`template-maintenance-v1`，只维护源码工程，不用于消费端升级。

## 条件编辑器菜单

FSM 蓝图通过项目中心正式扩展 `ember.fsm.blueprint` 启用；旧 `EmberFsmBlueprintAccess.Register` 保留调用兼容但不再授予开关。参数与观察源 Register 继续声明 `ownerTemplateId/enabled`。入口统一为 `Ember/调试与诊断/蓝图观察器`，base 默认组合隐藏。新增接线必须显式声明所有者与模块条件，完整契约见 [蓝图模板隔离](../../Packages/com.ember/Documentation~/manual/fsm-blueprint-access.md)。

本地未发布的 `EmberExtensionProject` 提供 `Register/Load/Resolve/IsEnabled/Allows/Require/Save`；纯 `EmberExtensionCatalog.Resolve/PreviewDisable` 校验依赖、循环和兼容。`EmberRoomGraphService` 通过 `IEmberRoomGraphAdapter` 投影原图，执行 `Connect/Disconnect/ApplyLayout` 与 Undo/冲突回滚；图位置与世界坐标独立。消费项目可取得的 ID、默认配置、旧 API 对应及 Windward 接线样例见[可组合扩展迁移](../../Packages/com.ember/Documentation~/manual/composable-extensions.md)。

扩展 schema v2 用 `CreateConfiguration(ids)` 生成精确模板版本与传递依赖的契约版本/hash，`Save` 将配置和 Skill 发现副本同事务提交；不按模板名称自动启用。窗口使用 `CaptureScope/AllowsScope` 保留并核对版本身份。`EmberExtensionDocuments.Available/Read/Open` 依据扩展、模板版本、模块范围及文档 hash 提供专属文档索引，`RegisterModuleScope` 复用只读模块启用条件，`ComputeContentHash` 生成文档声明指纹。模板技能清单用 `requiredExtensions/requiredModuleScope` 声明范围，执行前调用 `EmberProjectSetup.GetTemplateSkillExecutionBlockReason`。术语入口：[框架 Wiki / 通用字典](../../Packages/com.ember/Documentation~/maintenance/glossary.md)。

`Ember.Core.Editor.EmberConditionalMenu.Register(path, visible, execute, enabled, priority)`返回可释放登记；`visible=false`实际移除菜单，`enabled=false`保留入口但阻止执行，执行前再次检查两项条件。`Refresh()`用于身份变更后的显式同步，编辑器同时按一秒间隔和projectChanged刷新。模板业务复用`EmberProjectSetup.IsTemplateActive`作为条件，不以资产残留判断身份。Unity 6内部动态菜单API的反射封装只位于该公共适配；不支持时拒绝登记，不降级为无条件菜单。Unity MCP编译、菜单真实增删及执行复查验证记录见[平台交付记录](platformer-delivery.md)；未实际切换模板或部署消费项目的限制在该记录中单列。

## 图片资源编辑器（0.16.0）

`Ember.Table.Editor.EmberImageLibraryWindow` 提供源表驱动的三栏图片管理基类；模板通过 `BuiltinSources()` 声明图片表，使用 `FolderAssetPath` 指定编辑器分组资产。`EmberImageSourceAsset` 可登记额外来源，明确 TableId、KeyColumn、ImageColumn、GroupColumns、Sprite 和 ImportFolder；不会按字段名猜测音频或图片。`EmberImageLibraryFolders` 按来源、自动分组和 Key 隔离逻辑目录。面板复用 `EmberTableSourceDocument.Save` 的外部修改检查与烘焙事务，新增图片保存失败时撤回。全部类型仅在 Editor 程序集中。

> **写代码前先查这里，避免重复造轮子。**
> 最后核对：2026-09-09；这是常用 API 速查，完整签名以当前源码和各模块文档为准。

---

## 目录

- [集合池](#集合池)
- [基础数据结构](#基础数据结构)
- [扩展方法](#扩展方法)
- [异步 STTask](#异步-sttask)
- [JSON](#json)
- [Unsafe / 原生内存](#unsafe--原生内存)
- [加密与哈希](#加密与哈希)
- [性能分级](#性能分级)
- [标记 Attribute](#标记-attribute)
- [事件系统](#事件系统)
- [服务定位 & 单例](#服务定位--单例)
- [日志](#日志)
- [状态机](#状态机)
- [Update 循环](#update-循环)
- [Manager 与 Module 组合模型](#manager-与-module-组合模型)
- [启动器](#启动器)
- [资源管理](#资源管理)
- [配置表](#配置表)
- [UI 管理](#ui-管理)
- [SceneUI](#sceneui)
- [场景管理](#场景管理)
- [音频管理](#音频管理)
- [输入管理](#输入管理)
- [相机管理](#相机管理)
- [Editor 工具（Editor-only）](#editor-工具editor-only)
- [其他接口](#其他接口)

---

## 集合池

> 使用规则：**Get/Return 必须成对出现**，Return 后不要再持有引用。

### ListPool\<T\>

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/ListPool.cs` |
| **命名空间** | `Ember.Basic` |
| **说明** | List 对象池。从池中取出的 List 保证容量 >= 指定值。归还时自动 Clear。 |

```csharp
var list = ListPool<int>.Get(16);   // 取
ListPool<int>.Return(list);         // 还

int cached = ListPool<int>.CachedCount;  // 当前缓存数量
ListPool<int>.Clear();                   // 清空所有缓存
```

| 成员 | 签名 |
|------|------|
| Get | `static List<T> Get(int capacity = 16)` |
| Return | `static void Return(List<T> list)` |
| Clear | `static void Clear()` |
| CachedCount | `static int CachedCount` |

### DictionaryPool\<K, V\>

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/DictionaryPool.cs` |
| **命名空间** | `Ember.Basic` |
| **说明** | Dictionary 对象池。归还时自动 Clear。 |

```csharp
var dict = DictionaryPool<string, object>.Get(16);
DictionaryPool<string, object>.Return(dict);
```

| 成员 | 签名 |
|------|------|
| Get | `static Dictionary<K, V> Get(int capacity = 16)` |
| Return | `static void Return(Dictionary<K, V> dict)` |
| Clear | `static void Clear()` |
| CachedCount | `static int CachedCount` |

### HashSetPool\<V\>

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/HashSetPool.cs` |
| **命名空间** | `Ember.Basic` |

```csharp
var set = HashSetPool<int>.Get();
HashSetPool<int>.Return(set);
```

| 成员 | 签名 |
|------|------|
| Get | `static HashSet<V> Get()` |
| Return | `static void Return(HashSet<V> set)` |
| Clear | `static void Clear()` |
| CachedCount | `static int CachedCount` |

### MemoryPool\<T\>

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/MemoryPool.cs` |
| **命名空间** | `Ember.Basic` |
| **说明** | 按实例管理的泛型对象池，每个池有独立的最大容量。池空返回 null，池满丢弃。适用纯 C# class（POCO、StringBuilder 等）。 |

```csharp
var pool = new MemoryPool<MyClass>(maxCapacity: 10);

var obj = pool.Get();          // 池空返回 null
bool ok = pool.Return(obj);    // 池满返回 false
bool can = pool.CanReturn;     // 是否还能归还
pool.Clear();
```

| 成员 | 签名 |
|------|------|
| ctor | `MemoryPool(int maxCapacity = 10)` |
| Get | `T Get()` |
| Return | `bool Return(T obj)` |
| Contains | `bool Contains(T obj)` |
| Clear | `void Clear()` |
| Count | `int Count` |
| CanReturn | `bool CanReturn` |

### EmberObjectPool\<T\>

| | |
|---|---|
| **位置** | `Packages/com.ember/Core/Runtime/Service/EmberObjectPool.cs` |
| **命名空间** | `Ember.Core` |
| **说明** | 带 IPoolable 回调的对象池（`T : class, new()`）。支持预填充、容量限制、统计。适用需要 OnTake/OnReturn 回调的对象。 |

```csharp
var pool = new EmberObjectPool<MyPoolable>(initialCapacity: 4, maxCapacity: 100, trackStats: true);
pool.Prewarm(4);
var obj = pool.Get();
pool.Return(obj);

// 统计
int free = pool.FreeCount;
int created = pool.TotalCreated;
```

| 成员 | 签名 |
|------|------|
| ctor | `EmberObjectPool(int initialCapacity=0, int maxCapacity=0, bool trackStats=false)` |
| Get | `T Get()` |
| Return | `void Return(T obj)` |
| Prewarm | `void Prewarm(int count)` |
| Clear | `void Clear()` |
| FreeCount | `int FreeCount` |
| TotalCreated | `int TotalCreated` |
| TotalRetrieved | `int TotalRetrieved` |
| TotalReturned | `int TotalReturned` |

### IPoolable

| | |
|---|---|
| **位置** | `Packages/com.ember/Core/Runtime/Service/EmberObjectPool.cs` |
| **说明** | 被 `EmberObjectPool` 管理的对象实现此接口以接收回调。 |

```csharp
void OnTakeFromPool();   // 从池中取出时
void OnReturnToPool();   // 归还到池中时
```

### IPool

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/IPool.cs` |
| **命名空间** | `Ember.Basic` |
| **说明** | 简单的可池化对象接口：`Dispose()` + `Revive()`。 |

### PoolRefCount（Editor 调试）

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/PoolRefCount.cs` |
| **说明** | Editor 下追踪对象池泄漏。`EnableCheck = true` 后记录每次 Get/Return 的堆栈。 |

```csharp
PoolRefCount.EnableCheck = true;              // 开启追踪
// ... 运行疑似泄漏的逻辑 ...
EmberDebug.Log(LogTags.Game, poolRefCount.AllLeakedObjStacks()); // 查看泄漏报告
PoolRefCount.EnableCheck = false;
poolRefCount.ClearAllStacks();
```

---

## 基础数据结构

### FloatCurve2D

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/FloatCurve2D.cs` |
| **说明** | 二维 AnimationCurve 组合 `{ AnimationCurve x, y; }`。Evaluate(t) 一次采样两条曲线返回 Vector2。 |

```csharp
var path = new FloatCurve2D { x = curveX, y = curveY };
Vector2 pos = path.Evaluate(0.5f);
```

### NaturalStringComparer

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/NaturalStringComparer.cs` |
| **说明** | 自然排序：把数字当数值比而不是字符比。"Frame_2" 排在 "Frame_10" 前面。单例 `Instance`。 |

```csharp
Array.Sort(files, NaturalStringComparer.Instance);
// "Frame_2", "Frame_10", "Frame_100" ← 自然序
// "Frame_10", "Frame_100", "Frame_2" ← 字典序（默认）
```

### QuickQueue\<T\>

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/QuickQueue.cs` |
| **命名空间** | `Ember.Basic` |
| **说明** | Dictionary + LinkedList 实现的快速双端队列。头尾 Push/Pop O(1)，任意位置 Remove O(1)，通过内部节点池减少重复 Push/Pop 分配；首次创建和扩容仍可能分配。支持排序模式。 |

```csharp
var q = new QuickQueue<string>();
q.PushLast("a");          // 尾部插入
q.PushFirst("b");         // 头部插入
var first = q.PopFirst(); // 头部弹出
q.Remove("a");            // 任意位置删除 O(1)
bool has = q.Contains("x");

// 排序模式
var sorted = new QuickQueue<int>((a, b) => a.CompareTo(b));
sorted.Push(3); sorted.Push(1); sorted.Push(2);
// 内部自动排序: 1, 2, 3
```

| 关键成员 | 签名 |
|----------|------|
| PushFirst / PushLast | `void PushFirst(T key)` / `void PushLast(T key)` |
| PopFirst / PopLast | `T PopFirst()` / `T PopLast()` |
| Remove / TryPop | `bool Remove(T key)` / `bool TryPop(T key)` |
| RemoveAll | `void RemoveAll(Predicate<T>)` — 条件批量删除 |
| Peek | `T Peek(bool first=false)` — 查看但不移除 |
| CopyTo | `void CopyTo(List<T> list)` |
| Clear / FreeCache | `void Clear()` / `void FreeCache()` |

### CacheSortedList\<K, V\>

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/CacheSortedList.cs` |
| **命名空间** | `Ember.Basic` |
| **说明** | 红黑树有序列表，优于 `SortedList<K,V>`：节点缓存无 GC、同 Key 可多值、O(1) ContainsKey、lower_bound / upper_bound。<br>⚠️ **Key 必须能比大小**——推荐 int 或 enum。Key 之间只有 Equals 关系的用 Dictionary。 |

```csharp
// int Key —— 技能等级表
var skills = new CacheSortedList<int, string>();
skills.Add(1, "火球");
skills.Add(5, "冰箭");
skills.Add(10, "雷击");
skills.TryGetGreaterOrEqual(7, out var kv);  // (10, "雷击")

// enum Key —— 品质倍率
var config = new CacheSortedList<Quality, float>();
config.Add(Quality.Common, 1f);
config.Add(Quality.Rare, 1.5f);

// 同 Key 多值
var list = new CacheSortedList<int, string>();
list.Add(3, "a");
list.Add(3, "b");   // Key=3 下存了 "a" "b" 两个值

// lower_bound / upper_bound
list.TryGetGreaterOrEqual(2, out var kv); // 查找 >= 2 的最小 key
list.TryPopGreater(1, out kv);           // 查找 > 1 的最小 key 并移除

list.GetKeys(myList);     // 按 Key 排序输出
list.FreeCache();         // 释放节点缓存
```

| 关键成员 | 签名 |
|----------|------|
| Add | `void Add(TKey key, TValue value)` |
| ContainsKey | `bool ContainsKey(TKey key)` — O(1) |
| Remove / RemoveKey | `bool Remove(TKey key, TValue value)` / `bool RemoveKey(TKey key, bool lastOrAll=true)` |
| TryGetGreaterOrEqual | `bool TryGetGreaterOrEqual(TKey key, out KeyValuePair<TKey,TValue> kv, bool remove=false)` |
| TryGetGreater | `bool TryGetGreater(TKey key, out KeyValuePair<TKey,TValue> kv, bool remove=false)` |
| TryPopGreaterOrEqual / TryPopGreater | 同上但 remove=true |
| Min / Max | `KeyValuePair<TKey, TValue> Min` / `Max` |
| FreeCache | `void FreeCache()` |

### ValueTypeList\<T\>

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/ValueTypeList.cs` |
| **命名空间** | `Ember.Basic` |
| **说明** | 值类型专用 List（`T : struct`）。与 `List<T>` 类似但提供 `GetRef(index)` 返回 ref 引用，支持零拷贝读写。 |

```csharp
var list = new ValueTypeList<Matrix4x4>(32);
list.Add(ref matrix);
ref var m = ref list.GetRef(0);  // 零拷贝引用
list.Sort((a, b) => ...);
```

| 关键成员 | 签名 |
|----------|------|
| Add | `void Add(ref T item)` |
| GetRef | `ref T GetRef(int index)` — 零拷贝 |
| Sort | `void Sort()` / `Sort(IComparer<T>)` / `Sort(Comparison<T>)` |
| BinarySearch | `int BinarySearch(T item)` |
| Remove / RemoveAt / RemoveRange | 标准 List 风格 |
| Reverse | `void Reverse()` / `Reverse(int index, int count)` |

### StringView

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/StringView.cs` |
| **命名空间** | `Ember.Basic` |
| **说明** | 零分配子串视图。不复制字符，只记录起始位置和长度。支持 == 比较 string 和 StringView、忽略大小写比较、Substring 链式截取、零分配 Split。 |

```csharp
var view = new StringView("hello/world/file.txt");

// 零分配 Split
var parts = "a.b.c".SplitToStringViews('.');
// parts: [StringView("a"), StringView("b"), StringView("c")]

// 比较
if (view == "hello") { ... }
var insensitive = new StringView("HELLO", ignoreCaseCompare: true);
if (insensitive.Equals("hello")) { ... }

// 链式子串
var sub = view.Substring(6, 5);  // "world"
```

| 成员 | 签名 |
|------|------|
| ctor | `StringView(string str, int start, int length, bool ignoreCaseCompare=false, bool calcHash=false)`；另有完整字符串重载 |
| Substring | `StringView Substring(int start, int length, bool calcHash=false)` — 零分配 |
| Equals | `bool Equals(string other)` / `bool Equals(StringView other)` |
| == / != | 支持 `StringView==StringView`, `StringView==string`, `string==StringView` |
| ToString | `override string ToString()` — **有 GC 分配** |
| indexer | `char this[int index]` |

### NativeDataView / NativeUDTView

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Unsafe/NativeDataTypes.cs` |
| **命名空间** | `Ember.Basic` |

`IntPtr` 是一个整数大小的指针，指着 C# 托管堆之外的某块原生内存。GC 完全不知道这块内存的存在，
必须自己管理生命周期。这两个结构体就是给 `IntPtr` 套一层有语义的壳：

- `NativeDataView` = IntPtr + Length + Managed（是否自己管释放）
- `NativeUDTView` = 纯 IntPtr（指向某个 C++ 对象的指针）

放在 `Unsafe/` 目录是因为 IntPtr 天然不安全——用错了就是硬崩溃，跟用没用 `unsafe` 关键字无关。

### SharedConst

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Utils/Const.cs` |
| **命名空间** | `Ember.Basic` |
| **说明** | 程序里有些值被反复 new 几万次但永远不变。与其每次都 new，不如 new 一次全局共用。 |

```csharp
// ❌ 每次都 new
string[] result = new string[0];
string[] lines = text.Split(new[] { "\r\n", "\n" }, ...);

// ✅ 用预分配好的
string[] result = SharedConst.EmptyStringArray;
string[] lines = text.Split(SharedConst.LineSeparators, ...);
```

| 字段 | 场景 |
|------|------|
| `EmptyStringArray` | 方法返回空结果，替代 `new string[0]` |
| `EmptyUintArray` | uint 版本 |
| `ZeroUintArray` | 需要 `new uint[] { 0 }` 时 |
| `LineSeparators` | `string.Split` 按换行分割 |
| `SharedStringBuilder` | 临时拼字符串，**用前先 Clear** |
| `SharedStringBuilder2` | 备用，同上 |

StringBuilder 是共享可变对象——只在确定不会被并发访问的单线程场景下用。

### PerformanceLevel

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/PerformanceLevel.cs` |
| **命名空间** | `Ember.Basic` |
| **说明** | 框架统一的设备性能五档分级枚举。画质分级、LOD 策略、特效密度、帧率目标等都基于此枚举做判断。 |

```csharp
var level = GraphicLevelUtils.GetCurrentLevel();
if (level <= PerformanceLevel.High) { EnableHighQualityEffects(); } // VeryHigh=0、High=1
```

| 枚举值 | 说明 |
|--------|------|
| `VeryHigh` | 旗舰设备（如 iPhone 15 Pro、Adreno 750 + 12GB） |
| `High` | 高端设备（如 iPhone 13、Adreno 660 + 8GB） |
| `Mid` | 中端设备（如 iPhone 10、Adreno 620 + 6GB） |
| `Low` | 低端设备（如 iPhone 8、Adreno 512 + 4GB） |
| `VeryLow` | 入门设备（如 Mali-T、3GB 以下） |

---

## 存档

### DataSaver

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/DataSaver.cs` |
| **说明** | 基于 JsonUtility 的 JSON 存档工具，读写 `Application.persistentDataPath`。 |

```csharp
DataSaver.Save("settings.json", mySettings);
if (DataSaver.TryLoad<MySettings>("settings.json", out var data))
    ApplySettings(data);
DataSaver.Delete("settings.json");
bool exists = DataSaver.Exists("settings.json");
```

> 当前 DataSaver 仅有同步文件 I/O，异步存档尚未提供。

---

## 扩展方法

### 集合扩展 (`CollectionExtension`)

> 位置: `Packages/com.ember/Basic/Runtime/Extension/CollectionExtension.cs`, 命名空间 `Ember.Basic`

| 方法 | 说明 |
|------|------|
| `dict.ForEach((k,v) => ...)` | 遍历 Dictionary；委托/闭包分配需单独评估 |
| `e.ForEach(x => ...)` | 遍历 IEnumerable；枚举器和委托可能分配 |
| `e.ForEach((x,i) => ...)` | 带索引遍历 |
| `list.ParallelForEach(x => ...)` | 并行遍历，异常收集后统一抛出 |
| `e.ToHashSet()` | IEnumerable → HashSet |
| `e.JoinToString(",")` | 分隔符连接为字符串 |
| `obj.ConvertTo<T>()` | 类型转换（⚠️ 有装箱） |
| `dict.Add(key, value)` | `Dictionary<K,List<V>>` 专用：Key 不存在自动创建 List |
| `collection.IsNullOrEmpty()` | 集合空判 |
| `hashSet.AddRange(items)` | HashSet 批量添加 |
| `hashSet.RemoveAll(pred)` | HashSet 条件批量删除 |
| `dict.RemoveAll(keyPred)` | Dictionary 按 Key 条件批量删除 |
| `linkedList.RemoveAll(pred)` | LinkedList 条件批量删除 |

### 数学扩展 (`MathExtension`)

> 位置: `Packages/com.ember/Basic/Runtime/Extension/MathExtension.cs`, 命名空间 `Ember.Basic`

补上 Unity 自带 Mathf/AnimationCurve 没给的工具。

| 方法 | 说明 |
|------|------|
| `x.IsBetween(min, max)` | x 是否在区间内（不含边界），`[NoGC]` |
| `x.IsBetweenInclusive(min, max)` | 含边界版本，`[NoGC]` |
| `PointOnCircle(center, radius, angle)` | 圆上坐标，`[NoGC]` |
| `TrySolveQuadratic(a,b,c, out x1, out x2)` | 解一元二次方程。true=实数解，false=复数解，`[NoGC]` |
| `seconds.ToTimeString()` | 秒数 → "HH:MM:SS"，`[HasGC]` |
| `curve.EvaluateDerivative(t)` | 数值微分求导数，`[NoGC]` |
| `curve.CreateDerivativeCurve()` | 创建导数曲线，`[HasGC]` |

> `WrapAngle360` 已移除 → 用 `Mathf.Repeat(angle, 360f)`。
> `GetComponentsInChildrenDeep` 已移除 → 用 `GetComponentsInChildren<T>(true)`。

### 字符串扩展 (`StringExtension`)

> 位置: `Packages/com.ember/Basic/Runtime/Extension/StringExtension.cs`, 命名空间 `Ember.Basic`

`ToAlphaLower` 只转换 A–Z，适合受控 ASCII 标识符。其它方法的比较规则以实现为准，例如 `EqualsIgnoreCase` 使用 `string.Compare`。这里不提供未经基准测试的速度或零分配保证。

| 方法 | 说明 |
|------|------|
| `str.IsNullOrEmpty()` | 同 `string.IsNullOrEmpty` |
| `str.IsEmpty()` | 是否为空白字符串 |
| `str.HasNonASCII()` | 实现检查 c >= 255；不是严格的 ASCII（0–127）校验 |
| `sb.HasNonASCII()` | StringBuilder 版 |
| `str.ToAlphaLower()` | ASCII-only 小写，先检查是否有大写，无则直接返回原串避免分配 |
| `StringExtension.HasUpperChar(str)` | 是否包含大写 ASCII 字符 |
| `str.ContainsIgnoreCase(cmp)` | ASCII-only 忽略大小写 Contains，`[HasGC]`（内部分配） |
| `a.EqualsIgnoreCase(b)` | 忽略大小写相等判断 |
| `str.ToInt()` | 安全 int 解析，失败 = 0 |
| `path.ParseLowerCaseFilename(ref buf)` | 提取文件名转小写，复用 char 缓冲区，`[HasGC]` |
| `str.StartsWithIdx(cmp, startIdx, ignoreCase)` | 从指定位置比较前缀，**`[NoGC]`** |
| `str.EndsWithIdx(cmp, endIdx, ignoreCase)` | 到指定位置比较后缀，**`[NoGC]`** |
| `str.EndsWith(StringView)` | 与 StringView 比较后缀 |
| `str.SplitToStringViews('│')` | 分割为 StringView 数组，不复制子串字符，但会创建结果数组 |
| `str.SplitToStringViews(char[])` | 多字符分割 |

### GameObject / Component 扩展 (`GameObjectComponentExtensions`)

> 位置: `Packages/com.ember/Extensions/Runtime/Extension/GameObjectComponentExtensions.cs`, 命名空间 `Ember.Extensions`

| 方法 | 说明 |
|------|------|
| `obj.GetOrAddComponent<T>()` | 获取组件，不存在则自动添加。`[NoGC]` |
| `component.GetOrAddComponent<T>()` | 在同一 GameObject 上获取或添加组件。`[NoGC]` |

```csharp
// GameObject 版本
var rigidbody = obj.GetOrAddComponent<Rigidbody>();

// Component 版本（在已有组件所在 GameObject 上操作）
var collider = transform.GetOrAddComponent<BoxCollider>();
```

---

## 异步 STTask

> 位置: `Packages/com.ember/Basic/Runtime/Async/`, 命名空间 `Ember.Basic.Tasks`

**核心类型**：支持 async/await 的值类型 Task。

### 与 UniTask 的关系

STTask 位于 Basic，提供完成值、取消和 CompletionSource 等基础异步信号。UniTask 以源码随 `com.ember/UniTask` 交付，Core、Scene、UI 等框架代码也使用它；不存在“框架禁止依赖 UniTask”的边界。新增代码优先沿用所在模块的异步类型，避免为了分层重复包装。

`STTask` 本身是值类型；CompletionSource、闭包及实际操作仍可能分配内存。

```csharp
// 创建已完成 Task
STTask<int> t1 = STTask.FromResult(42);
STTask t2 = STTask.CompletedTask;

// 手动控制完成
var tcs = new STTaskCompletionSource<int>();
StartAsyncWork(result => tcs.TrySetResult(result));
int val = await tcs.Task;

// 异常 / 取消
tcs.TrySetException(new Exception("fail"));
tcs.TrySetCanceled();
```

| 类型 | 说明 |
|------|------|
| `STTask` | 值类型 partial struct，无返回值 |
| `STTask<T>` | 值类型 struct，有返回值。支持 `implicit operator STTask` 转换 |
| `STTaskCompletionSource` | class，手动控制 STTask 完成 |
| `STTaskCompletionSource<T>` | class，手动控制 STTask\<T\> 完成 |
| `IAwaiter` | 接口，无返回值 |
| `IAwaiter<T>` | 接口，有返回值 |
| `AwaiterStatus` | 枚举：`Pending / Succeeded / Faulted / Canceled` |
| `STAsyncTaskMethodBuilder` | struct，编译器构建器（无返回值） |
| `STAsyncTaskMethodBuilder<T>` | struct，编译器构建器（有返回值） |

**工厂方法** (`STTask` 静态方法)：
- `STTask.FromResult(T value)` / `STTask.CompletedTask`
- `STTask.FromException(Exception)` / `STTask.FromException<T>(Exception)`
- `STTask.FromCanceled()` / `STTask.FromCanceled(CancellationToken)`
- `STTask.FromCanceled<T>()` / `STTask.FromCanceled<T>(CancellationToken)`

---

## JSON

> 位置: `Packages/com.ember/Basic/Runtime/LitJson/`, 命名空间 `Ember.Basic.LitJson`
> LitJSON 库 (public domain)，完整 JSON 库，8 个文件。

<h3>与 Unity JsonUtility 的区别</h3>

Unity 内置的 `JsonUtility` 只能处理"提前定义好 class 结构"的对象，不支持 Dictionary、
不支持动态字段。LitJson 补上这些缺口：

| 场景 | 用什么 |
|------|--------|
| 简单对象序列化（已知结构） | `JsonUtility` |
| JSON 结构不固定、需要动态访问 | `JsonData` |
| 大文件、逐 Token 读取 | `JsonReader` / `JsonWriter` |

<h3>常用 API</h3>

```csharp
// 对象 ↔ JSON
string json = JsonMapper.ToJson(myObj);
MyType obj = JsonMapper.ToObject<MyType>(jsonString);

// 动态解析 —— 不提前定义类，像字典一样访问
JsonData data = JsonMapper.ToObject(jsonString);
string name = (string)data["name"];
int age = (int)data["age"];
foreach (JsonData item in data["items"]) { ... }

// 流式读取 —— 大文件逐 Token 处理
var reader = new JsonReader(jsonString);
while (reader.Read()) {
    if (reader.Token == JsonToken.PropertyName) { ... }
}
```

| 类型 | 说明 |
|------|------|
| `JsonMapper` | JSON ↔ 对象互转（最常用，静态方法） |
| `JsonData` | 动态 JSON 数据，索引访问，隐式类型转换 |
| `JsonReader` | 流式读取 JSON |
| `JsonWriter` | 流式写入 JSON（支持 PrettyPrint 格式化） |
| `IJsonWrapper` | JSON 数据统一接口 |
| `JsonType` | enum: `None/Object/Array/String/Int/Long/Double/Boolean` |
| `JsonException` | JSON 解析异常 |

内部实现文件（不需要直接使用）：`Lexer`、`ParserToken`、`JsonMockWrapper`、`Netstandard15Polyfill`

---

## Unsafe / 原生内存

> 这些工具绕过 C# 内存安全，直接操作指针或原生内存。**日常写游戏逻辑用不到**，底层网络/资源/序列化才用。

| 类型 | 位置 | 说明 |
|------|------|------|
| `UnsafeStringExtensions` | `Packages/com.ember/Basic/Runtime/Unsafe/UnsafeString.cs` | UTF-8 字节流直接写入 string 内部缓冲区，绕过 `Encoding.UTF8.GetString` 的中间分配 |
| `NativeDataView` | `Packages/com.ember/Basic/Runtime/Unsafe/NativeDataTypes.cs` | IntPtr + Length + Managed，给原生内存指针套一层语义壳 |
| `NativeUDTView` | `Packages/com.ember/Basic/Runtime/Unsafe/NativeDataTypes.cs` | 纯 IntPtr 视图，指向某个 C++ 对象 |

UnsafeStringExtensions 最危险的一行：`*((int*)dest - 1) = destIdx` —— 直接覆盖了 .NET 运行时 string 对象的内部长度字段。
正常 C# 里 string 是不可变的，永远不能改。搞错了会把运行时搞崩。

```csharp
// 零分配 UTF-8 解码 —— 仅底层网络/资源层用
unsafe {
    byte* utf8Bytes = ...;
    int charCount = UnsafeStringExtensions.Utf8Length(utf8Bytes);
    var str = new string('\0', charCount);                     // 先 new 空壳
    str.CopyFromUTF8ByteBuffer(utf8Bytes, sizeInBytes);       // 指针灌数据
}
```

> 正常业务代码用 `Encoding.UTF8.GetString()` 就行，不要碰这些。

---

## 加密与哈希

> 位置: `Packages/com.ember/Basic/Runtime/Utils/CryptographyUtils.cs`, 命名空间 `Ember.Basic`

### CryptographyUtils

CRC32C、MD5、Base64、XOR 混淆等常用算法的静态工具类。所有方法标注了 `[NoGC]` / `[HasGC]`。

```csharp
// CRC32C
int crc = CryptographyUtils.ComputeCrc32("hello");
int crc2 = CryptographyUtils.ComputeCrc32(bytes);

// MD5
string md5 = CryptographyUtils.GetMD5("hello");
string md5File = CryptographyUtils.GetMD5File("path/to/file.bundle");

// Base64
string b64 = CryptographyUtils.EncodeBase64("hello");
string decoded = CryptographyUtils.DecodeBase64(b64);

// XOR 混淆（原地修改，非加密）
int reserve = CryptographyUtils.Obfuscate(ref seed, data, offset: 0);

// 字节数组 → hex 字符串
string hex = CryptographyUtils.ArrayToHexString(bytes);
```

| 方法 | 说明 | GC |
|------|------|-----|
| `ComputeCrc32(string)` | 字符串 CRC32C（UTF-8 编码） | `[HasGC]` |
| `ComputeCrc32(byte[])` | 字节数组 CRC32C | `[NoGC]` |
| `ComputeCrc32(byte[], int offset, int length)` | 指定范围 CRC32C | `[NoGC]` |
| `GetMD5(string)` | 字符串 MD5，返回小写 hex | `[HasGC]` |
| `GetMD5(byte[])` | 字节数组 MD5，返回小写 hex | `[HasGC]` |
| `GetMD5File(string)` | 文件 MD5，用 FileStream 读取 | `[HasGC]` |
| `EncodeBase64(string)` / `EncodeBase64(byte[])` | Base64 编码 | `[HasGC]` |
| `DecodeBase64(string)` | Base64 解码为 UTF-8 字符串 | `[HasGC]` |
| `ArrayToHexString(byte[])` | 字节数组 → 小写 hex 字符串 | `[HasGC]` |
| `Obfuscate(ref int seed, byte[] data, int offset=0)` | XOR 混淆（原地修改），返回 reserve | `[NoGC]` |

> CRC32C 使用 Castagnoli 多项式（0x82F63B78）查表法，与 Java CRC32C 行为一致。
> MD5 已从 `MD5CryptoServiceProvider` 迁移为 `MD5.Create()`（兼容 .NET 5+）。
> **Obfuscate 不是加密算法**，不可用于安全敏感场景。

---

## 性能分级

> 位置: `Packages/com.ember/Basic/Runtime/Utils/GraphicLevelUtils.cs` + `Packages/com.ember/Basic/Runtime/Base/PerformanceLevel.cs`, 命名空间 `Ember.Basic`

### GraphicLevelUtils

自动检测手机 GPU / CPU / RAM，映射到 `PerformanceLevel` 五档（VeryHigh → VeryLow）。
检测结果缓存在 PlayerPrefs 中，后续启动直接读取。

```csharp
// 确保已初始化（首次调用时自动检测并缓存）
GraphicLevelUtils.EnsurePhoneLevelInitialized();

// 查询
var level = GraphicLevelUtils.GetCurrentLevel();
bool isHigh = GraphicLevelUtils.IsHighOrHighestPhone();
bool isFlagship = GraphicLevelUtils.IsHighestPhone();
bool isEntry = GraphicLevelUtils.IsLowestPhone();

// 帧率
GraphicLevelUtils.SetFrameRatePrefs(60);
int fps = GraphicLevelUtils.GetFrameRatePrefs(60);
```

检测策略：

| 平台 | 方法 | 依据 |
|------|------|------|
| iOS | iPhone/iPad 代数 | iPhone 15+ → VeryHigh, iPhone 10-12 → Mid |
| Android | GPU 型号数据库 | Adreno 740 / Mali-G715 / Maleoon 910 等 30+ 款 |
| Fallback | RAM + CPU | 12GB+2.5GHz → VeryHigh, 3GB以下 → VeryLow |

| 方法 | 说明 |
|------|------|
| `EnsurePhoneLevelInitialized()` | 检测并缓存手机档位（已缓存则跳过） |
| `GetCurrentLevel()` | 返回 `PerformanceLevel` 枚举值 |
| `IsHighOrHighestPhone()` | High 或 VeryHigh |
| `IsHighestPhone()` | VeryHigh |
| `IsLowestPhone()` | VeryLow |
| `SetFrameRatePrefs(int)` / `GetFrameRatePrefs(int)` | 帧率设置 |
| `GetGraphicLevel(Action<int,int>)` | 协程：综合硬件档位+画质设置，回调返回有效档位和帧率 |

> TODO: GPU 型号阈值（Adreno / Mali / Maleoon / PowerVR 等 30+ 款）计划提取为 `EmberPerformanceConfigSO`
> ScriptableObject，使规则可在 Inspector 编辑。

### PerformanceLevel

五档枚举：`VeryHigh`(0) → `High`(1) → `Mid`(2) → `Low`(3) → `VeryLow`(4)。
详见 [基础数据结构](#基础数据结构)。

---

## 标记 Attribute

| Attribute | 命名空间 | 说明 |
|-----------|---------|------|
| `[HasGC]` | `Ember.Basic` | 标记会产生 GC 分配 |
| `[NoGC]` | `Ember.Basic` | 标记零 GC 分配 |
| `[ForTest]` | `Ember.Basic` | 仅供测试 |
| `[ForDebug]` | `Ember.Basic` | 仅供调试 |
| `[Legacy]` | `Ember.Basic` | 遗留代码，计划移除 |
| `[EmberInitOrder(order)]` | `Ember.Core` | 指定 Manager 初始化顺序 |
| `[Il2CppEagerStaticClassConstruction]` | `Unity.IL2CPP.CompilerServices` | IL2CPP polyfill |
| `[Il2CppSetOption(option, value)]` | `Unity.IL2CPP.CompilerServices` | IL2CPP polyfill |
| `[AsyncMethodBuilder(typeof(...))]` | `System.Runtime.CompilerServices` | async/await polyfill |
| `[DisplayFirstElementInHeader]` | `Ember.Basic` | Inspector 中数组 foldout 用第一个子元素的值当标题 |

**EmberInitOrder 预设值**：`Core=100, Time=105, Resource=200, Audio=300, Input=400, UI=500, Scene=600, Game=700, Default=1000`

---

## 事件系统

> 位置: `Packages/com.ember/Core/Runtime/Event/`, 命名空间 `Ember.Core`

### EmberEventBus

全局事件总线。int-key + 0~4 个泛型参数。Subscribe 返回 `IDisposable`，Unsubscribe 或 Dispose 均可取消。延迟操作队列保证遍历安全。

```csharp
// 订阅 — 返回 IDisposable
IDisposable sub = EmberEventBus.Subscribe(EmberBroadcastEvent.SceneLoaded, OnSceneLoaded);
EmberEventBus.Subscribe<int>(MyEvents.PlayerDied, score => { ... });

// 播报
EmberEventBus.OnNext(EmberBroadcastEvent.ResourceReady);
EmberEventBus.OnNext(MyEvents.PlayerDied, 100);

// 取消
sub.Dispose();  // 或 EmberEventBus.Unsubscribe(key, handler);

// 查询
bool has = EmberEventBus.HasSubscribers(key);
```

| 方法 | 说明 |
|------|------|
| `Subscribe(key, Action)` | 无参订阅，返回 IDisposable |
| `Subscribe<T>(key, Action<T>)` | 1 参数 |
| `Subscribe<T1,T2>(key, Action<T1,T2>)` | 2 参数 |
| `Subscribe<T1,T2,T3>(key, Action<T1,T2,T3>)` | 3 参数 |
| `Subscribe<T1,T2,T3,T4>(key, Action<T1,T2,T3,T4>)` | 4 参数 |
| `OnNext(key)` / `OnNext<T>(key, arg)` | 同步播报 |
| `Unsubscribe(key, handler)` | 取消订阅 |
| `HasSubscribers(key)` | 是否有订阅者 |
| `PostNext(key)` / `PostNext<T>(key, arg)` | 延迟到下一帧播报 |
| `ClearSubscribers(key)` / `ClearAllSubscribers()` | 清空 |
| `FlushPostQueue()` | 消费延迟播报队列（由 GameLauncher 调用） |

### EmberEventGroup

| | |
|---|---|
| **位置** | `Packages/com.ember/Core/Runtime/Event/EmberEventGroup.cs` |
| **说明** | 批量管理事件订阅，一键清理。一个 UI 页面或模块在初始化时订阅多个事件，退出时只需 Dispose 此 Group。 |

```csharp
private readonly EmberEventGroup _events = new();

void Start()
{
    _events.Add(EmberBroadcastEvent.SceneLoaded, OnSceneLoaded);
    _events.Add(MyEvents.ItemAcquired, (int itemId) => UpdateInventory(itemId));
}

void OnDestroy()
{
    _events.Dispose();  // 一键清理所有订阅
}
```

| 方法 | 说明 |
|------|------|
| `Add(key, Action)` | 订阅无参事件 |
| `Add<T>(key, Action<T>)` | 订阅 1~4 参事件 |
| `Clear()` | 清理所有订阅（可复用） |
| `Dispose()` | 清理并标记为已释放 |

### EmberBroadcastEvent

框架广播事件 Key 常量表。按模块分配区间，间隔 1000：

| 常量 | 值 | 含义 |
|------|----|------|
| `CoreReady` | 1001 | Core 初始化完成 |
| `CoreShutdown` | 1002 | Core 退出 |
| `GameStateChanged` | 1003 | 游戏状态切换 |
| `InitSceneReady` | 1004 | Init 场景加载完毕 |
| `InitAnimationDone` | 1005 | 启动动画播放完毕 |
| `ResourceReady` | 2001 | Resource 初始化完成 |
| `ResourceShutdown` | 2002 | Resource 退出 |
| `UIReady` | 3001 | UI 初始化完成 |
| `UIShutdown` | 3002 | UI 退出 |
| `SceneLoaded` | 4001 | 场景加载完毕 |
| `SceneLoadStart` | 4003 | 场景开始加载 |
| `SceneLoadDone` | 4004 | 场景加载完成 |
| `SceneUnloading` | 4002 | 场景即将卸载 |
| `AudioReady` | 5001 | Audio 初始化完成 |
| `AudioShutdown` | 5002 | Audio 退出 |
| `InputReady` | 6001 | Input 初始化完成 |
| `InputShutdown` | 6002 | Input 退出 |
| `LanguageChanged` | 7001 | 全局语言已切换（载荷为新语言标识）|

`LanguageChanged` 由 `Ember.UIExtension.TextLocalization.PublishLanguageChanged(language)` **单一发布**：
发布前它已经重刷过所有活动 `TMPEx`，所以订阅方只需重刷「自己持有的运行期文本」
（剧情正文、选项、历史这类不挂在 `TMPEx` Key 上的字符串）。语言偏好不进存档、不影响剧情指纹，
该事件只表达显示语言变化。

---

## 服务定位 & 单例

### EmberSingleton\<T\> / EmberMonoSingleton\<T\>

| | |
|---|---|
| **位置** | `Packages/com.ember/Core/Runtime/Service/EmberSingleton.cs` |
| **命名空间** | `Ember.Core` |

| 类型 | 说明 |
|------|------|
| `EmberSingleton<T>` | 纯 C# 单例基类（`T : class, new()`）。线程安全，懒初始化。`Instance` / `IsValid` / `TryGetInstance(out T)` / `Destroy()` |
| `EmberMonoSingleton<T>` | MonoBehaviour 单例。**无** DontDestroyOnLoad |
| `EmberMonoSingletonDontDestroy<T>` | MonoBehaviour 单例。**有** DontDestroyOnLoad |

```csharp
var mgr = EmberSingleton<MyManager>.Instance;
bool ok = EmberSingleton<MyManager>.IsValid;
bool exists = EmberSingleton<MyManager>.TryGetInstance(out var existing);
EmberSingleton<MyManager>.Destroy();

// MonoBehaviour 版本
var mgr = EmberMonoSingleton<MyMono>.Instance;
```

### EmberServiceLocator

| | |
|---|---|
| **位置** | `Packages/com.ember/Core/Runtime/Service/EmberServiceLocator.cs` |
| **说明** | 轻量 DI：接口→实现映射。支持即时注册和延迟工厂。 |

```csharp
// 注册
EmberServiceLocator.Register<IMyService>(new MyService());
EmberServiceLocator.RegisterLazy<IMyService>(() => new MyService());

// 解析
var svc = EmberServiceLocator.Resolve<IMyService>();
var svc = EmberServiceLocator.TryResolve<IMyService>();  // null if not registered

// 查询 & 移除
bool ok = EmberServiceLocator.IsRegistered<IMyService>();
EmberServiceLocator.Unregister<IMyService>();
EmberServiceLocator.ClearAll();
```

### EmberBaseSO

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Base/EmberBaseSO.cs` |
| **说明** | 带继承溯源面板的 ScriptableObject 基类。创建 SO 时继承此类。 |

---

## 日志

> 位置: `Packages/com.ember/Basic/Runtime/Debug/`, 命名空间 `Ember.Basic`
> **规则**: 禁止直接用 `Debug.Log`，全部走 `EmberDebug`。

### EmberDebug

```csharp
private const string TAG = LogTags.CoreEventBus;

EmberDebug.LogInit(TAG, "事件总线已初始化");
EmberDebug.LogFlow(LogTags.Game, "开始读取进度");
EmberDebug.LogData(LogTags.Game, "已读取进度");
EmberDebug.LogState(LogTags.CoreStateMachine, "Main → Gameplay");
EmberDebug.LogEvent(TAG, "GameStateChanged");
EmberDebug.LogResource(LogTags.UIManager, "复用预加载页面");
// 在 catch (Exception ex) 中调用 EmberDebug.LogException(TAG, ex);

EmberDebug.Disable(LogTags.EmberAudio);   // 同时过滤子标签
EmberDebug.Enable(LogTags.AudioManager);  // 父标签仍关闭时子标签仍静默
EmberDebug.GlobalOpen = false;            // Error 和 Exception 仍输出
EmberDebug.ShowLogIcons = false;          // 仅隐藏控制台分类符号
```

| 接口 | 符号 | 正文色 | 用途 |
|---|---|---|---|
| Log / LogInfo | ● | #DDDDDD | 常规诊断 |
| LogInit | ▲ | #A7F57A | 初始化与注册 |
| LogSuccess | ✔ | #50E3A4 | 操作成功 |
| LogFlow | ▶ | #64B5FF | 流程推进 |
| LogState | ⇄ | #56DCE8 | 状态切换 |
| LogEvent | ⚡︎ | #BE95FF | 事件通知 |
| LogData | ◆ | #E6B980 | 数据读写 |
| LogResource | ▣ | #91BFFF | 资源加载与复用 |
| LogCleanup | ▽ | #999999 | 局部释放 |
| LogShutdown | ■ | #FC6BA7 | 框架退出 |
| LogWarning | ⚠︎ | #FFD166 | 警告 |
| LogError | ✖ | #FF6868 | 错误 |
| LogException | ‼ | #FF4545 | 捕获的异常 |

`EmberLogPresets.cs` 集中定义 `LogIcons` 和 `LogColors`。Console 按“符号 [模块标签] 正文”显示，符号和正文同色，标签独立着色，下一行灰色显示调用文件及行号。`Assets/Resources/EmberDebugConfig.asset` 全局设置中的“显示日志符号”（`showLogIcons`）默认开启。可传第三个参数 `UnityEngine.Object context` 定位对象。Warning 受过滤且保留警告级别，Error 和 Exception 使用 Unity Error，后者输出异常类型、消息和原堆栈。

### LogTags

两级标签体系（`Parent.Child`），按模块+组件组织：

| 父标签 | 子标签 |
|--------|--------|
| `EmberBasic` | `BasicCrypto`, `BasicPerformance`, `BasicAppQuit`（Editor 工具用动态标签 `EmberBasic.ToolName`，由 autoCollect 自动收集） |
| `EmberCore` | `CoreEventBus`, `CoreServiceLocator`, `CoreSingleton`, `CoreObjectPool`, `CoreManagerCollector`, `CoreUpdateManager`, `CoreStateMachine`, `CoreGameLauncher`, `CoreQuitCurtain`, `CoreCameraManager`, `CoreEditor` |
| `EmberResource` | `ResourceManager`, `ResourceProvider` |
| `EmberUI` | `UIManager` |
| `EmberScene` | `SceneManager` |
| `EmberAudio` | `AudioManager` |
| `EmberInput` | `InputManager` |
| `Game` | — |

```csharp
string parent = LogTags.GetParent(LogTags.CoreEventBus); // "EmberCore"
var allTags = LogTags.All;  // 所有标签的 HashSet
```

### EmberFileLog

文件日志持久化。后台线程异步将 EmberDebug 日志写入 `.log` 文件。

```csharp
// 生命周期（在 GameLauncher 中调用）
EmberFileLog.Start();    // 启动文件日志（Awake）
EmberFileLog.Stop();     // 停止并刷写（OnDestroy）
bool running = EmberFileLog.IsRunning;

// 上传（事件 / 接口二选一）
EmberFileLog.OnLogFileReady += path => { /* 上传到服务端 */ };

public class MyLogUploader : IEmberLogUploader
{
    public void Upload(string filePath) { /* 实现上传逻辑 */ }
}
```

日志文件输出纯文本格式：`HH:mm:ss.fff [LEVEL] [TAG] message (at path:line)`。
LEVEL 缩写：`I`/`N`/`V`/`C`/`S`/`W`/`E`（对应 Info/Init/Event/Cleanup/Shutdown/Warning/Error）。Success、Flow、State、Data、Resource 沿用 I，Exception 沿用 E。文件中不添加分类符号或颜色，源码位置另起一行。

### IEmberLogUploader

```csharp
public interface IEmberLogUploader
{
    void Upload(string filePath);
}
```

框架不内置上传实现。业务层实现此接口，配合 `EmberFileLog.OnLogFileReady` 事件使用。

### EmberDebugConfigSO（文件日志字段）

| 字段 | 类型 | 默认 | 说明 |
|------|------|------|------|
| `enableFileLog` | `bool` | `true` | 启用文件日志 |
| `logDirectory` | `string` | `""` | 空则自动：Editor=`{项目}/Logs/ember/`，Build=`persistentDataPath/logs/` |
| `maxFileSizeMB` | `int` | `10` | 单文件最大 MB |
| `maxFileCount` | `int` | `5` | 最多保留文件数 |
| `retentionDays` | `int` | `30` | 保留天数 |

---

## 状态机

本节包含游戏流程状态机与通用层级 FSM；两者的用途和命名空间分别见下文。

### EmberFsm — 通用层级状态机（本地未发布）

位置：`Packages/com.ember/Core/Runtime/Fsm/`；命名空间 `Ember.Core.Fsm`，属于 `Ember.Core.Runtime`。
完整协议及可创建 SO 的资产驱动示例见 [通用层级状态机](../../Packages/com.ember/Documentation~/core/hierarchical-fsm.md)。

| API | 用途 |
| --- | --- |
| `EmberFsmStateDefinition<TContext,TState>` | 共享配置 SO 的具体派生基类，强类型 `CreateState()`，`GetTransitions()` 返回行为代码的原始声明句柄 |
| `IEmberFsmState<TContext>` / `EmberFsmState<TContext>` | 独立 C# 状态接口与可选便利基类；Initialize、CanEnter、Enter/Exit、Update/FixedUpdate、Pause/Resume、Dispose |
| `EmberFsmGraph` / `EmberFsmNode` / `EmberFsmTargetBinding` | 图入口、稳定节点 ID、父节点、默认直接子节点及槽到节点绑定 |
| `graph.Inspect(contextType)` | 无角色读取层级和声明并校验；不调用工厂、生命周期或 Guard |
| `new EmberFsm<TContext>(graph, context, historyCapacity, redirectLimit)` | 校验与结构快照；首次 Start 按节点独立创建并初始化对象 |
| `Start()` / `Stop()` / `TryDispose()` / `Dispose()` | 启动、退出保留对象、最终释放；Stop 后可重新 Start，故障或销毁后不可启动 |
| `EmberFsmTransition<TContext,TState>` | 不可变转换描述与请求句柄，包含目标槽、Guard 与显式分支重入模式 |
| `activation.Request(handle)` / `fsm.Request(activation, handle)` | 状态/外部主动请求；必须来自仍有效的本次激活，拒绝伪造、过期及未声明请求 |
| `EmberFsmRequestSite<TContext,TState>` | 声明请求位置ID、阶段、段落、顺序、完整条件、继续策略及预检后的提交动作；声明不触发自动调度 |
| `activation.Attempt(handle, site)` / `fsm.Attempt(activation, handle, site)` | E01统一尝试；多位置转换必须明确site。返回Result、Matched和ShouldStop，宿主在ShouldStop时结束当前业务执行 |
| `activation.AttemptGroup(segment, phase)` | 按声明顺序尝试当前段落，复用单次条件求值和继续策略；协议错误中止本轮派发，异常进入Faulted并清理 |
| `EmberFsmEntryDecision` / `GetRedirectSlots()` | 退出前允许/拒绝/重定向；重定向只允许声明绑定的槽，有循环和次数限制 |
| `Update(dt)` / `FixedUpdate(dt)` / `Pause()` / `Resume()` | 宿主显式驱动，父到子；成功切换中止本次路径派发；时间只在 Update 累计 |
| `GetActivePath()` / `CurrentLeafId` / `GetElapsedTime(id)` | 完整活动路径、叶子与本次激活时间 |
| `Description` / `Diagnostic` / `GetHistory()` / `LastOperation` / `LastFault` | 静态结构、诊断事件、有界历史与故障；关闭诊断不改变状态执行 |
| `EmberFsmObservation.Capture(fsm)` | 按需复制只读实例状态、路径、各层计时和已采集诊断；有分配，不驱动状态或评估 Guard。Editor 通过 EmberFsmObservationSources 显式适配宿主 |
| `EmberFsmObservationOrigin.Capture(sourceGraph, capturedGraph)` | 宿主复制配置时按稳定节点 ID 显式关联两侧 Definition 与冻结结构；拒绝结构/声明不等价。来源关联仅供观察，不改变执行 |
| `EmberFsmObservation.Capture(fsm, origin)` / `MatchesSource(graph, description)` | 保留真实运行描述；同时校验源图身份、源冻结结构及捕获 Definition 身份，支持逐节点配置副本，拒绝错误来源或过期结构 |

同一 SO 可复用于多个节点与宿主，每节点有独立运行对象。所有控制在创建线程执行；
转换事务、Guard 和声明读取期间拒绝嵌套控制。普通转换保留公共祖先，
`ReenterTargetBranch` 显式重进目标分支。父节点可以请求自己的声明。
延迟回调必须捕获 `Enter` 收到的激活凭证，不能到回调时重新获取当前凭证。
历史基线：2026-10-08 源码复核后通过 Unity MCP 独立复跑 `Ember.Core.Fsm.Tests`，EditMode 测试 52/52 通过，
无失败或跳过，耗时约 1.44 秒；Console 错误查询为 0 条（Unity 6000.5.4f1）。
该批验证限于早期内核，不覆盖其后 E01/E02、公共布局或观察契约改动；后续分批结果见 [平台交付记录](platformer-delivery.md)。
详细记录见[使用文档的验证边界](../../Packages/com.ember/Documentation~/core/hierarchical-fsm.md#测试及本次验证边界)。

### EmberStateMachine

位置：`Packages/com.ember/Core/Runtime/State/`；命名空间 `Ember.Core`。服务现有游戏启动与流程状态。

```csharp
var fsm = new EmberStateMachine();

// 注册状态
fsm.Register(new InitState());
fsm.Register(new MainState());
fsm.Register(new GameplayState());
fsm.Register(new SettingsState());

// 场景加载委托
fsm.LoadSceneAsync = (sceneName, onComplete) => {
    EmberSceneManager.Instance.LoadSceneAsync(sceneName, onComplete);
};

// 正式 GameLauncher 中由 SceneCoordinator.Init 自动设置 OnSceneTransitionAsync。
// 自定义宿主使用 EmberSceneTransitionRunner.RunAsync 接线，详见通用转场文档。

// 启动
fsm.Start<InitState>();            // 自动: Init → Main
fsm.TransitionTo<GameplayState>();  // 替换式: Main → Gameplay
fsm.Push<SettingsState>();          // 覆盖式: 暂停当前，打开设置
fsm.Pop();                          // 关闭设置，恢复

// 查询
fsm.Is<GameplayState>();            // 当前是否 Gameplay
var state = fsm.GetState<MainState>();
```

| 方法 | 说明 |
|------|------|
| `Register(state)` | 注册状态 |
| `Unregister<T>()` | 注销（不能删 IsRequired 的状态） |
| `Start<T>(args)` | 启动状态机 |
| `TransitionTo<T>(args, skipSceneLoad)` | 替换式切换 |
| `Push<T>(args)` | 覆盖式（暂停当前） |
| `Pop()` | 恢复上一个 |
| `Current` / `Previous` | 当前/上一个状态 |
| `RequestTransitionTo<T>(args, skipSceneLoad, cancellation)` | 返回请求句柄；等待 Completion 才表示准备、提交、场景及默认 Loading 清理已结束 |
| `RequestPush<T>(args, cancellation)` / `RequestPop(cancellation)` | 可等待的覆盖/恢复请求 |
| `IsTransitioning` / `CancelTransition()` / `StopTransitions()` | 查询在途请求、请求取消、永久封闭入口 |
| `operation.WhenPrepared` / `WhenRunning` / `WhenInteractive` | 请求级准备、运行与完整过渡完成信号；检查结果 Status，复用外层 Loading 时最后一个晚于 Completion（R01.1 已验证） |
| `operation.IsPrepared` / `IsRunning` / `CanInteract` | 准备历史及当前进入有效性；业务仍须验证会话世代和输入仲裁 |
| `request.HoldPresentation()` | 自定义完整过渡拥有者在准备前取得独立凭证；真正退出后 Complete，失败 Fail，Dispose 表示放弃 |

正式异步转场协议、失败结果及自定义 Loading 迁移见[游戏流程转场](../../Packages/com.ember/Documentation~/core/game-transitions.md)。
每台流程机只允许一个在途请求；并发立即返回 Busy。`Start` 仅用于同步启动，不能绕过玩家准备；
`skipSceneLoad` 仍验证目标场景并执行请求级准备。状态变化通过 `EmberBroadcastEvent.GameStateChanged` 广播。

### Ember.Core.Fsm：有限附加条件（E02）

角色/对象层级 FSM 的实现位于 `Packages/com.ember/Core/Runtime/Fsm/`，与上述游戏流程机分开。

| API | 用途与边界 |
| --- | --- |
| `EmberConditionExpression / Node / Parameter` | 原生序列化的有限树：稳定节点 ID、kind、类型化参数、有序子节点；不持久化 CLR 类型、委托或运行宿主 |
| `EmberConditionCatalog<T>.Compile(expression)` | 登记业务只读叶积木并校验/冻结；内置 true、AND、OR、NOT，最多32层、256节点；编译不查询运行上下文 |
| `EmberConditionPlan<T>` | 不可变的条件计划、内容身份和描述；AND/OR按子项顺序短路，可记录事实与未求值原因 |
| `EmberFsmRuleBinding<T> / EmberFsmRulePlan<T>` | 绑定原节点、原声明句柄和原请求位置；构造 FSM 时由可选 `rules:` 参数接入，不改变原请求授权 |
| `EmberFsmAttemptRecord.BaseAllowed / Conditions` | 区分基础许可、附加树结果和短路；显示消费已有记录，不重新求值 |
| `EmberFsmObservation.Rules` | 当前实例捕获的规则描述；不引用可变编辑资产，不以同图身份代替规则内容一致性 |
| `Ember.Core.Editor.EmberConditionEditor.Draw` | Editor-only 序列化树编辑；调用方负责可写权限和 `ApplyModifiedProperties`，保存由显式工作流负责 |

附加条件固定接在原代码许可之后：基础许可一次，成功才求附加树；false为GuardRejected，目标CanEnter仍独立预检。
它不会自动扫描全图、提交输入/能力/效果，也不是动作持续条件。旧调用方不传 `rules` 时保持原行为。
玩家适配与方案独占资产属于 platformer 的 Player 业务层；只开放三个已确认Air入口，UPM不依赖Player或Entity。

### EmberGameState（抽象基类）

| 虚成员 | 说明 |
|--------|------|
| `Name` | 状态名称 |
| `Description` | 状态描述（编辑器展示用） |
| `IsRequired` | 是否必需状态（不可注销） |
| `AllowReEnter` | 是否允许重入 |
| `ScenePath` | 关联的场景路径 |
| `OnEnter(args)` / `OnExit()` | 进入/退出 |
| `OnUpdate()` | 每帧 |
| `OnPause()` / `OnResume()` | 暂停/恢复 |
| `PrepareEnterAsync(request)` | 请求级准备；默认调用既有无参重载，PreparedArgs 交给 OnEnter |
| `AbortPrepareAsync(request)` | 已开始准备但尚未开始提交时释放本请求候选；必须能清理部分准备结果 |
| `GetEdges()` | 当前统一出边声明；运行校验和编辑器共用 |
| `GetTransitions()` / `GetPushTargets()` | 旧兼容声明；新状态优先覆写 GetEdges，不重复声明同一出边 |

### 内置状态

| 状态 | IsRequired | 说明 |
|------|------------|------|
| `InitState` | ✅ | 发现启用 Module → 初始化 Manager → 初始化 Global Module → 完成启动事件与过渡后进入 MainState |
| `MainState` | ✅ | 大厅/主界面。子类 override `OnMainEnter` / `OnMainExit` |
| `GameplayState` | ✅ | 核心玩法。子类 override `OnGameplayEnter/Exit/Update/Pause/Resume` |
| `SettingsState` | ❌ | Push 模式设置界面。`SettingsContext` 枚举区分上下文 |

### TransitionDescriptor

声明状态流转目标（编辑器+运行时校验用）：
```csharp
new TransitionDescriptor(typeof(MainState), "返回大厅", "player clicks back", () => true)
```

| 属性 | 类型 | 说明 |
|------|------|------|
| `TargetState` | `Type` | 目标状态类型 |
| `Label` | `string` | UI 标签 |
| `Condition` | `string` | 条件描述（编辑器展示） |
| `Guard` | `Func<bool>` | 运行时守卫 |

---

## Update 循环

| | |
|---|---|
| **位置** | `Packages/com.ember/Core/Runtime/Update/`, 命名空间 `Ember.Core` |

### 接口

```csharp
public interface IEmberUpdate      { void Update(); }
public interface IEmberLateUpdate  { void LateUpdate(); }
public interface IEmberFixedUpdate { void FixedUpdate(); }
```

实现 Update 接口的实例由 `EmberUpdateManager` 统一驱动。可选 Module 还必须在声明的 Phase 中成功初始化；仅实现接口或访问单例不会激活禁用 Module。

### EmberUpdateManager

纯 C# 类（无 MonoBehaviour），扫描可驱动实例；Module 通过 Collector 的启用/活动状态过滤，普通更新对象按现有规则注册。

```csharp
EmberUpdateManager.Instance.DoUpdate();       // 由 GameLauncher Update 调用
EmberUpdateManager.Instance.DoLateUpdate();   // 由 GameLauncher LateUpdate 调用
EmberUpdateManager.Instance.DoFixedUpdate();  // 由 GameLauncher FixedUpdate 调用
```

---

## Manager 与 Module 组合模型

| | |
|---|---|
| **位置** | `Packages/com.ember/Core/Runtime/Manager/`, 命名空间 `Ember.Core` |

```text
具体游戏 = 框架基础 + 必备 Managers + 按需选装的 Modules
```

| | `IEmberManager` | `IEmberModule` |
|---|---|---|
| 定位 | 框架必要管理器 | 可选业务积木 |
| 启动 | Init 阶段统一 `Init` | Init 内先发现启用实例，再激活 Global；其他模块在对应 Phase 执行 `OnInit` |
| 生命周期 | 跨状态常驻到框架退出 | 随 Phase 激活和退出 |
| 模板关系 | 所有模板共同具备 | 各模板自由添加、移除或禁用 |

Module 可以使用 Manager 提供的输入、资源、相机、UI 等稳定能力。不同项目复用同一套框架和
Managers，只需组合不同 Modules 就能构成不同游戏；Manager 不应反向依赖具体业务 Module。

**分类看职能与可选性，不看启动阶段。** Manager 是不可按玩法裁剪的框架必要基座；Module 是
可拆装业务积木。`[EmberModule(ModulePhase.Global, Enabled = true)]` 的模块在 `InitState` 内
启动并可常驻到退出，仍属于 Module。`Enabled` 决定是否装配，`Phase` 决定何时激活。

### IEmberManager（框架管道）

```csharp
public interface IEmberManager {
    void Init();     // 启动时由 EmberManagerCollector 调用
    void Destroy();  // 退出时逆序调用
}
```

实现此接口并提供公开静态 `Instance` → 在 `InitState` 中自动扫描并初始化；`[EmberInitOrder]`
决定顺序，未标注时使用 Default。Manager 是框架必要组件，不提供 Module 式的 Enabled 开关。

### IEmberModule（业务模块）

```csharp
public interface IEmberModule {
    void OnInit();               // 状态机驱动的初始化
    void OnDestroy();            // 状态机驱动的销毁
    void ResetModuleData();      // 热重启复用
}
```

业务模块必须通过类型元数据声明阶段和启用状态；新增 Module 必须显式填写 `Enabled = true` 或 `Enabled = false`，不得省略并依赖默认值，配套编辑器入口也须服从该开关（见 [项目规则](../../CLAUDE.md)）：

```csharp
[EmberModule(ModulePhase.Gameplay, Enabled = true)]
public sealed class BattleModule : EmberSingleton<BattleModule>, IEmberModule
{
    public void OnInit() { }
    public void OnDestroy() { }
    public void ResetModuleData() { }
}

[EmberModule(ModulePhase.Gameplay, Enabled = false)]
public sealed class OptionalModule : EmberSingleton<OptionalModule>, IEmberModule
{
    public void OnInit() { }
    public void OnDestroy() { }
    public void ResetModuleData() { }
}
```

`EmberModuleCollector` 会先读取 `EmberModuleAttribute`；禁用或缺少特性的类型不会访问
`Instance`。两者**平行不继承**——Collector 只扫 IEmberManager，ModuleCollector 只扫
IEmberModule。`DiscoverModules` 只发现、构造和登记；同一次 `InitState.OnEnter` 随后在 Manager
初始化完成后调用 `InitPhase(Global)`，启动 Global 模块。其他 Phase 等对应状态显式激活。
成功执行 `OnInit` 后才算激活，才会接收 Update。

`Enabled` 是启动扫描时的类型级装配开关，不提供运行时热插拔。当前框架内置驱动 Global 与
Gameplay；`ModulePhase.Main` 或自定义 Phase 需要由对应状态显式调用 `InitPhase` / `DestroyPhase`。

### EmberManagerCollector

```csharp
EmberManagerCollector.Instance.InitializeAll();  // 反射扫描 → 排序 → 依次 Init
EmberManagerCollector.Instance.DestroyAll();     // 逆序 Destroy
int count = EmberManagerCollector.Instance.ManagerCount;
```

### EmberModuleCollector

```csharp
var modules = EmberModuleCollector.Instance;
modules.DiscoverModules();                    // 只装配 Enabled Module，不调用 OnInit
bool enabled = modules.IsModuleEnabled<BattleModule>();
bool found = modules.TryGetModule(out BattleModule battle); // 不扫描、不创建
modules.InitPhase(ModulePhase.Gameplay);      // OnInit，成功后进入活动状态
modules.DestroyPhase(ModulePhase.Gameplay);   // OnDestroy，保留实例供重入
```

退出框架时先 `EmberModuleCollector.DestroyAll()`，再
`EmberManagerCollector.DestroyAll()`，保证上层业务先释放、底层 Manager 后释放。

---

## 启动器

### GameLauncher

| | |
|---|---|
| **位置** | `Packages/com.ember/Core/Runtime/GameLauncher.cs` |
| **基类** | `EmberMonoSingleton<GameLauncher>`（无 DontDestroyOnLoad，由 FrameworkScene 保活） |
| **说明** | 框架集中入口：驱动 Manager 初始化 → 状态机 → Update 循环 |

```csharp
GameLauncher.Instance.Fsm             // EmberStateMachine
GameLauncher.Instance.IsInitialized   // 是否初始化完毕
GameLauncher.Instance.UIRoot          // UI 根节点
GameLauncher.Instance.UICamera        // UI 相机
GameLauncher.Instance.MainCamera      // 主相机

GameLauncher.Instance.Quit();         // 业务唯一退出入口（不要直接调 Application.Quit）

// 子类重写以定制状态机
protected virtual void ConfigureStateMachine(EmberStateMachine fsm) { ... }
```

`Quit()` 的顺序固定为：**退出封屏 → 框架清理（日志落盘 + 逆序销毁）→ 退出应用**。
封屏必须在清理之前，否则「UI 已销毁、只剩 3D 场景」的那一帧会真的显示出来；
系统/窗口关闭等不经过 `Quit()` 的路径由 `OnApplicationQuit` 兜底执行同样的封屏。

### EmberQuitCurtain

| | |
|---|---|
| **位置** | `Packages/com.ember/Core/Runtime/EmberQuitCurtain.cs` |
| **命名空间** | `Ember.Core` |
| **说明** | 退出封屏：3D 主相机转纯黑 + 请求 UI 层盖不透明全屏遮罩。由 `GameLauncher.Quit()` 与 `OnApplicationQuit` 兜底自动调用 |

```csharp
EmberQuitCurtain.Show();                  // 立即封屏（幂等，同帧生效）
EmberQuitCurtain.IsShown;                 // 本次运行是否已封屏
EmberQuitCurtain.BlackoutCamera(camera);  // 额外的 3D 相机自行黑屏
EmberQuitCurtain.CoverRequested += ...;   // 自定义封屏画面（默认由 Ember.UI 盖纯黑遮罩）
```

| 方法 | 说明 | GC |
|------|------|-----|
| `Show()` | 封屏：主相机 `cullingMask=0` + Solid Color 黑，并请求 UI 遮罩 | `[HasGC]` |
| `BlackoutCamera(Camera)` | 单台相机转纯黑输出，null 无操作 | `[NoGC]` |
| `Reset()` | 清空封屏标记（编辑器重进 Play / 测试用），不还原相机 | `[NoGC]` |

UI 侧遮罩（`Packages/com.ember/UI/Runtime/EUIQuitCurtainCover.cs`，框架内部）是
`RenderMode.ScreenSpaceOverlay`、`sortingOrder = 32767` 的纯黑满屏图，
不参与 EUI 页面栈，因此框架销毁页面时不会被销毁。

---

## 资源管理

> 位置: `Packages/com.ember/Resource/Runtime/`, 命名空间 `Ember.Resource`

### EmberResourceManager

```csharp
// 初始化
EmberResourceManager.Instance.Initialize(new ResourcesProvider(), success => { ... });

// 加载（回调版）
EmberResourceManager.Instance.LoadAssetAsync<Sprite>("ui/icon", sprite => { ... });
EmberResourceManager.Instance.LoadSceneAsync("Battle");

// 加载（Handle 版 —— 支持取消和状态追踪）
var handle = EmberResourceManager.Instance.LoadAssetHandle<Sprite>("ui/icon");
handle.Completed += sprite => { image.sprite = sprite; };
handle.Cancel();   // 取消加载
handle.Dispose();  // 释放引用

// 文件加载
var fileHandle = EmberResourceManager.Instance.LoadFileAsync("config/data.json");
fileHandle.Completed += h => { string text = h.GetText(); };
byte[] bytes = EmberResourceManager.Instance.LoadFileSync("config/data.json");

// 卸载
EmberResourceManager.Instance.UnloadAsset("ui/icon");
EmberResourceManager.Instance.UnloadUnusedAssets();

bool ready = EmberResourceManager.Instance.IsInitialized;
float prog = EmberResourceManager.Instance.Progress;
```

### IResourceProvider（接口）

```csharp
public interface IResourceProvider {
    float Progress { get; }
    void Initialize(Action<bool> onComplete);
    void LoadAssetAsync<T>(string path, Action<T> onComplete) where T : Object;
    AsyncOperation LoadSceneAsync(string sceneName, LoadSceneMode mode = LoadSceneMode.Additive);
    void UnloadAsset(string path);
    void UnloadUnusedAssets();
    // Handle API（ember 扩展）
    EmberAssetHandle<T> LoadAssetHandle<T>(string path) where T : Object;
    EmberFileHandle LoadFileAsync(string path);
    byte[] LoadFileSync(string path);
}
```

### ResourcesProvider（默认实现）

默认实现使用同步 `Resources.Load<T>` 后调用回调，因此 `Async` 命名不保证后台或跨帧加载。Addressables/YooAsset Provider 尚未随框架交付，需要业务自行实现。详见 [资源模块](../../Packages/com.ember/Documentation~/resource/README.md)。

### EmberAssetHandle《T》

| | |
|---|---|
| **位置** | `Packages/com.ember/Resource/Runtime/EmberAssetHandle.cs` |
| **说明** | 可追踪的异步加载句柄。支持状态查询（IsDone / Succeeded / Error）、取消（Cancel）和引用释放（Dispose）。Completed 事件在注册前已加载完毕时会立即回调。 |

```csharp
var handle = EmberResourceManager.Instance.LoadAssetHandle<Sprite>("ui/icon");

// 状态查询
bool done = handle.IsDone;
bool ok = handle.Succeeded;
string err = handle.Error;
Sprite sprite = handle.Asset;

// 事件
handle.Completed += sprite => { ... };

// 生命周期
handle.Cancel();
handle.Dispose();
```

| 成员 | 签名 |
|------|------|
| AssetPath | `string AssetPath` |
| IsDone | `bool IsDone` |
| Succeeded | `bool Succeeded` |
| Asset | `T Asset` |
| Error | `string Error` |
| Completed | `event Action<T> Completed` |
| Cancel | `void Cancel()` |
| Dispose | `void Dispose()` |

### EmberAssetHandleSlot《T》

| | |
|---|---|
| **位置** | `Packages/com.ember/Resource/Runtime/EmberAssetHandleSlot.cs` |
| **说明** | 异步加载槽 —— 持有"当前已加载"+"正在加载中"两个状态，自动去重、取消和重入安全。适用于 UI 头像/材质等需要动态切换资源的场景。 |

```csharp
private readonly EmberAssetHandleSlot<Sprite> _slot = new();

// 切换资源：自动取消旧请求、去重、重入安全
_slot.LoadAsync("hero_01", sprite => { image.sprite = sprite; });

// 查询
string cur = _slot.CurrentAssetPath;   // 已加载的
string loading = _slot.LoadingAssetPath; // 正在加载的（null=无）

// 生命周期
_slot.Dispose(); // 取消加载 + 释放当前资源
```

| 成员 | 签名 |
|------|------|
| LoadAsync | `void LoadAsync(string path, Action<T> onLoaded, bool reapplyIfCurrent=true)` |
| CancelLoading | `void CancelLoading()` |
| Dispose | `void Dispose()` |
| CurrentAssetPath | `string CurrentAssetPath` |
| LoadingAssetPath | `string LoadingAssetPath` |
| TargetAssetPath | `string TargetAssetPath` |
| IsLoading | `bool IsLoading` |

### EmberFileHandle

| | |
|---|---|
| **位置** | `Packages/com.ember/Resource/Runtime/EmberFileHandle.cs` |
| **说明** | 文件加载句柄 —— Raw File / Bytes / Text 统一抽象。支持 GetBytes（防御性拷贝）、GetText（UTF-8 懒解析+缓存）、GetFilePath。 |

```csharp
var handle = EmberResourceManager.Instance.LoadFileAsync("config/data.json");
handle.Completed += h => {
    if (h.Succeeded) {
        string text = h.GetText();
        byte[] bytes = h.GetBytes();
        string path = h.GetFilePath();
    }
};
handle.Cancel();
handle.Dispose();
```

| 成员 | 签名 |
|------|------|
| AssetPath | `string AssetPath` |
| IsDone | `bool IsDone` |
| Succeeded | `bool Succeeded` |
| Error | `string Error` |
| Completed | `event Action<EmberFileHandle> Completed` |
| GetBytes | `byte[] GetBytes()` — 防御性拷贝 |
| GetText | `string GetText()` — UTF-8 懒解析，首次后缓存 |
| GetFilePath | `string GetFilePath()` — 磁盘路径（非所有 Provider 支持） |
| Cancel | `void Cancel()` |
| Dispose | `void Dispose()` |

---

## 配置表

### 可选 UI 功能开放（工作区未发布）

`Ember.FeatureGate.EmberFeatureGate` 提供 `Activate / Query / Observe / Deactivate / Dispose`；`EmberConditionSource<TRead>` 与 `EmberObservedConditionDefinition` 把项目只读接口和 UniRx 变化接到现有 `Ember.Core.Fsm` 条件计划。`EmberFeatureTableAdapter.TryBuild` 转换四张标量表；`EmberFeatureGateModuleBase<T>` 为显式可选装配；`EUIFeatureBindingScope` 由父 Logic 持有，提供 `Bind / SetService / Suspend / Resume / Refresh / Dispose`。完整协议与错误/生命周期见随包 [UI 功能开放](../../Packages/com.ember/Documentation~/manual/ui-feature-gate.md)，不默认启用任何项目业务。

> Runtime：`Packages/com.ember/Table/Runtime/`，命名空间 `Ember.Table`；生命周期接线：`Ember.Table.Integration`；导表工具：`Ember.Table.Editor`。

`EmberTableEngine` 是可独立构造和释放的纯实例引擎。项目声明带 `[EmberTable]`、`[EmberTableKey]`、`[EmberTableConstructor]` 的不可变 Row；Editor 从 `.etable.csv/.etable.tsv` 严格校验并生成每表 Binding、项目 Catalog 和 ETBL V1 `.bytes`。Runtime 不读取 CSV、不反射 Row，也不创建静态全局表缓存。

```csharp
var engine = new EmberTableEngine();
EmberTableLoadResult result = engine.Load(catalog, bytesByTableId);
if (result.Succeeded
    && engine.Database.TryGetTable<ItemRow>("items", out var table)
    && table.TryGet("starter_item", out var row))
{
    // 使用不可变 row
}
engine.Dispose();
```

| 类型 | 说明 |
|---|---|
| `EmberTable<T>` | Ordinal 字符串主键、源行顺序枚举、只读查询；非主键查询只通过显式生成的 `EmberTableIndex` |
| `EmberTableDatabase` | 一次批量加载的实例快照；`TryGetTable<TRow>(tableId, out table)` |
| `EmberTableEngine` | Required 全成功才交换 staging 快照；Optional 失败从新快照省略 |
| `IEmberTableBinding` / `IEmberTableCatalog` | 生成代码与 Runtime 间的无反射加载契约；Catalog 不负责资源加载 |
| `EmberTableBinaryReader/Writer` | 小端、严格 UTF-8、bool/nullable 标记与长度边界 |
| `EmberTableModuleBase<TModule>` | Global 业务 Module 的 Resource → Engine 通用生命周期基类 |
| `EmberTableDefinition` | Editor 中声明源、Row、Required、输出路径、长度上限和二级索引 |

Editor 菜单 `Ember/配置表中心` 列出全部 Definition，并展示 Row Schema、严格类型化数据与可复制查询代码；同时提供当前表/全部表导出、全量写入预览、项目 Table 接线、诊断定位和 Runtime Binding 产物浏览。当前表导出只替换已有 Manifest 持有的单表二进制；Schema、路径或表清单变化后必须先执行全量导出。完整格式与接入约束见 [Table 文档](../../Packages/com.ember/Table/Documentation~/table/README.md)。

---

## UI 管理

### 可选通用红点（工作区未发布）

`Ember.RedDot.EmberRedDotHost` 提供 `Activate / InvalidateConfiguration / Query / Observe / Deactivate / Dispose`；`EmberRedDotDefinition` 冻结单父森林与贡献映射，`EmberRedDotSource` / `EmberRedDotManualSource` 分离当前读取与变化流。`EmberRedDotState.TotalCount` 为原始真实数量，`IEmberRedDotAggregationPolicy` 只改本节点Signal，`IEmberRedDotPresentationPolicy` / `IEmberRedDotPresenter` 决定显示。可选 `EmberRedDotModuleBase<T>` 负责服务所有权；`EUIRedDotBindingScope` 提供 `Bind / Unbind / SetService / Resume / Suspend / Refresh / Dispose`，由父Logic持有。独立 `EmberFeatureRedDotSource` 可在聚合前抑制关闭功能贡献。完整API、生命周期、默认形态及旧 `RedDotModule` 迁移见[通用红点](../../Packages/com.ember/Documentation~/manual/ui-red-dot.md)。

> 位置: `Packages/com.ember/UI/Runtime/`，命名空间 `Ember.UI`
> v0.10.0 已完成页面类型、层级、遮罩、过渡、SafeArea 与代码生成收口。完整开发约定见 [UI开发参考.md](../user/UI开发参考.md)。

### EUIManager

业务代码统一引用 `GamePages` 中的 `EUIPageDef`，不要手写预制体路径。

```csharp
// 页面路由
EUIManager.Instance.ShowMainPage(GamePages.EUIMainPage);
EUIManager.Instance.ShowPopup(GamePages.EUISettingPage, args);
EUIManager.Instance.ShowTopMost(GamePages.EUILoadingPage);
EUIManager.Instance.ShowSubPage(GamePages.SomeTab, parentPage, args);
EUIManager.Instance.ShowOverlay(GamePages.SceneUIHost);
EUIManager.Instance.ShowFreePage(GamePages.GMPage);

// 背景与预加载
EUIManager.Instance.SetBackground(GamePages.EUIBackgroundPage);
await EUIManager.Instance.SetBackgroundAsync(GamePages.EUIBackgroundPage);
EUIManager.Instance.ClearBackground();
EUIManager.Instance.PreloadPage(GamePages.EUISettingPage);

// 关闭
EUIManager.Instance.ClosePage(page, returnValue);
EUIManager.Instance.CloseTopPopup();
EUIManager.Instance.CloseAllPopups();
EUIManager.Instance.ClosePageByDef(GamePages.EUIMainPage); // 当前按定义查找 MainPage / TopMost

// 仅隐藏/恢复视图，页面实例与逻辑仍保留
EUIManager.Instance.HidePageViewOnly(GamePages.EUIMainPage);
EUIManager.Instance.ShowPageViewOnly(GamePages.EUIMainPage);

object result = EUIManager.Instance.GetReturnValue(page);
```

主要签名：

```csharp
void ShowMainPage(EUIPageDef pageDef, object args = null, Action<EUIPage> onComplete = null, Func<bool> isCurrent = null);
void ShowPopup(EUIPageDef pageDef, object args = null, Action<EUIPage> onComplete = null);
void ShowTopMost(EUIPageDef pageDef, object args = null, Action<EUIPage> onComplete = null);
void ShowOverlay(EUIPageDef pageDef, object args = null, Action<EUIPage> onComplete = null);
void ShowFreePage(EUIPageDef pageDef, object args = null, Action<EUIPage> onComplete = null);
void ShowSubPage(EUIPageDef pageDef, EUIPage parentPage, object args = null, Action<EUIPage> onComplete = null);
void PreloadPage(EUIPageDef pageDef, object args = null, Action<EUIPage> onComplete = null);
void ClosePage(EUIPage page, object returnValue = null);
```

- `ShowMainPage` 压入 MainPage 栈并暂停旧页。跨状态的替换式切换应由旧状态在退出钩子中 `ClosePageByDef`，不要依赖新页自动销毁旧页。
- `isCurrent` 可绑定会话代数/释放状态；入队处理及异步加载返回时检查，失效请求不入栈、不调用完成回调，已加载资源交还 Provider。已经打开的页面仍由宿主关闭。
- Popup 遮罩默认点击后执行 `EUIManager.ClosePage`。如果弹窗本身由状态机 `Push/Pop` 管理，应关闭 `clickMaskToClose`，再由按钮执行状态机 `Pop`，避免只关页面而未退出状态。
- `FullScreenPopup` 沿用 Popup 栈和遮罩，并在打开时隐藏下层；普通 Popup 保留下层渲染，由遮罩拦截交互。
- 全局遮罩兜底色可通过 `EUIManager.PopupMaskColor` 设置；默认 Loading 定义可通过 `EUIManager.DefaultLoadingPageDef` 设置。
- 毛玻璃遮罩（`EUIMaskEffect.Blur`）在弹窗打开时从透明占位淡入、关闭时随退出过渡淡出，时长取 `EUIManager.PopupMaskFadeDuration`（默认 0.18 秒）与页面进入/退出过渡时长的较大者；置 0 即恢复即时显隐。仅对真正播动画的页面生效（预设渐入需时长 > 0，Animator/Custom/方块过渡按自身动画），无动画页面遮罩与面板同帧硬切；淡变跟随 `Time.timeScale`，GM 慢放可观察。遮罩刷新与重新显示保留当前不透明度。
- 遮罩淡变分两条独立通道：透明度走遮罩自身的 `CanvasGroup`（玻璃面 tint 与 shader 混合比例保持恒定，不会出现「模糊拖到后半段才突然出现」），模糊强度走可选接口 `IEUIBackdropBlurControl`（`BlurScale` 0~1，随淡变从 0 拉起并逐帧重抓屏）。未实现该接口的自定义 provider 只做透明度渐变，不影响可用性。

### EUIPageDef / PageType / UILayer

```csharp
public EUIPageDef(
    string prefabPath,
    UILayer layer,
    PageType pageType = PageType.MainPage,
    int? overlaySortingOrder = null,
    int? freePageSortingOrder = null,
    bool isFullScreen = false); // 仅兼容旧注册；新代码使用 FullScreenPopup

public enum UILayer
{
    Background = 0,
    Normal = 1000,
    Popup = 2000,
    TopMost = 25000,
}

public enum PageType
{
    Background = 0,
    MainPage = 1,
    Popup = 2,
    TopMost = 3,
    SubPage = 4,
    Overlay = 5,
    FreePage = 6,
    FullScreenPopup = 7,
}
```

`PageType` 决定入栈和生命周期行为，`UILayer` 决定渲染层级；两者彼此独立。`SubPage` 必须使用带父页面的 `ShowSubPage`。`Overlay` 应指定 `overlaySortingOrder`，`FreePage` 应指定 `freePageSortingOrder`（GM 示例为 30000）。

---

## SceneUI

> 位置：`Packages/com.ember/SceneUI/Runtime/`；命名空间：`Ember.SceneUI`、`Ember.SceneUI.Integration`

SceneUI 的业务 View 统一使用 EUI Item：Prefab 根节点配置 `EUIBindingRole.Item`，不挂 SceneUI 专用 Behaviour，也不拥有独立 Canvas。`PrefabSceneUIViewHost` 实例化 Item 后通过 `EUIItemFactory` 创建逻辑，并包装为纯 C# `EUIItemSceneUIView`。Binder 可使用 `GetLogic<TLogic>()` 获取生成的强类型逻辑。

### EmberSceneUIEngine

普通的、可释放的 SceneUI 运行引擎。它不是 `IEmberManager`，没有静态 `Instance`，由业务 `SceneUIModule` 在对应 Phase 内持有。

```csharp
var engine = new EmberSceneUIEngine();
SceneUIContextHandle context = engine.RegisterContext(descriptor);
SceneUIHandle entry = engine.Register(request);

engine.MarkSpatialDirty(entry);
engine.MarkContentDirty(entry);
engine.SetBusinessVisible(entry, visible);
engine.Unregister(entry);
engine.UnregisterContext(context);
engine.Dispose();
```

主要 API：

```csharp
SceneUIContextHandle RegisterContext(in SceneUIContextDescriptor descriptor);
SceneUIHandle Register(in SceneUIRequest request);
bool TryRegisterBatch(SceneUIRequest[] requests, SceneUIHandle[] results, int count);
bool Unregister(SceneUIHandle handle);
bool UnregisterContext(SceneUIContextHandle handle);
bool MarkSpatialDirty(SceneUIHandle handle);
bool MarkContentDirty(SceneUIHandle handle);
bool SetBusinessVisible(SceneUIHandle handle, bool visible);
bool SetContextVisible(SceneUIContextHandle handle, bool visible);
bool FlushContext(SceneUIContextHandle handle);
SceneUIDiagnostics Diagnostics { get; }
bool IsDisposed { get; }
void Dispose();
```

### EmberSceneUIModuleBase / SceneUIModule

框架提供抽象基类，项目实现具体模块：

```csharp
[EmberModule(ModulePhase.Gameplay, Enabled = true)]
public sealed class SceneUIModule : EmberSceneUIModuleBase<SceneUIModule>
{
    protected override void RegisterSceneUIChannels()
    {
        HostedSceneUIContextOptions options = HostedSceneUIContextOptions.Default;
        RegisterCinemachineChannel(
            WorldChannel,
            GamePages.SceneUIHost,
            sceneCamera,
            viewCatalog,
            options);
    }
}
```

模块级 API：

```csharp
SceneUIChannelState GetChannelState(SceneUIChannelKey channelKey);
bool TryRegisterSceneUI(SceneUIChannelKey channelKey,
    in SceneUIModuleRequest request, out SceneUIModuleHandle handle);
bool UnregisterSceneUI(SceneUIModuleHandle handle);
bool IsSceneUIValid(SceneUIModuleHandle handle);
bool MarkSceneUIPositionDirty(SceneUIModuleHandle handle);
bool RefreshSceneUIPosition(SceneUIModuleHandle handle,
    Vector3 worldOffset, Vector2 uiOffset);
bool MarkSceneUIContentDirty(SceneUIModuleHandle handle);
bool SetSceneUIVisible(SceneUIModuleHandle handle, bool visible);
bool SetChannelVisible(SceneUIChannelKey channelKey, bool visible);
bool NotifyCameraUpdated(SceneUIChannelKey channelKey);
bool UnregisterChannel(SceneUIChannelKey channelKey);
event Action<SceneUIChannelKey> ChannelReady;
event Action<SceneUIChannelKey, string> ChannelUnavailable;
```

每个 Channel 绑定一个 Overlay/FreePage 宿主页、一个 `SceneUIPageHost.BubbleRoot`、一个 SceneCamera 和一个 View Catalog。Channel Loading 时注册会返回 `false`；框架不保存待处理业务请求。

通用模块生成工具只生成默认关闭的 `Assets/Game/Module/SceneUI/SceneUIModule.cs` 骨架；业务需
自行配置宿主页、BubbleRoot、气泡 Prefab、Catalog 及最终枚举值。`source3d-2p5d v0.2.3` 是已完成
配置并显式启用的完整示例，相关页面、气泡、Catalog、静态/动态场景目标均随该业务模板交付，
不进入 SceneUI Package 或 `base`。

完整说明见 [SceneUI 模块设计](scene-ui-module-design.md) 和包内 `Documentation~/scene-ui/README.md`。

---

## 场景管理

> 位置: `Packages/com.ember/Scene/Runtime/`, 命名空间 `Ember.Scene`

### EmberSceneManager

```csharp
var mgr = EmberSceneManager.Instance;

// 叠加加载
mgr.LoadSceneAsync("Battle", () => EmberDebug.Log(LogTags.Game, "done"));

// 切换
mgr.TransitionTo("BattleScene", "MainMenu");

// 激活前回调
mgr.OnBeforeActivate += (scene, activate) => { ...; activate(); };

// 查询
bool loading = mgr.IsLoading;
float prog = mgr.Progress;
string current = mgr.CurrentScene;
```

---

## 音频管理

> 位置: `Packages/com.ember/Audio/Runtime/`, 命名空间 `Ember.Audio`

### EmberAudioManager

```csharp
var audio = EmberAudioManager.Instance;
audio.Init(mixer);                    // 传 AudioMixer
audio.PlayBGM(bgmClip, loop: true);
audio.StopBGM();
audio.PlaySFX(sfxClip);
var ownedSfx = audio.PlayOwnedSFX(sfxClip); // 调用方持有并 Dispose，停止且释放本次 AudioSource
ownedSfx.SetPaused(true);
ownedSfx.Dispose();
var voice = audio.PlayOwnedVoice(voiceClip, volume: 0.8f); // 独立于 SFX 音量；调用方保持单路所有权
voice.Completed += OnVoiceFinished; // 只通知自然完成一次
voice.Tick();                      // 拥有者逐帧更新完成检查
voice.SetVolume(0.5f);
voice.SetPaused(true);
voice.Dispose();                   // 主动停止，不触发 Completed
audio.SetBGMPaused(true); // 仅当前 BGM；不改变全局音量
audio.SetBGMVolume(0.8f);
audio.SetSFXVolume(1.0f);
```

---

## 输入管理

> 位置: `Packages/com.ember/Input/Runtime/`, 命名空间 `Ember.Input`

### EmberInputManager

```csharp
var input = EmberInputManager.Instance;
input.Init(inputActionAsset, defaultMap: "Player");
input.SwitchMap("UI");                  // 切换到 UI 模式

var move = input.GetAxis("Move");
bool jump = input.IsPressed("Jump");
var action = input.GetAction("Attack");
var playerMove = input.GetAction("Player", "Move");

// 未来接入玩家按键重绑定
input.SetRebindingService(myRebindingService);
```

`EmberInputManager` 继承 `EmberSingleton` 并实现 `IEmberManager`，会在 Manager Init 阶段被反射发现。
它是 `base` 与其他模板都需要的框架 Manager，由公共 Package 提供；模板不需要在 `Assets` 中复制
它的实现。`PlayerControlModule` 等输入消费端属于可选业务 Module，不要求 `base` 包含。
无参 `IEmberManager.Init` 只检查 InputHost；完整初始化仍需业务传入 InputActionAsset。
当前只提供 `IEmberInputRebindingService`、Binding Target、请求和结果等扩展契约，不包含默认重绑定实现。
Manager 只提供输入，不负责把玩家输入转换成场景操作；具体消费端由业务模块实现。

---

## 相机管理

> 位置: `Packages/com.ember/Camera/Runtime/`, 命名空间 `Ember.Camera`

### EmberCameraManager

```csharp
var cam = EmberCameraManager.Instance;

// 注册虚拟相机
cam.Register("follow", followVcam);
cam.Switch("follow");                         // 切换
cam.Switch("overview", force: true);          // 强制切换

// 覆盖模式（对话、特写等临时切换）
cam.PushOverride("closeup", localCamera);     // 压入覆盖
cam.PopOverride("follow");                    // 弹出恢复

// 锁定（防止其他系统切换相机）
cam.Lock();
cam.Unlock();

// 查询
bool locked = cam.IsLocked;
int stack = cam.OverrideStackCount;
var active = cam.ActiveCamera;
```

场景中的 `EmberCameraRegistration` 负责随 CinemachineCamera 的生命周期自动注册/注销，
并可配置 Awake 后立即激活。它公开只读 `CameraKey` 以及幂等的 `RegisterCamera()` /
`UnregisterCamera()`；Awake 激活默认遵守 Lock/Override，只有启用 Force Activation 才执行强制切换。
玩法模块可以使用 `MainCamera` 做射线换算，但不代管相机注册。

platformer模板的 `Game.PlayerCamera.PlayerCameraParticipant` 是独立场景适配（`Game.PlayerCamera.Runtime`），
在 `GameSceneScope` 中先于玩家参与者准备/启动，校验已有Camera、Follow、注册器、Brain与通道。
白盒注册器关闭 Awake 激活；适配器在 `PlayerModule.SessionCommitted` 后将玩家根绑定为Follow/LookAt，
重置历史构图后通过现有Manager切换。普通移动仍由Cinemachine更新。原位恢复同样发出成功通知，
失败候选不发出；`SessionReleased` 清除目标并通过注册器注销。通知订阅异常仅报告，不回滚已交接的玩家资源。
Player运行程序集不依赖Camera/Cinemachine；正式场景未配置适配时保持原行为。不要直接操作Camera Transform代替接线。

---

## Editor 工具（Editor-only）

### 模板 AI Skill

项目中心 `Ember.Core.Editor.EmberProjectSetup` 新增：

| API | 用途 |
|---|---|
| `PreviewSelectedTemplateSkills(templateId)` | 包内模板分发的只读差异预览，不启用技能 |
| `PreviewCurrentTemplateSkills()` | 根据正式编辑/部署记录生成当前模板预览；消费端校验固定版本/hash |
| `SyncCurrentTemplateSkills(preview, allowBackup)` | 显式应用当前模板预览；复核身份与文件变化，使用原文件事务 |
| `GetTemplateSkillExecutionBlockReason(skillId)` | 执行前校验归属、身份模式、版本/hash 与安装指纹；非空时停止 |

`Ember.UPMManager.Editor.EmberAISkillInstaller` 提供 `PreviewTemplateSkills`、`ValidateTemplateBinding`、
`BindTemplateIdentityRecord`、`ValidateTemplatePreview`、`PrepareTemplateSkills`、`ValidateTemplateSkillSource` 和
`HasTemplateSkillOwnership`，供 Core 生命周期编排使用。`PrepareTemplateSkills` 只准备目标/备份，必须加入正式模板事务；
不应把它当成绕过正式部署的独立安装入口。Core.Editor → UPMManager.Editor 单向引用，UPM 仍无 Core/Odin 引用。

框架级 Skill 由包内生成 bundle 首次自动安装，后续继续独立更新。模板自有与继承 Skill 的目录、schema、最低版本和发布边界见
[框架与模板 AI Skill](../../Packages/com.ember/Documentation~/maintenance/template-ai-skills.md)。

### 模板升级诊断、基线与回执（0.32.0 起）

`Ember.Core.Editor.EmberProjectSetup` 的只读诊断入口（不改任何文件，差异带期望/实际 hash、`hashVersion` 和首个可定位差异）：

| API | 用途 |
|---|---|
| `DiagnoseTemplateBaseline(templateId)` | 诊断已部署基线：差异列表、是否可修复、修复类型、清单状态 |
| `DiagnoseTemplateSource(templateId)` | 诊断包内模板原稿；原稿只读，只给结论与下一步 |
| `ExportTemplatePatchReport(plan, choices)` | 把补丁计划与用户选择导出为只读 JSON 报告 |

显式写入口（都需要正式授权，写盘前后各自复核 hash）：

| API | 用途 |
|---|---|
| `RepairTemplateDeploymentBaseline(templateId)` | 仅在能证明「只差行尾」时修复基线，写备份与 `baseline-repair.json` 回执 |
| `TranscribeTemplateDeploymentBaseline(templateId)` | legacy 基线转写清单：只写 `baseline.json` 与 `.gitattributes`，Assets 指纹不变 |
| `InspectTemplateSealStructure(templateId, field)` | 只读预检「若按此字段封存会不会被 EMB-2113 阻断」 |

诊断码 EMB-2101~2113 定义在 `Ember.Core.Editor.EmberTemplateDiagnosticCodes`，稳定可被脚本/Skill 匹配；清单模型是 public 的
`EmberTemplateBaselineManifest`，捕获/校验/读写实现 `EmberTemplateBaseline` 与回执 `EmberTemplateUpgradeReceipts` 留在包内
internal（`baseline.json` 是可重建缓存，`seal-manifest.json` 复用同一模型），回执落在 `.utmp/ember-upgrade/<时间戳>/`。字段与规则见
`docs/dev/release-0.32.0.md` 与 [模板升级系统](template-upgrade-system.md)。

### EUI 自动重新生成（0.13.0 起）

`Ember.UIExtension.Editor.EUIBindingCodeGenUtility.TryRegenerateCode(EUIBinding binding, out string error)`
接收已保存项目 Prefab 资源上的绑定，复用统一生成器并保留用户代码及模式/路径保护。无弹窗、不创建 Prefab、不主动 Refresh；成功只代表生成完成，调用方批处理结束后统一刷新。技能安装与兼容要求见 [AI Skill 独立更新](../../Packages/com.ember/Documentation~/maintenance/ai-skills.md)。

> 这些只在 `#if UNITY_EDITOR` 下编译，运行时不可用。

### FileEncodingUtility

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Editor/FileEncodingUtility.cs` |
| **说明** | UTF-8 BOM 检测和转换。外部导入的脚本可能是 ANSI/GBK 编码导致中文乱码，用这个工具检测和批量转换。 |

```csharp
bool hasBom = FileEncodingUtility.HasBOM("path/to/script.cs");
FileEncodingUtility.ConvertToUTF8BOM("path/to/script.cs");
```

### DisplayFirstElementInHeaderDrawer

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Editor/DisplayFirstElementInHeaderDrawer.cs` |
| **说明** | `[DisplayFirstElementInHeader]` 的 PropertyDrawer。 |

### ProjectLocalPrefs

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Editor/Utils/ProjectLocalPrefs.cs` |
| **命名空间** | `Ember.Basic.Editor` |
| **说明** | Editor-only 的 JSON 文件持久化 key-value 存储。数据保存在 `{ProjectRoot}/Library/EmberLocalPrefs/prefs.json`，不污染 Assets 目录。支持数据迁移回调。 |

```csharp
// 读写
ProjectLocalPrefs.SetString("LastExportPath", "Assets/Game/");
var path = ProjectLocalPrefs.GetString("LastExportPath", "Assets/");

// 从旧 key 迁移数据
var val = ProjectLocalPrefs.GetString("NewKey", "", () => EditorPrefs.GetString("OldKey"));

// 其他类型
ProjectLocalPrefs.SetInt("TabIndex", 2);
int idx = ProjectLocalPrefs.GetInt("TabIndex", 0);

ProjectLocalPrefs.SetFloat("Scale", 1.5f);
ProjectLocalPrefs.SetBool("ShowAdvanced", true);

// 删除
ProjectLocalPrefs.DeleteKey("TabIndex");
ProjectLocalPrefs.DeleteAll();
```

| 方法 | 说明 |
|------|------|
| `GetString(key, default, migrateProvider?)` | 读取字符串，支持迁移回调 |
| `SetString(key, value)` | 写入字符串 |
| `GetInt(key, default, migrateProvider?)` / `SetInt(key, value)` | 读写整数 |
| `GetFloat(key, default, migrateProvider?)` / `SetFloat(key, value)` | 读写浮点数（Round-trip 格式） |
| `GetBool(key, default, migrateProvider?)` / `SetBool(key, value)` | 读写布尔值 |
| `DeleteKey(key)` | 删除指定 key |
| `DeleteAll()` | 清空所有存储 |

> 与 `EditorPrefs` 的区别：EditorPrefs 存 Windows 注册表（换机器丢失），ProjectLocalPrefs 存项目 `Library/` 下（本仓库忽略该目录；用于项目本地偏好，不作为共享配置）。

---

## 其他接口

### IUpdater / IDelayDisposable

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Resource/IUpdater.cs` |
| **命名空间** | `Ember.Basic` |

```csharp
public interface IUpdater {
    bool Update();             // 每帧调用，返回 true 表示已失效
    bool PreOrPostAsyncList { get; } // 在异步加载列表之前还是之后
    int Priority { get; }           // 优先级（越小越高）
}

public interface IDelayDisposable : IDisposable {
    bool NotYet();  // true = 还不能释放，等
}
```

### ApplicationQuitUtil

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Utils/ApplicationQuitUtil.cs` |
| **命名空间** | `Ember.Basic` |
| **说明** | 应用退出工具。Android 上先通过 `android.os.Process.killProcess` 杀进程，失败时回退到 `Application.Quit()`。业务应调用 `GameLauncher.Quit()`，由它先封屏并清理框架 |

```csharp
ApplicationQuitUtil.Quit(); // 替代 Application.Quit()
ApplicationQuitUtil.DescribeBranch(); // 本次退出实际走的分支名（退出前日志用）
```

### UrlUtils

| | |
|---|---|
| **位置** | `Packages/com.ember/Basic/Runtime/Utils/UrlUtils.cs` |
| **命名空间** | `Ember.Basic` |
| **说明** | URL 编解码、路径提取、URL 拼接工具。编码基于 `Uri.EscapeDataString`，符合 RFC 3986。 |

```csharp
var encoded = UrlUtils.UrlEncode("hello world");       // "hello%20world"
var decoded = UrlUtils.UrlDecode("hello%20world");     // "hello world"
var name    = UrlUtils.GetFileName("path/to/file.png"); // "file"
var url     = UrlUtils.CombineUrl("http://host", "api"); // "http://host/api"
url         = UrlUtils.EnsureTrailingSlash("http://h");  // "http://h/"
url         = UrlUtils.AppendRandomVersion("http://h/api"); // "http://h/api?v=0.314159"
var rel     = UrlUtils.GetRelativePath("C:/a/b/c.txt", "C:/a/"); // "b/c.txt"
```

| 方法 | 说明 | GC |
|------|------|-----|
| `UrlEncode(string)` / `UrlDecode(string)` | percent-encoding / decoding | `[HasGC]` |
| `GetFileName(string url)` | 从 URL 提取文件名（不含扩展名） | `[HasGC]` |
| `GetRelativePath(string file, string folder)` | 计算相对路径 | `[HasGC]` |
| `EnsureTrailingSlash(string)` | 确保以 "/" 结尾 | `[HasGC]` |
| `CombineUrl(string base, string relative)` | 安全拼接两个 URL 片段 | `[HasGC]` |
| `AppendRandomVersion(string)` | 追加随机参数破坏缓存 | `[HasGC]` |

### EmberSceneField

| | |
|---|---|
| **位置** | `Packages/com.ember/Core/Runtime/EmberSceneField.cs` |
| **说明** | 可拖拽的场景引用。在 Inspector 中拖 .unity 文件替代手写字符串。隐式转换 string。 |

编辑器工具可通过 `EditorScenePath` 取得已绑定 SceneAsset 的真实路径（仅 `UNITY_EDITOR` 可用）；
该属性不依赖未序列化的场景名缓存，也不要求先在 Inspector 中选中配置 SO。

```csharp
[SerializeField] private EmberSceneField _battleScene;
// Inspector 中拖拽场景文件
string path = _battleScene;  // 隐式转换
```

### 异步业务操作复用 Loading（2026-09-18）

`EUIManager.RunWithLoadingAsync(EUIPageDef loadingPageDef, object args, Func<UniTask> operation, CancellationToken cancellationToken = default)` 在 Loading 进入动画结束、跨过 EndOfFrame 渲染屏障及下一帧后执行 operation；operation 应等待目标内容真正就绪，不能只派发状态切换后立即返回。成功后留出渲染帧并播放退出动画，失败也在 finally 中关闭遮挡。并发 Loading 所有者会被拒绝。使用方传入生命周期取消令牌并负责业务事务取消；页面在 OnOpen 根据 args 设置显示模式。操作持有的遮挡会被跨场景流程复用，SceneCoordinator 负责候选场景加载、请求级准备、状态进入和旧场景卸载。没有操作持有者时，默认 Loading 使用同一套可等待遮挡流程；取消不会中断遮挡的关闭清理。嵌套转场应等待请求 Completion 并检查结果；转场不自动取消外层自定义业务操作。

### 可显式控制的 Loading 会话（工作区新增，尚未发布）

`BeginCurtain(pageDef, args, options, cancellationToken)` 返回 `EUICurtainSession`；`CoverAsync` 是等待 `Covered` 后返回的便利入口。独立于场景，Covered 后保持，业务显式 `RevealAsync`，重复揭幕共享结果。`SetPaused` 控制受控方块时钟，内部 timeScale=0 不影响默认非缩放播放；Dispose/Cancel 只释放本句柄。`EUICurtainOptions` 支持分别进入/退出时长、可选缩放时间、初始暂停、在 Init 前跳过假进度以及跳过 Custom 动画槽。

场景适配在 `EUIManager.SceneLoading.cs` 中登记展示凭证；通用会话不认识场景阶段。复用外部会话时内层 Completion 不等外层揭幕，WhenInteractive 等实际拥有者成功结束。生命周期、失败策略、素材覆盖约束和 Windward 示例见 [Loading 会话契约](../../Packages/com.ember/Documentation~/ui/loading-sessions.md)。

## 通用多语言（0.15.0）

`Ember.UIExtension.EmberLocalization` 在场景加载前装配 `Resources/Config/Localization` 下的 `EmberLocalizationTable`。`SetLanguage(string language)` 保存偏好并广播语言变化；`Reload()` 重读产物，并保留业务注入的解析器；`RestoreDefault()` 显式恢复通用解析器。`Language` 为当前偏好，`Default` 返回 `ITextLocalizer`。`SetPreview(string language)` 仅改变内存预览语言，`ResetCache()` 使下次读取回到持久化偏好。

Editor 通过 `EmberLocalizationSource` 注册源表、语言列、源语言与输出资产；跨表 Key 必须唯一。源表草稿使用 `EmberTableSourceDocument`，保存检查外部变化并在烘焙失败时回退。详细使用与翻译复核见 [多语言中心](../../Packages/com.ember/Documentation~/manual/localization-center.md)。

## 字体皮肤（0.17.0 起）

`Ember.UIExtension.EmberFontSkins.SetSkin(int skinId)` 切换全局皮肤；`Catalog` 优先读取项目配置，
不存在时使用框架共享预设。`Reload()` 恢复配置中的默认皮肤。切换不写玩家存档。
`TMPEx.SetFontForSkin(int skinId, int slotId)` 设置该文本在指定皮肤下的独立字体选择；
`SetFontSkin(0, defaultSlotId)` 跟随全局，`SetFontSkin(-1, defaultSlotId)` 固定当前 Font Asset。
`ApplyFontSkin()` 只更新字体和匹配材质，不修改 Key 或布局；缺失映射保留原字体并返回 false。

编辑器入口 `Ember/UI 工具/字体皮肤` 管理配置、生成项目枚举和切换默认皮肤，
`EmberFontSkinMigration.ConvertPrefabs` 迁移项目 UI 并由 EUI 中心重新生成绑定。
详见 [字体皮肤](../../Packages/com.ember/Documentation~/manual/font-skins.md)。


## Unity 工程外源表（0.21.0）

Editor 公共入口 `Ember.Table.Editor.EmberTableSourceFiles` 读取共享
`ProjectSettings/EmberTableSources.json`（allowedRoots/defaultRoot/bindings）。
`EmberTableDefinition.SourcePath` 与 `EmberLocalizationSource.SourcePath` 替代从 TextAsset 获取源路径；
`ReadBytes/ReadText/WriteBytes` 复用目录边界，`PathForTable` 用于模板初始化。
编辑使用 `EmberTableSourceDocument.Load/Save`，保留原始字节冲突检测、草稿及烘焙失败恢复。
旧 Source 字段保留；共享映射/外部绑定生效时缺失不回退旧文件。
配置、迁移与 API 示例见 [外部源表](../../Packages/com.ember/Table/Documentation~/table/external-sources.md)，
实际验证边界见 [本次交付记录](external-table-sources-delivery.md)。


### 项目自有 Skill 与正式试玩补强（0.25.1）

`EmberAISkillInstaller.ProjectSourceDirectory` 为 `ProjectSettings/EmberProjectSkills`，schema v3 清单声明 projectId、Skill version、精确模板 ID 和兼容范围；安装记录使用 schema v4，所有权为 project。项目中心既有 `PreviewCurrentTemplateSkills/SyncCurrentTemplateSkills` 与 `GetTemplateSkillExecutionBlockReason` 同时覆盖项目来源；配置、发现副本和记录复用既有模板事务。格式、备份、失效收回及降级边界见[项目 Skill](../../Packages/com.ember/Documentation~/manual/project-ai-skills.md)。

`EmberLevelTrialSession.Stop(string requestId)`、`Retry(string requestId)` 与 `ReportFailure(string requestId, string message)` 拒绝旧请求影响当前会话；原无参数 Stop 和单参数 ReportFailure 保留兼容，适用于显式当前会话操作。异步适配器回调应携带启动时冻结的 requestId。重试额外拒绝关卡发现结果换绑配置/适配器；同步 StopTrial 异常取消重试、记录诊断并允许编辑现场恢复。框架不负责产品能力初态或项目临时存储清理。验证范围见[实施记录](../../Packages/com.ember/Documentation~/manual/level-authoring-boundary-plan.md#9-框架侧实施记录2026-10-30)。

## UI 运行时 companion（工作区新增）

### 视口背景（工作区新增，待独立验收/效果确认与发布）

`EUIManager.SetViewportProjectDefault(profile/settings)` 显式启用项目默认；`SetViewportContext(profile/settings)` 返回 latest-wins 句柄，旧释放不撤销新模式。`ShowWithViewport(def, settings, args, onComplete, isCurrent, parentPage)` 保持旧 object args 语义并携带本次字段快照。`EUIViewportSettings.Scene/Opaque/Resolve` 区分 Inherit 与显式 Transparent，按本次→页面→当前上下文→项目默认逐字段解析；RequireOpaque 单独保证 alpha1 完整底板。Controller 为 Manager 持有的普通实例，不是新 Manager。

`EUIViewportSurface` 是正式组件槽位，页面 `Ownership=TakeOver` 才接管完整输出；普通Popup/GM默认继承。`IEmberViewportGeometryProvider` / `EUIViewportGeometry` 保留 F/S/A/D/C，EUISafeArea opt-in 实现并继续承担唯一布局驱动；模拟注入 `SetViewportSafeAreaOverride(Rect?)` 只影响实例，null 恢复物理 Screen.safeArea。`EUIViewportEditorUtility.Apply/Migrate` 在显式 Assets 路径通过 Prefab Contents 迁移，保存后中心重新生成；CreationRequest.Viewport 与 Snapshot.Viewport 未提供时保留既有配置。完整用法、库槽位、借入资源、异步释放、玻璃回退及模板边界见 [视口背景](../../Packages/com.ember/Documentation~/ui/viewport-background.md)。

`EUIBufferedProgressBar` 提供 SetNormalized、SetValue(current, maximum)、ConfigureTargets、SyncImmediate、Clear、RefreshText；独立 SlowBufferEnabled 与 WhiteMode（Disabled/Shrink/Fade），真实值及 Percent/CurrentOverMax/Custom 文字。显式 Extension、AutoDetect=false，旧 ProgressBar→Slider 保持。方向、损失矩形、连续输入及池化合同见 [缓冲进度条](../../Packages/com.ember/Documentation~/ui/buffered-progress-bar.md)。

`Ember.UIExtension` 的 `EUIScrollController` 提供 ScrollToBegin/End/Normalized、ScrollByPixels、ScrollTo/ScrollToItem、IsVisible、Stop、SetSnapTargets/Container 与 SnapToNearest，结果携带 OperationId/Status。`TMPMarquee` 提供 SetMarqueeEnabled、Speed、StartDelay/EndDelay、ResetPosition、Refresh，只修改公开 TMP 网格。

`EUIImageLoader` / `EUIRawImageLoader` 提供 Load(path, Action<EUIImageLoadResult>)、CancelLoading、Clear、SetSprite/SetTexture、IsLoading/CurrentPath/LoadingPath，以及借入占位/失败图、KeepPrevious 策略和 KeepNativeSize。首次 inactive Bind 可加载；池借用登记 `lease.Track(loader.Clear)`，隐藏后 OnShow 显式重发。正式 Binding 选择具体 Extension 后由 UI 中心生成；四 companion 的 AutoDetect=false 保留旧自动选择。

`EmberAssetHandle<T>.Create(path, cancel, release)` 与 `TryComplete(asset, succeeded, error)` 为外部 Provider 的公开入口；IsCancelled/IsDisposed 可查询。Cancel 结束 pending；Dispose 每请求释放一次 token。`EmberAssetHandleSlot<T>` 新增 Clear/CurrentAsset/LastError，按 Ordinal 地址去重、失败可重试。Provider 必须处理被拒绝的迟到结果，Resources 不销毁共享资产。

坐标、结果、TMP 配置前置、图片接管与多图/圆角组合的唯一使用说明见 [UI 运行时扩展](../../Packages/com.ember/Documentation~/ui/runtime-extensions.md)，资源凭证合同见 [Resource](../../Packages/com.ember/Documentation~/resource/README.md)。
