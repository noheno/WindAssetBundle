using UnityEditor;
using System.IO;
using System.ComponentModel;
using System;
using System.Collections.Generic;
using UnityEngine;
using System.Text;
using System.Threading.Tasks;

namespace AssetBundleFramework
{
    public static class Builder
    {
        public static readonly Vector2 collectRuleFileProgress = new Vector2(0, 0.2f);
        private static readonly Vector2 ms_GetDependencyProgress = new Vector2(0.2f, 0.4f);
        private static readonly Vector2 ms_CollectBundleInfoProgress = new Vector2(0.4f, 0.5f);
        private static readonly Vector2 ms_GenerateBuildInfoProgress = new Vector2(0.5f, 0.6f);
        private static readonly Vector2 ms_BuildBundleProgress = new Vector2(0.6f, 0.7f);
        private static readonly Vector2 ms_ClearBundleProgress = new Vector2(0.7f, 0.9f);
        private static readonly Vector2 ms_BuildManifestProgress = new Vector2(0.9f, 1f);

        /// <summary>
        /// 分析类（基类）实例
        /// </summary>
        private static readonly Profiler ms_BuildProfiler = new Profiler(nameof(Builder));
        
        /// <summary>
        /// 设定类（分析类“子类”）
        /// </summary>
        private static readonly Profiler ms_LoadBuildSettingProfiler = ms_BuildProfiler.CreateChild(nameof(LoadSetting));
        
        /// <summary>
        /// 切换平台类（分析类“子类”）
        /// </summary>
        private static readonly Profiler ms_SwitchPlatformProfiler = ms_BuildProfiler.CreateChild(nameof(SwitchPlatform));
        
        /// <summary>
        /// 收集类（分析类“子类”）
        /// </summary>
        private static readonly Profiler ms_CollectProfiler = ms_BuildProfiler.CreateChild(nameof(Collect));
        
        /// <summary>
        /// 收集构建设定文件类（收集类“子类”）
        /// </summary>
        private static readonly Profiler ms_CollectBuildSettingFileProfiler = ms_CollectProfiler.CreateChild("CollectBuildSettingFile");
        
        /// <summary>
        /// 收集依赖类（收集类“子类”）
        /// </summary>
        private static readonly Profiler ms_CollectDependencyProfiler = ms_CollectProfiler.CreateChild(nameof(CollectDependency));
        
        /// <summary>
        /// 收集包类（收集类“子类”）
        /// </summary>
        private static readonly Profiler ms_CollectBundleProfiler = ms_CollectProfiler.CreateChild(nameof(CollectBundle));
        
        /// <summary>
        /// 生成Manifest文件类（收集类“子类”）
        /// </summary>
        private static readonly Profiler ms_GenerateManifestProfiler = ms_CollectProfiler.CreateChild(nameof(GenerateManifest));
        
        /// <summary>
        /// 构建包类（分析类“子类”）
        /// </summary>
        private static readonly Profiler ms_BuildBundleProfiler = ms_BuildProfiler.CreateChild(nameof(BuildBundle));
        
        /// <summary>
        /// 清除包类（分析类“子类”）
        /// </summary>
        private static readonly Profiler ms_ClearBundleProfiler = ms_BuildProfiler.CreateChild(nameof(ClearAssetBundle));
        
        /// <summary>
        /// 构建ManifestBundle类（分析类“子类”）
        /// </summary>
        private static readonly Profiler ms_BuildManifestBundleProfiler = ms_BuildProfiler.CreateChild(nameof(BuildManifest));

#if UNITY_IOS
        private const string PLATFORM = "iOS";
#elif UNITY_ANDROID
        private const string PLATFORM = "Android";
#else
        private const string PLATFORM = "Windows";
#endif
        //bundle后缀
        public const string BUNDLE_SUFFIX = ".ab";
        public const string BUNDLE_MANIFEST_SUFFIX = ".manifest";
        //bundle描述文件名称
        public const string MANIFEST = "manifest";

        public static readonly ParallelOptions ParallelOptions = new ParallelOptions()
        {
            MaxDegreeOfParallelism = Environment.ProcessorCount * 2
        };

        //bundle打包Options
        public readonly static BuildAssetBundleOptions BuildAssetBundleOptions = BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.DeterministicAssetBundle | BuildAssetBundleOptions.StrictMode | BuildAssetBundleOptions.DisableLoadAssetByFileName | BuildAssetBundleOptions.DisableLoadAssetByFileNameWithExtension;

