# WindAssetBundle 框架详细讲解

> 面向“第一次接触 AssetBundle/XmlReader/FileStream/异步加载”的同学。  
> 代码基于当前项目：`Unity 2022.3.62f3c1`。

## 1. 这个项目在做什么

这个框架分两部分：

1. `Editor` 打包阶段
- 读取 `BuildSetting.xml` 的规则。
- 分析资源和依赖。
- 决定每个资源属于哪个 `.ab` 包（由 `EBundleType` 控制粒度）。
- 生成 3 份描述文件：`Resource.bytes`、`Bundle.bytes`、`Dependency.bytes`。
- 再把这 3 份描述文件打成 `manifest.ab`，供运行时读取。

2. `Runtime` 运行时加载阶段
- 先加载平台主清单和 `manifest.ab`。
- 建立“资源 -> bundle”“资源 -> 依赖资源”的内存映射。
- 提供同步/异步加载接口（Coroutine、Callback、await 三种方式）。
- 用引用计数控制资源和 bundle 的释放。

---

## 2. 你提到的陌生技术点都是什么

## `EBundleType`
定义在 `Assets/AssetBundleFramework/Editor/EBundleType.cs`，控制一个规则下“怎么切包”：

- `File`：每个文件一个包（粒度最细，包数量最多）。
- `Directory`：同目录文件打进一个包（折中）。
- `All`：整条规则路径打成一个包（粒度最粗，包最少）。

影响点：`BuildSetting.GetBundleName()`。

## `FileStream`
`System.IO` 里的“文件流”，把磁盘文件当成可读写的数据流。

项目里主要用于：
- `XmlUtility.Save/Read`：写/读 XML。
- `Builder.GenerateManifest` 和 `ResourceManager.Initialize`：配合 `BinaryWriter/BinaryReader` 写读 `.bytes` 二进制描述。

## `XmlReader`
.NET 的 XML 读取器。这里在 `XmlUtility.Read<T>()` 里用于“反序列化”：

- XML 文件 -> C# 对象（`BuildSetting`）

## 其他你会看到的常见技术
- `XmlSerializer`：对象 <-> XML 的序列化器。
- `BinaryWriter/BinaryReader`：对象数据 <-> 二进制字节。
- `AssetDatabase`（Editor 专用）：取资源依赖、编辑器下直接加载 Asset。
- `BuildPipeline.BuildAssetBundles`：Unity 官方打 AB API。
- `AssetBundleManifest`：Unity 生成的“bundle 依赖关系清单”。
- `CustomYieldInstruction`：让 `IResource` 能被 `yield return`。
- 自定义 awaiter（`ResourceAwaiter`）：让 `LoadWithAwaiter` 可以直接 `await`。

---

## 3. 打包阶段（Editor）详细流程

入口：`Builder.BuildWindows/BuildAndroid/BuildIos`（Unity 菜单 `Tools/ResBuild/*`）。

执行链：
1. `SwitchPlatform()` 切换打包平台。
2. `LoadSetting(BuildSetting.xml)` 读取并初始化规则。
3. `Collect()` 收集资源、依赖、bundle 映射，并生成三份 `.bytes/.txt` 描述。
4. `BuildBundle()` 真正打所有业务 AB。
5. `ClearAssetBundle()` 删除这次不再需要的旧包。
6. `BuildManifest()` 把三份描述文件打成 `manifest.ab`。

---

## 4. 配置文件怎么理解（BuildSetting.xml）

示例（你的项目当前配置）：
- `BuildRoot="../AssetBundle"`：输出目录根。
- `BuildItem AssetPath="Assets/AssetBundle/UI/" BundleType="File" Suffix=".prefab"`：UI 下每个 prefab 单独一包。
- `BuildItem AssetPath="Assets/AssetBundle/Icon/" BundleType="Directory" Suffix=".png"`：Icon 目录按“目录级”打包。

`Suffix` 支持 `|` 分隔多个后缀，例如 `.png|.spriteatlas`。

---

## 5. 主要类和“字段/函数作用”

下面按代码结构讲。

## 5.1 Editor 层

