# WindAssetBundle 架构解读：Resource 与 Bundle 为什么解耦

## 一句话结论
`Resource` 是“我想要哪个资源”的逻辑视角，`Bundle` 是“底层文件怎么被读进来”的物理视角。解耦的核心不只是“来源不同”，更是为了**统一上层 API、隔离底层变更、管理依赖与生命周期、兼容同步/异步和 Editor/Runtime 多模式**。

---

## 1. 为什么要把逻辑层（Resource）和物理层（Bundle）解耦

## 1.1 不只是来源不同，但“来源差异”确实是触发点之一
- 你提到的三种来源/路径是成立的：`EditorResource`（AssetDatabase）、`Resource`（AB 同步）、`ResourceAsync`（AB 异步）。
- 这三种加载路径底层完全不同，但上层希望都返回同一种使用体验：`IResource`（`GetAsset<T>()`、`Instantiate()`、`yield/await`）。

## 1.2 更关键的设计收益
- **统一调用面**：业务层只关心资源 URL 与类型，不关心它来自 AB 还是 Editor，不关心同步还是异步。
- **物理实现可替换**：未来如果从本地文件切到加密包、分片、远程下载，主要改 `Bundle` 及其管理层，不必改大部分业务代码。
- **依赖管理拆层**：  
  - `ResourceManager` 维护“资源级依赖”（资源 A 依赖哪些资源）。  
  - `BundleManager` 维护“包级依赖”（AB A 依赖哪些 AB）。  
  两套依赖互不污染，职责更清晰。
- **引用计数拆层**：资源实例释放和 AB 物理内存释放是两个粒度，分层后可以分别计数、分步回收（`Update/LateUpdate`）。
- **同步/异步可组合**：资源层可在必要时把异步结果“补齐为同步”（`FreshAsyncAsset()`），减少上层状态分叉。

## 1.3 这套工程里的实际分工（对应代码）
- `AResource` 持有 `ABundle bundle`，说明资源层依赖物理层，但只依赖抽象，不直接依赖具体 `Bundle/BundleAsync`。
- `Resource.Load()`：先通过 `ResourceBunldeDic` 找到归属包，再交给 `BundleManager` 获取包。
- `ResourceManager.Update()` 先更新 `BundleManager.Update()`，再更新 `AResourceAsync`，体现“先物理 I/O，后逻辑资产完成”。

---

## 2. 你问的“加载路径”怎么理解

## 2.1 三种资源入口
- `EditorResource`：编辑器模式，直接 `AssetDatabase.LoadAssetAtPath`，便于开发调试。
- `Resource`：运行时同步路径（AB 已加载后立即取资产）。
- `ResourceAsync`：运行时异步路径（AB 和 Asset 都通过 Request 逐帧推进）。

## 2.2 AB 包内又分同步/异步
- `Bundle`：`AssetBundle.LoadFromFile`（同步）。
- `BundleAsync`：`AssetBundle.LoadFromFileAsync`（异步，`Update()` 轮询完成）。

## 2.3 组合方式
- 资源同步 -> 通常走 `Resource + Bundle`。
- 资源异步 -> 走 `ResourceAsync + BundleAsync`。
- 但因为有缓存和“异步补齐同步”的逻辑，同一资源在不同调用时机可被平滑复用，避免重复加载。

---

## 3. 主要类职责速查（Runtime Core）

| 类/接口 | 层次 | 作用 |
|---|---|---|
| `IResource` | 对外接口 | 资源统一 API（取资产、实例化） |
| `AResource` | 逻辑层抽象 | 资源公共状态：`url`、`asset`、`bundle`、依赖、引用计数、回调、`FreshAsyncAsset` |
| `AResourceAsync` | 逻辑层抽象 | 异步资源抽象（`Update`、`LoadAssetAsync`） |
| `Resource` | 逻辑层实现 | AB 同步资源加载/卸载 |
| `ResourceAsync` | 逻辑层实现 | AB 异步资源加载与轮询完成 |
| `EditorResource` | 逻辑层实现 | Editor 下直接从 AssetDatabase 读资源 |
| `ResourceManager` | 逻辑层管理器 | 初始化资源映射、创建资源对象、依赖递归、引用计数、异步队列、卸载调度 |
| `ABundle` | 物理层抽象 | 包公共状态：`AssetBundle`、依赖、引用计数、加载/卸载接口 |
| `ABundleAsync` | 物理层抽象 | 异步包抽象（`Update`） |
| `Bundle` | 物理层实现 | 同步加载 AB 文件与包内资产 |
| `BundleAsync` | 物理层实现 | 异步加载 AB 文件与包内资产，逐帧检查 I/O 完成 |
| `BundleManager` | 物理层管理器 | 读取 Unity Manifest、维护包缓存/依赖、异步包列表、延迟卸载 |
| `ResourceAwaiter` | Await 支持 | 让 `LoadWithAwaiter` 可 `await` |
| `AwaiterInterfaces` | Await 支持 | 自定义 awaitable/awaiter 接口定义 |
| `AutoUnload` | 生命周期辅助 | 挂在实例上，`OnDestroy` 自动 `ResourceManager.Unload` |
| `Profiler` | 工具类 | 构建流程耗时统计（树状） |

