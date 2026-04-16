---
aliases:
tags:
date:
---
---

您可以把整个 `Build` 阶段想象成一个 **“信息收集与精炼工厂”**，它的最终目的有两个：

1.  **生成 Unity 能识别的 AssetBundle 包**：这是物理上的产出，是真正的游戏资源。
2.  **生成一套自定义的、高度优化的清单（Manifest）文件**：这是逻辑上的产出，是运行时资源管理的核心依据。您说的“反序列化”其实是这个过程的逆操作，即运行时读取这些文件，恢复出数据结构。打包阶段做的是 **序列化**，把内存中的数据结构写入文件。

---

### 整个 Build 阶段的核心流程

这个工厂有几条主要的流水线：

#### **第一阶段：信息收集与分类 (The `Collect` methods)**

这个阶段的目标是 **“搞清楚我们要打包什么，以及它们之间的关系”**。

1.  **`Collect()` - 收集“直接”资源**:
    *   **做什么？** 读取 `BuildSetting.xml` 中的所有 `Direct` 规则。
    *   **产出什么？** 一个 `HashSet<string>`，包含了所有被规则直接指定的资源文件路径（如 Prefab、Scene 文件）。
    *   **写入文件了吗？** 没有，所有产出都在内存中。

2.  **`CollectDependency()` - 收集“间接”资源**:
    *   **做什么？** 遍历上一步收集到的所有直接资源，使用 `AssetDatabase.GetDependencies` 递归查找它们引用的所有依赖项（如贴图、材质、模型）。
    *   **产出什么？**
        *   `Dictionary<string, EResourceType> assetDic`: **资源全集字典**。Key是资源URL，Value是 `Direct` 或 `Dependency`。这是本次打包涉及到的 **所有资源的完整清单**。
        *   `Dictionary<string, List<string>> dependencyDic`: **依赖关系字典**。Key是某个资源，Value是它直接依赖的资源列表。
    *   **写入文件了吗？** 没有，依然在内存中。

3.  **`CollectBundle()` - 规划“装箱方案”**:
    *   **做什么？** 遍历 `assetDic`，为每一个资源调用 `buildSetting.GetBundleName()` 来决定它应该被放进哪个AB包。
    *   **产出什么？** `Dictionary<string, List<string>> bundleDic`: **AB包内容字典**。Key是AB包的名字（如 `login_ui.ab`），Value是应该被打包进这个AB包的所有资源列表。
    *   **写入文件了吗？** 还是没有，这只是最终的打包计划书。

#### **第二阶段：序列化 - 将计划写入清单 (The `GenerateManifest` method)**

这个阶段的目标是 **“将内存中的计划书，转成高效的二进制文件，供运行时读取”**。这里就是您说的“序列化”发生的地方。

1.  **生成 `Resource.bytes`**:
    *   **写入内容**:
        1.  `ushort`: 资源总数。
        2.  `string[]`: 所有资源的URL（按字母排序）。
    *   **作用**: 建立一个 `ID -> URL` 的映射表（ID是隐式的，基于读取顺序）。运行时可以通过ID快速查到资源的原始路径。

2.  **生成 `Bundle.bytes`**:
    *   **写入内容**:
        1.  `ushort`: AB包总数。
        2.  对于每个AB包：`string` (包名), `ushort` (包内资源数), `ushort[]` (包内所有资源的ID)。
    *   **作用**: 建立 `Bundle -> 包含的资源ID列表` 的映射。运行时知道加载一个包能获得哪些资源。

3.  **生成 `Dependency.bytes`**:
    *   **写入内容**:
        1.  `ushort`: 有依赖关系的资源总数。
        2.  对于每个有依赖的资源：`ushort` (依赖链总长度), `ushort` (资源自身ID), `ushort[]` (它所有依赖项的ID)。
    *   **作用**: 建立 `资源ID -> 依赖的资源ID列表` 的映射。运行时加载一个资源前，能知道需要先加载它的哪些依赖。

4.  **生成对应的 `.txt` 文件**:
    *   **写入内容**: 以上三个 `.bytes` 文件的人类可读版本。
    *   **作用**: **纯粹为了方便开发者调试和检查**，运行时完全不使用。