### `EResourceType`
- `Direct`：规则直接命中的资源。
- `Dependency`：被直接资源依赖到的资源。
- `Ganerate`：预留类型（当前主流程基本没用到）。

### `BuildItem`
一条打包规则的数据结构。

字段：
- `assetPath`：规则路径。
- `resourceType`：Direct/Dependency。
- `bundleType`：File/Directory/All。
- `suffix`：原始后缀字符串（如 `.png|.prefab`）。
- `ignorePaths`：自动计算出的忽略路径（子规则优先）。
- `suffixes`：`suffix` 解析后的后缀列表。
- `Count`：该规则命中的资源计数（统计用）。

### `BuildSetting`
打包配置总对象（对应 XML 根节点）。

关键字段：
- `projectName`：项目名。
- `suffixList`：全局后缀列表（辅助编辑用）。
- `buildRoot`：构建输出根目录。
- `items`：所有 `BuildItem`。
- `itemDic`：`assetPath -> BuildItem` 的缓存字典。

关键方法：
- `EndInit()`：
  - 规范化 `buildRoot`。
  - 校验规则路径是否存在。
  - 解析 `suffix` 到 `suffixes`。
  - 检查重复规则。
- `Collect()`：
  - 先算每条规则的 `ignorePaths`。
  - 扫描规则命中的文件并过滤忽略项。
  - 返回直接资源集合。
- `IsIgnore(ignoreList, file)`：判断文件是否应被忽略。
- `GetBuildItem(assetUrl)`：找“匹配且最长路径”的规则（优先级最高）。
- `GetBundleName(assetUrl, resourceType)`：按 `bundleType` 算最终 bundle 名。
- `AddRule/RemoveRule/AddSuffix/RemoveSuffix/Save()`：配置维护。

### `XmlUtility`
XML 序列化工具类。

关键字段：
- `UTF8`：无 BOM 的 UTF-8 编码。

关键方法：
- `Save<T>(fileName, data)`：对象序列化并写入 XML。
- `Read<T>(fileName)`：读取 XML 并反序列化对象。
- `ObjectToString(obj)`：对象转 XML 字符串。
- `StringToObject<T>(text)`：XML 字符串转对象。

### `Builder`
打包主控制器。

关键常量/字段：
- `BUNDLE_SUFFIX = ".ab"`
- `MANIFEST = "manifest"`
- `BuildSettingPath`：`BuildSetting.xml` 绝对路径。
- `TempPath`：`Assets/Temp`（存三份描述文件）。
- `TempBuildPath`：临时打 manifest.ab 的目录。
- `ResourcePath_Binary/BundlePath_Binary/DependencyPath_Binary`：描述文件路径。
- `BuildAssetBundleOptions`：AB 构建选项组合。
- `buildSetting`、`buildPath`：当前打包上下文。

关键方法：
- `Build()`：总调度。
- `CollectDependency(files)`：用 `AssetDatabase.GetDependencies` 扫依赖。
- `CollectBundle(...)`：根据规则把资源归入 bundle。
- `GenerateManifest(...)`：写三份文本+二进制描述。
- `BuildBundle(bundleDic)`：调用 Unity 打 AB。
- `BuildManifest()`：把三份 `.bytes` 打进 `manifest.ab`。
- `ClearAssetBundle(path, bundleDic)`：删除无效旧包。
- `GetFiles(path, prefix, suffixes)`：通用文件扫描工具。

---

## 5.2 Runtime 层

### `IResource`
对外资源接口，暴露：
- `url`
- `GetAsset()/GetAsset<T>()`
- `Instantiate()` 的多种重载

### `AResource`（资源基类）

关键字段：
- `url`：资源路径（如 `Assets/AssetBundle/UI/TestUI.prefab`）。
- `asset`：加载出的 Unity 对象。
- `bundle`：资源所在 bundle 句柄。
- `dependencies`：依赖资源。
- `reference`：引用计数。
- `done`：是否加载完成。
- `awaiter`：给 `await` 使用。
- `finishedCallback`：回调方式加载时用。