        /// <summary>
        /// 打包设置
        /// </summary>
        public static BuildSetting buildSetting { get; private set; }

        #region Path

        /// <summary>
        /// 打包配置
        /// </summary>
        public readonly static string BuildSettingPath = Path.GetFullPath("BuildSetting.xml").Replace("\\", "/");

        /// <summary>
        /// 临时目录,临时生成的文件都统一放在该目录
        /// </summary>
        public readonly static string TempPath = Path.GetFullPath(Path.Combine(Application.dataPath, "Temp")).Replace("\\", "/");

        /// <summary>
        /// 临时目录,临时文件的ab包都放在该文件夹，打包完成后会移除
        /// </summary>
        public readonly static string TempBuildPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../TempBuild")).Replace("\\", "/");

        /// <summary>
        /// 资源描述__文本
        /// </summary>
        public readonly static string ResourcePath_Text = $"{TempPath}/Resource.txt";

        /// <summary>
        /// 资源描述__二进制
        /// </summary>
        public static string ResourcePath_Binary = $"{TempPath}/Resource.bytes";

        /// <summary>
        /// Bundle描述__文本
        /// </summary>
        public readonly static string BundlePath_Text = $"{TempPath}/Bundle.txt";

        /// <summary>
        /// Bundle描述__二进制
        /// </summary>
        public readonly static string BundlePath_Binary = $"{TempPath}/Bundle.bytes";

        /// <summary>
        /// 资源依赖描述__文本
        /// </summary>
        public readonly static string DependencyPath_Text = $"{TempPath}/Dependency.txt";

        /// <summary>
        /// 资源依赖描述__文本
        /// </summary>
        public readonly static string DependencyPath_Binary = $"{TempPath}/Dependency.bytes";

        /// <summary>
        /// 打包目录
        /// </summary>
        public static string buildPath { get; set; }

        #endregion

        #region Build MenuItem

        [MenuItem("Tools/ResBuild/Windows")]
        public static void BuildWindows()
        {
            Build();
        }

        [MenuItem("Tools/ResBuild/Android")]
        public static void BuildAndroid()
        {
            Build();
        }

        [MenuItem("Tools/ResBuild/iOS")]
        public static void BuildIos()
        {
            Build();
        }

        #endregion

        /// <summary>
        /// 切换打包平台
        /// </summary>
        public static void SwitchPlatform()
        {
            string platform = PLATFORM;

            switch (platform)
            {
                // BuildTargetGroup表示平台大类，BuildTarget表示版本小类
                case "windows":
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
                    break;
                case "android":
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
                    break;
                case "ios":
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.iOS, BuildTarget.iOS);
                    break;
            }
        }

        /// <summary>
        /// 加载打包配置文件
        /// </summary>
        /// <param name="settingPath">打包配置路径</param>
        private static BuildSetting LoadSetting(string settingPath)
        {
            // 用自定义xml类解析xml文件
            buildSetting = XmlUtility.Read<BuildSetting>(settingPath);
            
            if (buildSetting == null)
            {
                throw new Exception($"Load buildSetting failed,SettingPath:{settingPath}.");
            }
            
            // 反序列化后初始化
            (buildSetting as ISupportInitialize)?.EndInit();

            // EndInit中有将buildRoot中的反斜杠替换为正斜杠，这里再替换一次
            buildPath = Path.GetFullPath(buildSetting.buildRoot).Replace("\\", "/");
            
            // 确保buildPath以斜杠结尾
            if (buildPath.Length > 0 && buildPath[buildPath.Length - 1] != '/')
            {
                buildPath += "/";
            }
            
            // 结尾添加平台名称
            buildPath += $"{PLATFORM}/";

            return buildSetting;
        }
        