#### **第三阶段：执行打包 (The `BuildPipeline.BuildAssetBundles` method)**

这个阶段是 **“按照计划书，执行物理打包”**。

1.  **`GetBuilds()` - 转换打包格式**:
    *   **做什么？** 将我们自定义的 `bundleDic` 转换成 Unity 打包API `BuildPipeline.BuildAssetBundles` 所要求的 `AssetBundleBuild[]` 格式。

2.  **`BuildPipeline.BuildAssetBundles()` - Unity核心打包**:
    *   **做什么？** 这是Unity的内置功能。它会根据传入的 `AssetBundleBuild[]` 数组，真正地去压缩、打包资源。
    *   **产出什么？**
        *   在指定输出目录下，生成一系列的 `.ab` 文件（例如 `login_ui.ab`, `shared_textures.ab` 等）。
        *   生成一个与平台同名的 **Unity原生Manifest文件** (例如 `Windows`) 和它的 `.manifest` 文本版本。这个文件包含了AB包之间的依赖关系，`BundleManager` 会在初始化时加载它。

3.  **`BuildManifest()` - 打包自定义清单**:
    *   **做什么？** 将我们第二阶段生成的 `Resource.bytes`, `Bundle.bytes`, `Dependency.bytes` 这三个文件，本身也打包成一个名为 `manifest.ab` 的AB包。
    *   **为什么这么做？** 为了让运行时可以用加载普通AB包的方式来加载它们，统一了资源加载逻辑。

---

### 总结与补充问题

**被写入的文件有哪些？**

*   **自定义清单**: `Resource.bytes`, `Bundle.bytes`, `Dependency.bytes` (以及它们的 `.txt` 版本)。
*   **自定义清单的容器**: `manifest.ab`。
*   **真正的资源包**: 一系列的 `xxx.ab` 文件。
*   **Unity原生清单**: 与平台同名的文件 (如 `Windows`) 和其 `.manifest` 文本文件。

**除了写入文件，还有啥其他作用？**

*   **进度条显示**: `EditorUtility.DisplayProgressBar` 提供了非常友好的用户体验，让开发者知道打包进度。
*   **错误检查与抛出**: 在各个阶段都有大量的检查（如路径是否存在、规则是否重复、资源数量是否超限），保证了打包过程的健壮性。
*   **清理旧文件**: 在打包开始时删除旧的AB包和清单，确保了每次构建都是一个干净的状态。

**您可以继续思考的好问题：**

1.  **为什么要同时有“自定义清单”和“Unity原生清单”？它们的功能有何重叠与不同？** (提示：职责不同，一个面向资源，一个面向AB包)
2.  **为什么要把所有字符串URL都换成整数ID来存储依赖和Bundle信息？** (提示：性能和内存占用)
3.  **`BuildSetting.xml` 中的 `Direct` 和 `Dependency` 规则，是如何影响最终AB包的划分和共享关系的？** (提示：共享包的形成)
4.  **整个打包流程中，最耗时的步骤是哪个？** (提示：Unity原生API)

---

## 问题1：**为什么要同时有“自定义清单”和“Unity原生清单”？

---
### 1. 自定义清单 (Our Custom Manifest)

*   **包含文件**: `Resource.bytes`, `Bundle.bytes`, `Dependency.bytes` (被统一打包装在 `manifest.ab` 里)。
*   **回答的问题**:
    *   “我想要加载资源 `A.prefab`，它在哪个AB包里？” (`Resource.bytes` + `Bundle.bytes`)
    *   “我想要加载资源 `A.prefab`，它依赖了哪些其他资源？” (`Dependency.bytes`)
*   **服务对象**: **我们的 `ResourceManager` 框架**。
*   **特点**:
    *   **面向资源 (Resource-Oriented)**: 它的设计完全是从“如何加载一个具体资源”这个角度出发的。是整个框架的“大脑”和“导航系统”。
    *   **高度优化**: 使用了大量的整数ID替换字符串，读取速度快，内存占用小。
    *   **逻辑抽象**: 它只告诉 `ResourceManager` “你需要加载 `B.ab` 和 `C.ab`”，但它自己并不知道 `B.ab` 和 `C.ab` 在物理上是否还有更深层次的依赖。

---