关键方法：
- `Load/LoadAsset/UnLoad`：由子类实现。
- `FreshAsyncAsset()`：若链路里有异步资源，强制推进到可用。
- `AddReference/ReduceReference()`：引用计数。
- `Instantiate(...)`：实例化 GameObject，可选自动卸载。

### `Resource`（同步资源）
- `Load()`：查 `ResourceBunldeDic`，同步加载所属 bundle。
- `LoadAsset()`：同步拿 Asset。
- `UnLoad()`：卸载 asset（非 GameObject）并释放 bundle 引用。
- `GetAsset<T>()`：对 `Sprite` 做了特别处理（二次按类型加载）。

### `ResourceAsync`（异步资源）

关键字段：
- `m_AssetBundleRequest`：Unity 异步资源请求句柄。

关键方法：
- `Load()`：先异步加载 bundle。
- `LoadAssetAsync()`：发起异步资源加载。
- `Update()`：轮询依赖、bundle、request，完成后置 `done=true`。
- `UnLoad()`：释放 request/asset/bundle。

### `EditorResource`
编辑器直读模式（`AssetDatabase.LoadAssetAtPath`），不走 AB。

---

## 5.3 Bundle 层

### `ABundle`（bundle 基类）
字段：
- `assetBundle`：Unity 的 AssetBundle 对象。
- `isStreamedSceneAssetBundle`：是否场景包。
- `url`：bundle 名。
- `reference`：引用计数。
- `done`：是否加载完。
- `dependencies`：依赖 bundle。

方法：
- `Load/UnLoad/LoadAsset/LoadAssetAsync` 抽象。
- `AddReference/ReduceReference` 计数管理。

### `Bundle`
同步版 bundle，`AssetBundle.LoadFromFile`。

### `BundleAsync`
异步版 bundle，`AssetBundle.LoadFromFileAsync`。
- `m_AssetBundleCreateRequest`：异步创建请求。
- `Update()`：依赖完成 + 创建请求完成后 `done=true`。

### `BundleManager`
bundle 生命周期总控。

关键字段：
- `offset`：从文件偏移位置开始加载 bundle（支持前置加密头等场景）。
- `m_GetFileCallback`：把逻辑路径转实际磁盘路径。
- `m_AssetBundleManifest`：Unity bundle 依赖清单。
- `m_BundleDic`：已加载 bundle 缓存。
- `m_AsyncList`：异步 bundle 轮询列表。
- `m_NeedUnloadList`：待释放列表（延迟到 `LateUpdate` 处理）。

关键方法：
- `Initialize(platform, getFileCallback, offset)`：加载平台清单。
- `Load/LoadAsync/LoadInternal()`：加载 bundle + 递归加载依赖 bundle。
- `UnLoad()`：引用-1，为 0 则进入待释放。
- `Update()`：推进异步加载。
- `LateUpdate()`：真正释放 bundle，并递减依赖引用。

---

## 5.4 资源总管理器

### `ResourceManager`
对外统一入口。

关键常量：
- `MANIFEST_BUNDLE = "manifest.ab"`
- `RESOURCE_ASSET_NAME = "Assets/Temp/Resource.bytes"`
- `BUNDLE_ASSET_NAME = "Assets/Temp/Bundle.bytes"`
- `DEPENDENCY_ASSET_NAME = "Assets/Temp/Dependency.bytes"`

关键字段：
- `ResourceBunldeDic`：资源路径 -> bundle 名。
- `ResourceDependencyDic`：资源路径 -> 依赖资源列表。
- `m_ResourceDic`：已加载资源缓存。
- `m_AsyncList`：异步资源轮询。
- `m_NeedUnloadList`：待释放资源。
- `m_Editor`：是否走 Editor 直读模式。

关键方法：
- `Initialize(platform, getFileCallback, editor, offset)`：
  - 加载 `manifest.ab`。
  - 解析三份 bytes，建立映射字典。
- `Load(url, async)`：统一加载。
- `LoadWithCallback(...)`：回调风格异步。
- `LoadWithAwaiter(url)`：`await` 风格异步。
- `LoadInternal(...)`：
  - 缓存命中直接复用。
  - 否则创建 `Resource/ResourceAsync/EditorResource`。
  - 递归加载依赖资源。