        private static void Build()
        {
            // 打包Profiler开始
            ms_BuildProfiler.Start();
            
            ms_SwitchPlatformProfiler.Start();
            SwitchPlatform();
            ms_SwitchPlatformProfiler.Stop();

            ms_LoadBuildSettingProfiler.Start();
            buildSetting = LoadSetting(BuildSettingPath);
            ms_LoadBuildSettingProfiler.Stop();

            // 搜集bundle信息
            ms_CollectProfiler.Start();
            Dictionary<string, List<string>> bundleDic = Collect();
            ms_CollectProfiler.Stop();

            // 打包assetbundle
            ms_BuildBundleProfiler.Start();
            BuildBundle(bundleDic);
            ms_BuildBundleProfiler.Stop();

            // 清空多余文件
            ms_ClearBundleProfiler.Start();
            ClearAssetBundle(buildPath, bundleDic);
            ms_ClearBundleProfiler.Stop();

            // 把描述文件打包bundle
            ms_BuildManifestBundleProfiler.Start();
            BuildManifest();
            ms_BuildManifestBundleProfiler.Stop();

            EditorUtility.ClearProgressBar();

            ms_BuildProfiler.Stop();

            Debug.Log($"打包完成{ms_BuildProfiler}");
        }

        /// <summary>
        /// 搜集打包bundle的信息
        /// </summary>
        /// <returns></returns>

        private static Dictionary<string, List<string>> Collect()
        {
            // 获取所有在打包设置的文件列表
            ms_CollectBuildSettingFileProfiler.Start();
            HashSet<string> files = buildSetting.Collect();
            ms_CollectBuildSettingFileProfiler.Stop();

            // 搜集所有文件的依赖关系
            ms_CollectDependencyProfiler.Start();
            Dictionary<string, List<string>> dependencyDic = CollectDependency(files);
            ms_CollectDependencyProfiler.Stop();
            
            // 标记所有资源的信息
            Dictionary<string, EResourceType> assetDic = new Dictionary<string, EResourceType>();

            // dependencyDic中的key = files中的成员 + 每个成员各自的依赖
            
            // 被打包配置分析到的直接设置为Direct
            foreach (string url in files)
            {
                assetDic.Add(url, EResourceType.Direct);
            }

            // 依赖的资源标记为Dependency，已经存在的说明是Direct的资源
            foreach (string url in dependencyDic.Keys)
            {
                if (!assetDic.ContainsKey(url))
                {
                    assetDic.Add(url, EResourceType.Dependency);
                }
            }

            // 该字典保存bundle对应的资源集合
            ms_CollectBundleProfiler.Start();
            Dictionary<string, List<string>> bundleDic = CollectBundle(buildSetting, assetDic, dependencyDic);
            ms_CollectBundleProfiler.Stop();

            // 生成Manifest文件
            ms_GenerateManifestProfiler.Start();
            GenerateManifest(assetDic, bundleDic, dependencyDic);
            ms_GenerateManifestProfiler.Stop();

            return bundleDic;
        }