### 2. Unity 原生清单 (Unity's Native Manifest)

*   **包含文件**: 与平台同名的文件 (如 `Windows`, `Android`) 和它的 `.manifest` 文本版。
*   **回答的问题**:
    *   “我想要加载 `B.ab` 这个AB包，它在物理上依赖了哪些其他的AB包？”
    *   “`C.ab` 这个包里包含了哪些哈希变体？” (用于增量更新)
*   **服务对象**: **我们的 `BundleManager` (以及底层的 Unity API)**。
*   **特点**:
    *   **面向AB包 (Bundle-Oriented)**: 它的世界里只有AB包，它不知道每个包里具体有什么资源。它的职责就是管理 **包与包之间** 的依赖关系。
    *   **引擎底层**: 这是 Unity `BuildPipeline` 自动生成的，格式和内容由 Unity 引擎定义。
    *   **物理依赖**: 它描述的是最底层的物理依赖。比如，你把一个模型放在 `A.ab`，它的贴图放在 `B.ab`，那么 Unity 原生清单就会记录下 `A.ab` 依赖 `B.ab`。

---

### 两者如何协作？(一个完整的加载流程)

假设您调用 `IResource res = ResourceManager.instance.Load("Assets/AssetBundle/UI/UIRoot.prefab", false);`，然后通过 `res.Instantiate()` 使用该资源

1.  **`ResourceManager` (使用自定义清单)**:
    *   查询 `Resource.bytes`，找到 `A.prefab` 的ID是 `101`。
    *   查询 `Bundle.bytes`，发现ID `101` 在 `a.bundle` 这个AB包里。
    *   查询 `Dependency.bytes`，发现ID `101` 依赖ID `205` 和 `308`。
    *   再次查询，发现ID `205` 在 `b.bundle` 里，ID `308` 在 `c.bundle` 里。
    *   **得出结论**: 要加载 `A.prefab`，我需要确保 `a.bundle`, `b.bundle`, `c.bundle` 这三个AB包都已经被加载。
    *   于是，它向 `BundleManager` 发出指令：“嘿，帮我把 `a.bundle`, `b.bundle`, `c.bundle` 加载一下”。

2.  **`BundleManager` (使用Unity原生清单)**:
    *   收到加载 `a.bundle` 的请求。
    *   它查询 **Unity原生清单**，发现 `a.bundle` 并不依赖任何其他AB包。于是它直接从硬盘加载 `a.bundle`。
    *   收到加载 `b.bundle` 的请求。
    *   它查询 **Unity原生清单**，发现 `b.bundle` 依赖 `shared.bundle`。
    *   于是它先去加载 `shared.bundle`，成功后再加载 `b.bundle`。
    *   收到加载 `c.bundle` 的请求，同样处理。

3.  **回到 `ResourceManager`**:
    *   `BundleManager` 通知它，所有需要的AB包都加载完毕了。
    *   `ResourceManager` 现在可以安全地从 `a.bundle` 中加载出 `A.prefab` 这个资源，并返回给调用者。

**总结**:

*   **自定义清单** 是 **战略地图**，告诉 `ResourceManager` “要去哪些城市（AB包）”。
*   **Unity原生清单** 是 **战术地图**，告诉 `BundleManager` “要去城市A，必须先经过高速公路S（依赖的AB包）”。

两者各司其职，一个负责上层的 **资源逻辑管理**，一个负责底层的 **AB包物理依赖管理**，共同构成了这个高效、解耦的资源加载框架。

至于您提到的 `AssetBundleBuild[]`，它不是清单，而是 **“给Unity打包器的指令单”**。它告诉 `BuildPipeline.BuildAssetBundles`：“请把这些文件（`assetNames`）打包成这个名字（`assetBundleName`）”。打包完成后，Unity会根据这些指令以及资源间的引用关系，自动生成 **Unity原生清单**。

---

## 5. 运行时加载阶段（Runtime Load 全流程）

您可以把运行时阶段理解成一个“**按需搬运 + 依赖保证 + 延迟回收**”的系统。

当你调用 `ResourceManager.instance.Load(url, async)` 时，框架做的事情大致分三步：