- `Unload(resource or url)`：引用-1，为 0 进入待释放。
- `Update()`：推进异步资源完成。
- `LateUpdate()`：真正释放资源，再触发 bundle 的 `LateUpdate()`。

---

## 5.5 异步支持层

### `AwaiterInterfaces`
定义自定义 `await` 协议（`IAwaitable`、`IAwaiter`）。

### `ResourceAwaiter`
让你可以：

```csharp
ResourceAwaiter aw = ResourceManager.instance.LoadWithAwaiter(url);
await aw;
IResource res = aw.GetResult();
```

字段/方法：
- `IsCompleted`：是否完成。
- `result`：完成结果。
- `OnCompleted(Action)`：注册 continuation。
- `SetResult(IResource)`：设置结果并触发 continuation。

---

## 5.6 自动卸载

### `AutoUnload`
挂在实例化出的 GameObject 上：
- `OnDestroy()` 自动调用 `ResourceManager.Unload(resource)`。

这就是 `Instantiate(..., autoUnload:true)` 的底层。

---

## 6. 三种加载方式怎么用

项目里都有 Demo：

1. Coroutine：`Assets/Demo/Test_Coroutine/Test_Coroutine.cs`
- `IResource res = Load(url, true);`
- `yield return res;`

2. Callback：`Assets/Demo/Test_Callback/Test_Callback.cs`
- `LoadWithCallback(url, true, res => {...});`

3. await：`Assets/Demo/Test_Await_Async/Test_Await_Async.cs`
- `ResourceAwaiter aw = LoadWithAwaiter(url);`
- `await aw;`

这三种都依赖你在场景里每帧调用：
- `ResourceManager.instance.Update();`
- `ResourceManager.instance.LateUpdate();`

不调用的话，异步不会推进、待释放对象也不会真正释放。

---

## 7. 数据文件之间的关系（最关键）

构建时写出的三份数据：

1. `Resource.bytes`
- 内容：`assetId -> assetUrl`

2. `Bundle.bytes`
- 内容：`bundleName -> [assetId 列表]`

3. `Dependency.bytes`
- 内容：`assetId -> [dependencyAssetId 列表]`

运行时读入后，组合成：
- `ResourceBunldeDic[assetUrl] = bundleName`
- `ResourceDependencyDic[assetUrl] = List<dependencyAssetUrl>`

之后加载任意资源，就能先拉依赖，再拉自身。

---

## 8. 你现在最该先掌握的 5 个点

1. `BuildSetting.xml` 决定“资源怎么分包”。
2. `Builder` 是打包主流程。
3. `ResourceManager` 是运行时入口。
4. 引用计数 + `LateUpdate` 延迟释放，是避免误卸载的核心。
5. 异步机制本质是 `Update()` 轮询状态，不是线程并行读取 C# 资源对象。

---

## 9. 当前代码里你可能会踩的坑（阅读时顺便注意）

1. `Builder.SwitchPlatform()` 中 `switch` 分支用的是小写字符串（`"windows"` 等），但 `PLATFORM` 常量是 `"Windows"`/`"Android"`/`"iOS"`，分支可能进不到。
2. `Resource.LoadAsset()` 里 `bundle.LoadAsset(...)` 调用了两次（有重复加载语句）。
3. `TestUI.OnChangeIcon()` 里取模用了 `m_Roles.Length`，应该是 `m_Icons.Length`。
4. `ResourceAwaiter.SetResult()` 里 `tempCallback.Invoke()` 未判空，若无人 await/注册回调会空引用。

这些不影响你理解架构，但后续建议修一下。

---

## 10. 学习顺序建议

1. 先看 `BuildSetting.xml` + `BuildItem/BuildSetting`。
2. 再看 `Builder.Build()` 主流程。
3. 再看 `ResourceManager.Initialize()` 怎么读三份 bytes。
4. 最后看 `LoadInternal()/Unload()/Update()/LateUpdate()` 生命周期。

按这个顺序看，基本就能把整个框架吃透。