        /// <summary>
        /// 收集指定文件集合所有的依赖信息
        /// 通过迭代模拟递归，查找所有依赖项（包括依赖的依赖）
        /// </summary>
        /// <param name="files">文件集合</param>
        /// <returns>依赖信息</returns>
        private static Dictionary<string, List<string>> CollectDependency(ICollection<string> files)
        {
            float min = ms_GetDependencyProgress.x;
            float max = ms_GetDependencyProgress.y;

            // 依赖字典，键为资源路径，值为该资源的所有依赖项路径
            // 以下面的例子为例：键为Assets/Game/Common/Avatar.prefab，值为其所有依赖文件的路径
            Dictionary<string, List<string>> dependencyDic = new Dictionary<string, List<string>>();

            // 本来需要用递归写DFS来找所有依赖关系的，这里通过迭代来实现
            // 如何用迭代模拟递归：使用该动态列表，边遍历边添加依赖项
            List<string> fileList = new List<string>(files);

            #region files和fileList长啥样

            // files (HashSet<string>) 的内容(经过自定义规则已经过滤后的，仅作示例):
            // {
            //     "Assets/Game/Common/Avatar.prefab",
            //     "Assets/Game/Common/Icon.png",
            //     "Assets/Prefabs/UI/LoginPanel.prefab"
            // }
            // 则fileList长这样：
            // fileList = ["Assets/Game/Common/Avatar.prefab", "Assets/Game/Common/Icon.png", "Assets/Prefabs/UI/LoginPanel.prefab"]

            #endregion
            
            for (int i = 0; i < fileList.Count; i++)
            {
                string assetUrl = fileList[i];

                if (dependencyDic.ContainsKey(assetUrl))
                    continue;

                if (i % 10 == 0)
                {
                    //只能大概模拟进度
                    float progress = min + (max - min) * ((float)i / (files.Count * 3));
                    EditorUtility.DisplayProgressBar($"{nameof(CollectDependency)}", "搜集依赖信息", progress);
                }

                // 获取资源之间的依赖，这是计算AB包依赖的前提和基础：
                // 定义资源依赖数组
                string[] dependencies = AssetDatabase.GetDependencies(assetUrl, false);

                #region 依赖数组长啥样的（示例）
                
                /* 假设 assetUrl 是一个预制体 Assets/Prefabs/UI/LoginPanel.prefab 的路径。这个预制体上：
                    1. 挂载了一个脚本 LoginPanel.cs。
                    2. 有一个 Image 组件，引用了一张背景图 Assets/Textures/UI/background.png。
                    3. 有一个 Button 组件，引用了一个 SpriteState，其中包含了高亮图 Assets/Textures/UI/button_highlight.png。
                    4. 它的材质用到了一个自定义的Shader Assets/Shaders/MyUIShader.shader。
                    那么，dependencies 这个 string[] 数组的内容看起来就会是这样： 
                 * // dependencies 数组在内存中的样子
                    [
                      "Assets/Scripts/UI/LoginPanel.cs",
                      "Assets/Textures/UI/background.png",
                      "Assets/Textures/UI/button_highlight.png",
                      "Assets/Shaders/MyUIShader.shader"
                    ]
                 */
                
                #endregion
                
                // 依赖列表：过滤掉依赖数组中我们不要的东西，剩余的东西存入该列表中
                List<string> dependencyList = new List<string>(dependencies.Length);

                // 过滤掉不符合要求的asset
                for (int ii = 0; ii < dependencies.Length; ii++)
                {
                    string tempAssetUrl = dependencies[ii];
                    
                    // 传入文件名（包括路径），从中获取文件扩展名，然后全部转为小写
                    string extension = Path.GetExtension(tempAssetUrl).ToLower();
                    
                    // 不要脚本和DLL文件
                    if (string.IsNullOrEmpty(extension) || extension == ".cs" || extension == ".dll")
                        continue;
                    
                    // 符合要求的加入依赖列表中
                    dependencyList.Add(tempAssetUrl);
                    
                    // 添加依赖项到 fileList 中（动态列表实现递归，后续会遍历依赖项，查找依赖项的依赖项）
                    if (!fileList.Contains(tempAssetUrl))
                        fileList.Add(tempAssetUrl);

                    #region 加入依赖项的fileList，后三项为第三项的依赖项

                    // fileList = ["Assets/Game/Common/Avatar.prefab",
                    // "Assets/Game/Common/Icon.png",
                    // "Assets/Prefabs/UI/LoginPanel.prefab",
                    // "Assets/Textures/UI/background.png",
                    // "Assets/Textures/UI/button_highlight.png",
                    // "Assets/Shaders/MyUIShader.shader"]

                    #endregion
                }

                dependencyDic.Add(assetUrl, dependencyList);
            }

            return dependencyDic;

            #region dependencyDic长啥样

            // dependencyDic = {
            //     "Assets/Game/Common/Avatar.prefab" => [……],
            //     "Assets/Game/Common/Icon.png" => [……],
            //     "Assets/Prefabs/UI/LoginPanel.prefab" => ["Assets/Textures/UI/background.png", "Assets/Textures/UI/button_highlight.png", "Assets/Shaders/MyUIShader.shader"]
            // }

            #endregion
        }