1. 初始化时：把运行时需要的两类清单（自定义 + Unity 原生）读进内存
2. 加载时：先递归加载“依赖资源”，再加载“目标资源”
3. 每帧驱动：推进异步请求，完成后置 `done=true`，再触发回调/await
4. 卸载时：只在引用计数归零后进入“待释放队列”，并在 `LateUpdate` 真正释放

---

### 5.1 初始化：`ResourceManager.Initialize` 与 `BundleManager.Initialize`

入口（代码 Demo）通常类似：

* `ResourceManager.instance.Initialize(platform, getFileCallback, editor, offset);`

具体实现要点：

* `ResourceManager.Initialize(...)`
  * 保存 `editor` 到 `m_Editor`
  * 如果 `editor == true`：直接 `return`（此时走 `EditorResource`，不会再读运行时 manifest）
  * 否则：
    * 调用 `BundleManager.instance.Initialize(platform, getFileCallback, offset)`：加载 Unity 原生平台 manifest（用于包之间依赖）
    * 加载自定义 `manifest.ab`（注意：是一个 AssetBundle 内的资源），从里面取出 `Resource.bytes` / `Bundle.bytes` / `Dependency.bytes`
    * 反序列化后建立两张运行时映射表：
      * `ResourceBunldeDic[assetUrl] = bundleUrl`
      * `ResourceDependencyDic[assetUrl] = dependencyAssetUrls`

* `BundleManager.Initialize(...)`
  * 通过 `getFileCallback(platform)` 获取平台 manifest 文件的真实路径
  * `AssetBundle.LoadFromFile(manifestAssetBundleFile)` 后读取内部的 `AssetBundleManifest`，赋给 `m_AssetBundleManifest`
  * 后续加载 bundle 时通过 `m_AssetBundleManifest.GetDirectDependencies(bundleName)` 得到直接包依赖

---

### 5.2 加载资源的总流程：`Load(url, async)` / `LoadWithCallback` / `LoadWithAwaiter`

#### 5.2.1 入口：`ResourceManager.LoadInternal`

当你调用以下任意一种 API：

* `IResource Load(string url, bool async)`
* `void LoadWithCallback(string url, bool async, Action<IResource> callback)`
* `ResourceAwaiter LoadWithAwaiter(string url)`

它们都会最终走到同一个核心方法：`LoadInternal(url, async, dependencyFlag)`

`LoadInternal` 的流程（按面试能讲的顺序）：

1. **缓存命中**（`m_ResourceDic.TryGetValue(url)`）
   * 命中则 `resource.AddReference()`
   * 若该资源正处在“待释放列表”且引用为 0，则从待释放列表移除（避免误卸载）
   * 直接返回同一个 `resource` 实例（避免重复加载）

2. **缓存未命中**
   * 根据模式创建对应 `AResource` 子类：
     * `m_Editor == true` -> `EditorResource`
     * `async == true` -> `ResourceAsync`
     * 否则 -> `Resource`（同步）
   * 递归加载依赖：
     * 从 `ResourceDependencyDic[url]` 拿到 dependencyAssetUrls 列表
     * 对每个依赖 `LoadInternal(dependencyUrl, async, true)`（依赖也走相同 async 选择）
   * 给当前资源执行 `resource.AddReference()`
   * 调用 `resource.Load()` 真正启动加载逻辑

---

### 5.3 同步资源加载实现：`Resource`（AB 同步）

当你创建的是 `Resource`，它的加载链路是：

* `Resource.Load()`
  * 从 `ResourceManager.ResourceBunldeDic[url]` 找到该资源属于哪个 `bundleUrl`
  * `bundle = BundleManager.instance.Load(bundleUrl)`（这里是同步包加载）
  * 调用 `LoadAsset()`

* `Resource.LoadAsset()`
  * 先调用 `FreshAsyncAsset()`：
    * 目的：如果某些依赖资源之前已经在异步加载中，这里“强制刷新到同步可用”（保证同步路径也能立刻拿到可用资产）
  * 会调用 `bundle.LoadAsset(url, typeof(Object))` 取得资产并置 `done=true`
  * （补充：代码里对 `isStreamedSceneAssetBundle` 有一次 if，但随后又重复调用了一次 `LoadAsset`，所以实际最终仍会尝试加载资产）
  * 若设置了 `finishedCallback`，则触发回调