---

## 4. 编辑器打包层（Editor）类职责

| 类/枚举 | 作用 |
|---|---|
| `Builder` | 打包主流程入口（切平台、收集资源、计算依赖、构建 AB、生成自定义 manifest） |
| `BuildSetting` | 打包配置模型（规则集合、后缀、路径），并负责规则匹配和资源收集 |
| `BuildItem` | 单条打包规则（资源路径、资源类型、AB 粒度、后缀） |
| `EBundleType` | AB 粒度策略（按文件 / 按目录 / 按规则聚合） |
| `EResourceType` | 资源角色（Direct / Dependency / Generate） |
| `XmlUtility` | 配置序列化与反序列化（XML） |

---

## 5. 调用时序（简版）

1. `ResourceManager.Initialize(...)`  
   - 非 Editor 模式下，读取两份 manifest：  
     - Unity 原生 `AssetBundleManifest`（AB 依赖）  
     - 自定义 `manifest.ab`（资源 <-> 包映射、资源依赖映射）
2. `Load(url, async)`  
   - 先查资源缓存 -> 不存在则创建 `Resource/ResourceAsync/EditorResource`
   - 递归加载资源依赖
   - 在 AB 模式下由 `Resource` 去请求 `BundleManager` 拿包
3. 每帧 `Update()`  
   - 先推进 `BundleAsync` I/O，再推进 `ResourceAsync` asset request
4. `Unload()` + `LateUpdate()`  
   - 先降引用，归零后入待释放队列
   - `LateUpdate` 统一回收资源和包，并递归处理依赖减引用

---

## 6. 回到你的问题：是否“主要因为文件来源不同”？

可以说“**是，但不完整**”。

更准确地说：
- “来源不同（Editor/AB、同步/异步）”是表层原因；
- “统一业务 API + 生命周期与依赖管理 + 可扩展的底层替换能力”才是这套解耦的核心工程价值。

如果只为“来源不同”，做几个 `if` 也能跑；但这套设计是为了在项目规模变大后仍然可维护。

---

## 7. 小观察（可选优化点）

- `Resource.LoadAsset()` 里有一次重复 `LoadAsset` 调用（看起来可合并）。
- `ResourceAwaiter.SetResult()` 直接 `tempCallback.Invoke()`，若无订阅可能空引用，通常会加空判。
- 命名里 `ResourceBunldeDic` 有拼写问题（`Bundle`）。

这些不影响你理解架构，但后续可顺手清理。

---

## 8. 面试可讲的“实现级”核心功能表