        /// <summary>
        /// 搜集bundle对应的ab名字
        /// </summary>
        /// <param name="buildSetting"></param>
        /// <param name="assetDic">资源列表，key为资源路径（已经收集的文件名），value为资源类型</param>
        /// <param name="dependencyDic">资源依赖信息</param>
        /// <returns>bundle包信息（键为bundleName，值为bundleName对应的资源列表（应该被打包到该bundle包中的资源列表））</returns>
        private static Dictionary<string, List<string>> CollectBundle(BuildSetting buildSetting, Dictionary<string, EResourceType> assetDic, Dictionary<string, List<string>> dependencyDic)
        {
            float min = ms_CollectBundleInfoProgress.x;
            float max = ms_CollectBundleInfoProgress.y;

            EditorUtility.DisplayProgressBar($"{nameof(CollectBundle)}", "搜集bundle信息", min);

            // bundle字典，键为bundleName，值为资源列表
            Dictionary<string, List<string>> bundleDic = new Dictionary<string, List<string>>();
            
            // 外部资源
            List<string> notInRuleList = new List<string>();

            int index = 0;
            
            // 遍历资源字典，生成每个资源（assetDic的键）指定EResourceType（assetDic的值）的bundleName
            foreach (KeyValuePair<string, EResourceType> pair in assetDic)
            {
                index++;
                string assetUrl = pair.Key;
                string bundleName = buildSetting.GetBundleName(assetUrl, pair.Value);

                //没有bundleName的资源为外部资源
                if (bundleName == null)
                {
                    notInRuleList.Add(assetUrl);
                    continue;
                }

                List<string> list;
                
                // 每个bundleName对应一个资源列表
                // 不同的assetUrl可能得到相同的bundleName，此时跳过，但要把assetUrl加入到该assetUrl对应的list中
                if (!bundleDic.TryGetValue(bundleName, out list))
                {
                    list = new List<string>();
                    bundleDic.Add(bundleName, list);
                }

                list.Add(assetUrl);

                EditorUtility.DisplayProgressBar($"{nameof(CollectBundle)}", "搜集bundle信息", min + (max - min) * ((float)index / assetDic.Count));
            }

            //todo...  外部资源
            if (notInRuleList.Count > 0)
            {
                string massage = string.Empty;
                for (int i = 0; i < notInRuleList.Count; i++)
                {
                    massage += "\n" + notInRuleList[i];
                }
                EditorUtility.ClearProgressBar();
                throw new Exception($"资源不在打包规则,或者后缀不匹配！！！{massage}");
            }

            // 排序
            foreach (List<string> list in bundleDic.Values)
            {
                list.Sort();
            }

            return bundleDic;
        }