* `Resource.UnLoad()`
  * 如果 `asset != null && !(asset is GameObject)`：`Resources.UnloadAsset(asset)`
  * `BundleManager.instance.UnLoad(bundle)` 让 bundle 的引用计数递减（由 bundle 的管理器在 LateUpdate 中真正释放）

---

### 5.4 异步资源加载实现：`ResourceAsync`（AB 异步 + Asset 异步）

当你创建的是 `ResourceAsync`：

* `ResourceAsync.Load()`
  * 同样先通过 `ResourceBunldeDic[url]` 找 `bundleUrl`
  * 但会调用 `bundle = BundleManager.instance.LoadAsync(bundleUrl)`（异步创建 bundle）

* `ResourceAsync.LoadAssetAsync()`
  * `m_AssetBundleRequest = bundle.LoadAssetAsync(url, typeof(Object))`

* `ResourceAsync.Update()`（每帧轮询）
  * 先保证资源依赖都完成：`dependencies[i].done == true`
  * 再保证 bundle 也完成：`bundle.done == true`
  * 若 `m_AssetBundleRequest == null`：发起 `LoadAssetAsync`
  * 若 request 未完成：返回 `false`，等下一帧
  * request 完成：调用 `LoadAsset()`：
    * 当 `bundle.isStreamedSceneAssetBundle == false` 时：
      * `asset = m_AssetBundleRequest.asset`（或 fallback 到 `bundle.LoadAsset`）
    * 当为流式场景包时：该实现可能不会从 request 里设置 `asset`（需注意这一点）
    * `done = true`
    * 触发 `finishedCallback`（若有）

* `ResourceAsync.UnLoad()`
  * 若 `base.asset != null && !(base.asset is GameObject)`：`Resources.UnloadAsset(base.asset)`
  * `m_AssetBundleRequest = null`
  * `BundleManager.instance.UnLoad(bundle)`，让 bundle 走引用计数回收

---

### 5.5 包加载实现：`Bundle` / `BundleAsync` / `BundleManager`

#### 5.5.1 同步包：`Bundle`

* `Bundle.Load()`
  * 文件路径：`file = BundleManager.instance.GetFileUrl(url)`
  * `AssetBundle.LoadFromFile(file, 0, offset)`
  * 设置 `isStreamedSceneAssetBundle` 与 `done=true`

* `Bundle.UnLoad()`
  * `assetBundle.Unload(true)`
  * 重置 `done/reference/isStreamedSceneAssetBundle/assetBundle`

#### 5.5.2 异步包：`BundleAsync`

* `BundleAsync.Load()`
  * `m_AssetBundleCreateRequest = AssetBundle.LoadFromFileAsync(file, 0, offset)`

* `BundleAsync.Update()`（每帧轮询）
  * 先保证依赖 bundle 完成
  * 再检查 `m_AssetBundleCreateRequest.isDone`
  * 完成后：
    * `done = true`
    * `assetBundle = m_AssetBundleCreateRequest.assetBundle`
    * 若 `reference == 0`：立刻 `UnLoad()`（说明此包可能在创建完成前引用就归零了）

#### 5.5.3 包管理总控：`BundleManager`

* `LoadInternal(bundleName, asyncFlag)`
  * 缓存命中：`bundle.AddReference()`
  * 缓存未命中：创建 `BundleAsync` 或 `Bundle`
  * 用 `m_AssetBundleManifest.GetDirectDependencies(bundleName)` 拿直接依赖包名
  * 递归加载依赖包（同样复用缓存 + 引用计数）
  * `bundle.AddReference()` 然后 `bundle.Load()`

* `Update()`
  * 推进 `m_AsyncList` 中所有 `BundleAsync.Update()`
  * 完成后从列表移除

* `LateUpdate()`
  * 处理 `m_NeedUnloadList`：
    * 从缓存移除该 bundle
    * 若 bundle 还是异步未完成，则从 `m_AsyncList` 移除，避免后续继续推进
    * `bundle.UnLoad()`
    * 并递归对 `bundle.dependencies` 做 `UnLoad(temp)`（引用计数递减）

---

### 5.6 每帧驱动：为什么必须调用 Demo 里的 `Update/LateUpdate`