| 核心功能 | 入口/相关类 | 关键数据结构 | 实现流程（你可以按这几步讲） | 面试高频追问点 |
|---|---|---|---|---|
| 资源->Bundle 映射初始化 | `ResourceManager.Initialize` | `ResourceBunldeDic`、`ResourceDependencyDic` | 加载 `manifest.ab` -> 读 `Resource.bytes/Bundle.bytes/Dependency.bytes` -> 反序列化成两个字典（资源归属包、资源依赖链） | 为什么不用每次现算依赖？答：运行时用预计算结果，减少启动后 CPU/IO 开销 |
| AB 依赖初始化 | `BundleManager.Initialize` | `AssetBundleManifest` | 加载平台主 manifest（如 `Windows`）-> 取 `AssetBundleManifest` -> 之后 `LoadInternal` 时通过 `GetDirectDependencies` 递归加载包依赖 | 为什么还要 Unity 的 manifest？答：它提供包级依赖关系，是底层真实加载顺序依据 |
| 资源加载（含缓存） | `ResourceManager.LoadInternal` | `m_ResourceDic`、`m_AsyncList` | 先查缓存（命中则+1）-> 未命中按模式创建 `Resource/ResourceAsync/EditorResource` -> 递归加载资源依赖 -> `resource.Load()` | 缓存与引用如何配合？答：缓存防重复创建，引用计数决定何时真正释放 |
| 包加载（含缓存） | `BundleManager.LoadInternal` | `m_BundleDic`、`m_AsyncList` | 查包缓存（命中则+1）-> 未命中创建 `Bundle/BundleAsync` -> 递归加载包依赖 -> `bundle.Load()` | 为什么资源层和包层都做缓存？答：粒度不同，资源缓存管对象语义，包缓存管物理内存 |
| 异步推进机制 | `ResourceManager.Update`、`BundleManager.Update` | 两层 `m_AsyncList` | 每帧先推进 `BundleAsync.Update`（文件I/O完成）-> 再推进 `ResourceAsync.Update`（AssetBundleRequest完成）-> 完成后触发 await/callback | 为什么必须先 Bundle 后 Resource？答：资产请求依赖包已可用，顺序反了会空引用或无效轮询 |
| 同步“补齐”异步 | `AResource.FreshAsyncAsset` | `dependencies`、`done` | 当同步路径访问到一个仍在异步中的资源时，递归先补齐依赖，再对异步资源直接 `LoadAsset()`，保证立刻可取到资产 | 这会不会阻塞？答：会转同步，是“正确性优先”的兜底策略 |
| 回调/await 支持 | `LoadWithCallback`、`LoadWithAwaiter`、`ResourceAwaiter` | `finishedCallback`、`awaiter` | 加载未完成时挂回调/awaiter；`ResourceAsync.Update` 完成后统一回调并设置 await 结果 | 多个 await/callback 是否重复加载？答：不会，命中同一个缓存资源对象 |
| 统一卸载与延迟回收 | `Unload` + `LateUpdate`（两层） | `m_NeedUnloadList`（资源层/包层） | `Unload` 只减引用，不立即释放；引用到 0 放入待回收队列；`LateUpdate` 统一释放并递归处理依赖减引用 | 为什么不在 `Unload` 立即释放？答：避免同帧抖动和依赖链重入问题，集中回收更安全 |
| 自动卸载实例 | `AutoUnload` | `resource` | `Instantiate(autoUnload:true)` 时挂组件；`OnDestroy` 自动 `ResourceManager.Unload(resource)` | 与手动 Unload 会不会冲突？答：会导致重复减引用，业务上需约定“手动 or 自动”二选一 |

---

## 9. 重点机制展开：自动分析依赖是怎么实现的

你提到“自动分析依赖如何实现”，这块可以拆成 **构建期** 和 **运行期** 两段来讲：

### 9.1 构建期：把依赖“算好并落盘”
- 在 `Builder` 流程里，先根据 `BuildSetting/BuildItem` 收集 Direct 资源集合。
- 然后分析每个资源的依赖（通常基于 Unity 的依赖查询能力）并整理成映射。
- 最后生成三份描述数据：  
  - `Resource.bytes`：资源 ID -> 资源路径  
  - `Bundle.bytes`：资源路径 -> bundle 名  
  - `Dependency.bytes`：资源路径 -> 依赖资源列表
- 这三份再被打到 `manifest.ab` 中，给运行期快速读取。

### 9.2 运行期：只做“读取 + 递归装载”
- `ResourceManager.Initialize` 只负责把上面三份 bytes 反序列化成内存字典。
- 调 `LoadInternal(url, ...)` 时，先从 `ResourceDependencyDic` 取依赖列表。
- 对每个依赖递归调用 `LoadInternal`，这样依赖树会在主资源前被挂载并计数。
- AB 层同理：`BundleManager.LoadInternal` 用 Unity 主 manifest 做包级递归依赖。

### 9.3 你在面试里可以这么总结
- “依赖分析前置到构建期，运行时不做重计算；运行时做的是按字典递归加载和引用计数管理。”
- “资源级依赖和包级依赖两套链路分别维护，避免耦合和重复逻辑。”

---

## 10. 我建议你重点背的 5 个面试点

1. **双层缓存+双层引用计数**：资源与包分层管理，避免重复加载并精确回收。  
2. **构建期预计算依赖**：运行时仅反序列化读取，性能稳定。  
3. **异步推进顺序**：先包后资源，`Update` 推进、`LateUpdate` 回收。  
4. **统一 API 解耦来源**：业务只见 `IResource`，底层可替换。  
5. **同步补齐异步的兜底**：保证正确性，但要理解可能牺牲部分异步收益。  