        /// <summary>
        /// 生成资源描述文件
        /// <param name="assetDic">资源列表</param>
        /// <param name="bundleDic">bundle包信息</param>
        /// <param name="dependencyDic">资源依赖信息</param>
        /// </summary>
        private static void GenerateManifest(Dictionary<string, EResourceType> assetDic, Dictionary<string, List<string>> bundleDic, Dictionary<string, List<string>> dependencyDic)
        {
            float min = ms_GenerateBuildInfoProgress.x;
            float max = ms_GenerateBuildInfoProgress.y;

            EditorUtility.DisplayProgressBar($"{nameof(GenerateManifest)}", "生成打包信息", min);

            // 生成临时存放文件的目录
            if (!Directory.Exists(TempPath))
                Directory.CreateDirectory(TempPath);

            // 资源映射id
            Dictionary<string, ushort> assetIdDic = new Dictionary<string, ushort>();

            #region 生成资源描述信息
            {
                // 删除资源描述文本文件
                if (File.Exists(ResourcePath_Text))
                    File.Delete(ResourcePath_Text);

                // 删除资源描述二进制文件
                if (File.Exists(ResourcePath_Binary))
                    File.Delete(ResourcePath_Binary);

                // 写入资源列表
                StringBuilder resourceSb = new StringBuilder();
                MemoryStream resourceMs = new MemoryStream();
                BinaryWriter resourceBw = new BinaryWriter(resourceMs);     // 转换出的所有二进制数据都写入resourceMs
                
                if (assetDic.Count > ushort.MaxValue)
                {
                    EditorUtility.ClearProgressBar();
                    throw new Exception($"资源个数超出{ushort.MaxValue}");
                }

                // 写入个数，方便到时候分配内存
                resourceBw.Write((ushort)assetDic.Count);       // 具体来说是转换成二进制流，写入到MemoryStream中，还未生成文件，一切都发生在内存中
                List<string> keys = new List<string>(assetDic.Keys);
                keys.Sort();

                for (ushort i = 0; i < keys.Count; i++)
                {
                    string assetUrl = keys[i];
                    // 资源
                    assetIdDic.Add(assetUrl, i);
                    resourceSb.AppendLine($"{i}\t{assetUrl}");
                    resourceBw.Write(assetUrl);
                }

                // 立刻把缓冲区里所有待处理的数据，全部写入到目标流resourceMs中
                resourceMs.Flush();
                
                // MemoryStream 的内部其实就是一个 byte[] 数组。GetBuffer() 方法会返回这个 内部数组的直接引用
                byte[] buffer = resourceMs.GetBuffer();
                
                // Close方法会做两件事：
                // 调用 Flush()，确保所有数据都被写入。
                // 关闭 BinaryWriter 和它所绑定的 MemoryStream (resourceMs)，释放它们占用的系统资源。
                resourceBw.Close();
                
                // 写入资源描述文本文件：
                // 写成txt的manifests文件（给程序员看）
                File.WriteAllText(ResourcePath_Text, resourceSb.ToString(), Encoding.UTF8);
                
                // 写成二进制（.byte文件）的manifests文件（给电脑看）
                File.WriteAllBytes(ResourcePath_Binary, buffer);
            }
            #endregion

            EditorUtility.DisplayProgressBar($"{nameof(GenerateManifest)}", "生成打包信息", min + (max - min) * 0.3f);

            #region 生成bundle描述信息
            {
                //删除bundle描述文本文件
                if (File.Exists(BundlePath_Text))
                    File.Delete(BundlePath_Text);

                //删除bundle描述二进制文件
                if (File.Exists(BundlePath_Binary))
                    File.Delete(BundlePath_Binary);

                //写入bundle信息
                StringBuilder bundleSb = new StringBuilder();
                MemoryStream bundleMs = new MemoryStream();
                BinaryWriter bundleBw = new BinaryWriter(bundleMs);

                // 写入bundle个数
                bundleBw.Write((ushort)bundleDic.Count);
                foreach (var kv in bundleDic)
                {
                    string bundleName = kv.Key;
                    List<string> assets = kv.Value;

                    // 写入bundle
                    bundleSb.AppendLine(bundleName);
                    bundleBw.Write(bundleName);

                    // 写入资源个数
                    bundleBw.Write((ushort)assets.Count);

                    for (int i = 0; i < assets.Count; i++)
                    {
                        string assetUrl = assets[i];
                        ushort assetId = assetIdDic[assetUrl];
                        bundleSb.AppendLine($"\t{assetUrl}");
                        // 写入资源id,用id替换字符串可以节省内存
                        bundleBw.Write(assetId);
                    }
                }

                bundleMs.Flush();
                byte[] buffer = bundleMs.GetBuffer();
                bundleBw.Close();
                //写入资源描述文本文件
                File.WriteAllText(BundlePath_Text, bundleSb.ToString(), Encoding.UTF8);
                File.WriteAllBytes(BundlePath_Binary, buffer);
            }
            #endregion

            EditorUtility.DisplayProgressBar($"{nameof(GenerateManifest)}", "生成打包信息", min + (max - min) * 0.8f);

            #region 生成资源依赖描述信息
            {
                //删除资源依赖描述文本文件
                if (File.Exists(DependencyPath_Text))
                    File.Delete(DependencyPath_Text);

                //删除资源依赖描述二进制文件
                if (File.Exists(DependencyPath_Binary))
                    File.Delete(DependencyPath_Binary);

                //写入资源依赖信息
                StringBuilder dependencySb = new StringBuilder();
                MemoryStream dependencyMs = new MemoryStream();
                BinaryWriter dependencyBw = new BinaryWriter(dependencyMs);

                //用于保存资源依赖链
                List<List<ushort>> dependencyList = new List<List<ushort>>();
                foreach (var kv in dependencyDic)
                {
                    List<string> dependencyAssets = kv.Value;

                    //依赖为0的不需要写入
                    if (dependencyAssets.Count == 0)
                        continue;

                    string assetUrl = kv.Key;

                    List<ushort> ids = new List<ushort>();
                    ids.Add(assetIdDic[assetUrl]);

                    string content = assetUrl;
                    for (int i = 0; i < dependencyAssets.Count; i++)
                    {
                        string dependencyAssetUrl = dependencyAssets[i];
                        content += $"\t{dependencyAssetUrl}";
                        ids.Add(assetIdDic[dependencyAssetUrl]);
                    }

                    dependencySb.AppendLine(content);

                    if (ids.Count > byte.MaxValue)
                    {
                        EditorUtility.ClearProgressBar();
                        throw new Exception($"资源{assetUrl}的依赖超出一个字节上限:{byte.MaxValue}");
                    }

                    dependencyList.Add(ids);
                }

                //写入依赖链个数
                dependencyBw.Write((ushort)dependencyList.Count);
                for (int i = 0; i < dependencyList.Count; i++)
                {
                    //写入资源数
                    List<ushort> ids = dependencyList[i];
                    dependencyBw.Write((ushort)ids.Count);
                    for (int ii = 0; ii < ids.Count; ii++)
                        dependencyBw.Write(ids[ii]);
                }

                dependencyMs.Flush();
                byte[] buffer = dependencyMs.GetBuffer();
                dependencyBw.Close();
                //写入资源依赖描述文本文件
                File.WriteAllText(DependencyPath_Text, dependencySb.ToString(), Encoding.UTF8);
                File.WriteAllBytes(DependencyPath_Binary, buffer);
            }
            #endregion


            AssetDatabase.Refresh();

            EditorUtility.DisplayProgressBar($"{nameof(GenerateManifest)}", "生成打包信息", max);

            EditorUtility.ClearProgressBar();
        }