异步加载并没有开线程；它依赖你在主线程每帧推进状态机：

* `ResourceManager.Update()`
  * `BundleManager.instance.Update()`：先推进 bundle 的 I/O
  * 再推进 `m_AsyncList` 中的 `AResourceAsync.Update()`：发起/完成 Asset 请求，完成后触发 await/callback

* `ResourceManager.LateUpdate()`
  * 先处理资源待释放队列：`m_NeedUnloadList`
    * `resource.UnLoad()`
    * 递归 `Unload(resource.dependencies[i])`（依赖资源引用计数递减）
  * 最后调用 `BundleManager.instance.LateUpdate()`：真正释放 bundle 物理内存

---

### 5.7 卸载资源：`Unload` 与 `AutoUnload`

* 手动卸载：`ResourceManager.Unload(IResource)` / `Unload(url)`
  * `ReduceReference()`
  * 引用为 0 -> 加入 `m_NeedUnloadList`
  * 真正释放发生在 `LateUpdate()`（先卸资源，再卸 bundle）

* 自动卸载：`AutoUnload` 组件
  * 当你 `Instantiate(..., autoUnload:true)`：
    * `AResource.Instantiate(bool autoUnload)` 会添加 `AutoUnload` 组件，并把 `resource` 指过去
  * `AutoUnload.OnDestroy()`：
    * 调用 `ResourceManager.instance.Unload(resource)`

---

### 5.8 取资产与实例化：`GetAsset<T>()` 与 `Instantiate()`

当 `Resource` / `ResourceAsync` 的加载完成后，你拿到的是同一个 `IResource` 对象：

* `IResource.GetAsset<T>()`
  * 本质上返回 `AResource.asset`（即已经从 bundle 中取出的 Unity 对象）
  * 额外细节：`Resource.GetAsset<T>()` 对 `Sprite` 做了特殊处理——如果当前 `asset` 不是 `Sprite`，会释放旧的非 GameObject 资源，并用 `bundle.LoadAsset(url, typeof(Sprite))` 重新加载

* `IResource.Instantiate(...)`
  * 底层使用 `Object.Instantiate(asset)` 生成 `GameObject`
  * 如果你走了 `Instantiate(..., autoUnload:true)`：
    * `AResource.Instantiate(bool autoUnload)` 会给新对象挂上 `AutoUnload` 组件
    * 当对象销毁时自动触发 `ResourceManager.Unload(resource)`

---

## 6. 把“整项目全流程”串起来（面试复述版）

你可以用这条故事线回答面试官：

1. **Editor 构建**
   * `BuildSetting.xml` -> `BuildItem/BuildSetting` 决定打包粒度（`EBundleType`）
   * `Builder.Collect/CollectDependency/CollectBundle` 计算：
     * 每个资源属于哪个 bundle
     * 每个资源依赖哪些资源
   * `GenerateManifest` 把三份映射写成 bytes：
     * `Resource.bytes`（assetId -> url）
     * `Bundle.bytes`（bundleName -> [assetId...]）
     * `Dependency.bytes`（assetId -> [dependencyIds...]）
   * `BuildPipeline.BuildAssetBundles` 生成所有 `.ab` 和 Unity 原生平台 manifest
   * `BuildManifest` 把 bytes 打包成 `manifest.ab`

2. **Runtime 启动**
   * `ResourceManager.Initialize`：
     * 读 Unity 原生平台 manifest -> 负责包级依赖
     * 读 `manifest.ab` -> 负责资源级映射与资源依赖

3. **Runtime 加载**
   * `ResourceManager.Load(url, async)`：
     * 缓存命中直接复用
     * 否则创建 `Resource` / `ResourceAsync` / `EditorResource`
     * 递归先加载依赖资源，再加载目标资源
     * 同步/异步通过不同实现推进

4. **Runtime 每帧驱动**
   * `ResourceManager.Update` 先推包（BundleAsync），再推资源（ResourceAsync）
   * `ResourceManager.LateUpdate` 先卸资源，再卸 bundle

5. **Runtime 卸载**
   * 引用计数归零 -> 待释放队列 -> LateUpdate 真释放
   * `AutoUnload` 让实例销毁自动触发资源卸载