        /// <summary>
        /// 打包AssetBundle
        /// <param name="assetDic">资源列表</param>
        /// <param name="bundleDic">bundle包信息（键为bundleName，值为bundleName对应的资源列表（应该被打包到该bundle包中的资源列表））</param>
        /// <param name="dependencyDic">资源依赖信息</param>
        /// </summary>
        private static AssetBundleManifest BuildBundle(Dictionary<string, List<string>> bundleDic)
        {
            float min = ms_BuildBundleProgress.x;
            float max = ms_BuildBundleProgress.y;

            EditorUtility.DisplayProgressBar($"{nameof(BuildBundle)}", "打包AssetBundle", min);

            if (!Directory.Exists(buildPath))
                Directory.CreateDirectory(buildPath);

            // BuildPipeline.BuildAssetBundles为打包方法
            // 各形参：1.要打包哪些资源 2.每个资源属于哪个包 3.打包选项是什么（比如用什么压缩算法） 4.输出到哪个文件夹
            // 生成unity版本的manifest文件（含了Unity自己分析出的所有包的依赖关系、CRC校验码等信息。）
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(buildPath, GetBuilds(bundleDic), BuildAssetBundleOptions, EditorUserBuildSettings.activeBuildTarget);

            EditorUtility.DisplayProgressBar($"{nameof(BuildBundle)}", "打包AssetBundle", max);

            return manifest;
        }

        /// <summary>
        /// 把Resource.bytes、bundle.bytes、Dependency.bytes 也打包成assetbundle
        /// 这些二进制文件就是自定义的manifest文件，把这些也打包成assetbundle
        /// </summary>
        private static void BuildManifest()
        {
            float min = ms_BuildManifestProgress.x;
            float max = ms_BuildManifestProgress.y;

            EditorUtility.DisplayProgressBar($"{nameof(BuildManifest)}", "将Manifest打包成AssetBundle", min);

            if (!Directory.Exists(TempBuildPath))
                Directory.CreateDirectory(TempBuildPath);

            string prefix = Application.dataPath.Replace("/Assets", "/").Replace("\\", "/");

            AssetBundleBuild manifest = new AssetBundleBuild();
            manifest.assetBundleName = $"{MANIFEST}{BUNDLE_SUFFIX}";
            manifest.assetNames = new string[3]
            {
                ResourcePath_Binary.Replace(prefix,""),
                BundlePath_Binary.Replace(prefix,""),
                DependencyPath_Binary.Replace(prefix,""),
            };

            EditorUtility.DisplayProgressBar($"{nameof(BuildManifest)}", "将Manifest打包成AssetBundle", min + (max - min) * 0.5f);

            AssetBundleManifest assetBundleManifest = BuildPipeline.BuildAssetBundles(TempBuildPath, new AssetBundleBuild[] { manifest }, BuildAssetBundleOptions, EditorUserBuildSettings.activeBuildTarget);

            //把文件copy到build目录
            if (assetBundleManifest)
            {
                string manifestFile = $"{TempBuildPath}/{MANIFEST}{BUNDLE_SUFFIX}";
                string target = $"{buildPath}/{MANIFEST}{BUNDLE_SUFFIX}";
                if (File.Exists(manifestFile))
                {
                    File.Copy(manifestFile, target);
                }
            }

            //删除临时目录
            if (Directory.Exists(TempBuildPath))
                Directory.Delete(TempBuildPath, true);

            EditorUtility.DisplayProgressBar($"{nameof(BuildManifest)}", "将Manifest打包成AssetBundle", max);
        }

        /// <summary>
        /// 获取所有需要打包的AssetBundleBuild
        /// 将我们自定义的 bundleDic 转换成Unity打包API认识的 AssetBundleBuild[] 格式。
        /// </summary>
        /// <param name="bundleTable">bunlde信息</param>
        /// <returns></returns>
        private static AssetBundleBuild[] GetBuilds(Dictionary<string, List<string>> bundleTable)
        {
            int index = 0;
            AssetBundleBuild[] assetBundleBuilds = new AssetBundleBuild[bundleTable.Count];
            foreach (KeyValuePair<string, List<string>> pair in bundleTable)
            {
                // 把字典中的信息写入AssetBundleBuild结构体中对应的字段
                assetBundleBuilds[index++] = new AssetBundleBuild()
                {
                    assetBundleName = pair.Key,     
                    assetNames = pair.Value.ToArray(),
                };
            }

            return assetBundleBuilds;
        }

        /// <summary>
        /// 清空多余的assetbundle
        /// 在每次打包成功后，进行一次“大扫除”，将本次打包不再需要的、上一次或更早之前遗留下来的AB包全部删除。
        /// </summary>
        /// <param name="path">打包路径</param>
        /// <param name="bundleDic"></param>
        private static void ClearAssetBundle(string path, Dictionary<string, List<string>> bundleDic)
        {
            float min = ms_ClearBundleProgress.x;
            float max = ms_ClearBundleProgress.y;

            EditorUtility.DisplayProgressBar($"{nameof(ClearAssetBundle)}", "清除多余的AssetBundle文件", min);

            // 获取打包路径下的所有文件
            List<string> fileList = GetFiles(path, null, null);
            
            // HashSet，查找和删除很快
            HashSet<string> fileSet = new HashSet<string>(fileList);

            // 根据bundleDic，从文件列表中移除所有需要打包的AB包和AB包的manifest文件
            foreach (string bundle in bundleDic.Keys)
            {
                fileSet.Remove($"{path}{bundle}");
                fileSet.Remove($"{path}{bundle}{BUNDLE_MANIFEST_SUFFIX}");
            }

            // 平台总Manifest文件和它对应的.manifest文件
            fileSet.Remove($"{path}{PLATFORM}");
            fileSet.Remove($"{path}{PLATFORM}{BUNDLE_MANIFEST_SUFFIX}");

            // 并行删除剩余的所有文件
            Parallel.ForEach(fileSet, ParallelOptions, File.Delete);

            EditorUtility.DisplayProgressBar($"{nameof(ClearAssetBundle)}", "清除多余的AssetBundle文件", max);
        }

        /// <summary>
        /// 获取指定路径的文件
        /// 收集所有指定后缀（后缀集合中的任意一个）的文件
        /// </summary>
        /// <param name="path">指定路径</param>
        /// <param name="prefix">前缀</param>
        /// <param name="suffixes">后缀集合</param>
        /// <returns>文件列表</returns>
        public static List<string> GetFiles(string path, string prefix, params string[] suffixes)
        {
            // 1. 获取 path 文件夹下所有文件（包括子文件夹）
            string[] files = Directory.GetFiles(path, $"*.*", SearchOption.AllDirectories);

            // 2. 准备存放结果的列表
            List<string> result = new List<string>(files.Length);

            // 3. 遍历每个文件
            for (int i = 0; i < files.Length; ++i)
            {
                // 4. 把反斜杠 \ 替换成正斜杠 /（统一路径格式）
                string file = files[i].Replace('\\', '/');

                // 5. 如果指定了前缀，检查文件路径是否以该前缀开头
                if (prefix != null && !file.StartsWith(prefix, StringComparison.InvariantCulture))
                {
                    continue; // 不匹配就跳过这个文件
                }

                // 6. 如果指定了后缀数组，检查文件是否以其中任意一个后缀结尾
                if (suffixes != null && suffixes.Length > 0)
                {
                    bool exist = false;

                    for (int ii = 0; ii < suffixes.Length; ii++)
                    {
                        string suffix = suffixes[ii];
                        if (file.EndsWith(suffix, StringComparison.InvariantCulture))
                        {
                            exist = true;
                            break; // 匹配任意一个就OK
                        }
                    }

                    if (!exist)
                        continue; // 一个后缀都不匹配就跳过
                }

                // 7. 所有条件都满足，加入结果列表
                result.Add(file);
            }

            return result;
        }
    }
}
