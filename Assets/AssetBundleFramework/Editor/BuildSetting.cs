using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Xml.Serialization;
using UnityEditor;
using UnityEngine;

namespace AssetBundleFramework
{
    /// <summary>
    /// 打包设置，每个BuildSetting类对应一个xml文件
    /// </summary>
    public class BuildSetting : ISupportInitialize
    {
        [DisplayName("项目名称")]
        [XmlAttribute("ProjectName")]
        public string projectName { get; set; }

        [DisplayName("后缀列表")]
        [XmlAttribute("SuffixList")]
        public List<string> suffixList { get; set; } = new List<string>();

        [DisplayName("打包文件的目标文件夹")]     // 在inpector中显示的名称
        [XmlAttribute("BuildRoot")]     // C#对象<-> XML（表示即可以把 C# 对象的属性保存成 XML 的属性，即写，也可以把XML的属性保存成C#对象的属性，即读）
        public string buildRoot { get; set; }

        [DisplayName("打包选项")]
        [XmlElement("BuildItem")]       // XML元素（XML属性只能存单个值）每个元素名称为BuildItem
        public List<BuildItem> items { get; set; } = new List<BuildItem>();

        [XmlIgnore]     // 忽略此字段，不序列化
        public Dictionary<string, BuildItem> itemDic = new Dictionary<string, BuildItem>();

        public void BeginInit()
        {
        }

        /// <summary>
        /// 初始化结束（第二段初始化）
        /// 1. 格式化路径，将反斜杠替换为正斜杠
        /// 2. 检查资源路径是否存在
        /// 3. 检查后缀是否为空，将处理好的后缀加入到后缀列表中（后续匹配用）
        /// 4. 检查资源路径是否重复
        /// </summary>
        /// <exception cref="Exception"></exception>
        public void EndInit()
        {
            // 格式化路径，将反斜杠替换为正斜杠
            buildRoot = Path.GetFullPath(buildRoot).Replace("\\", "/");

            itemDic.Clear();

            for (int i = 0; i < items.Count; i++)
            {
                BuildItem buildItem = items[i];

                // 如果是目录打包或者规则打包，需要检查目录是否存在
                if (buildItem.bundleType == EBundleType.All || buildItem.bundleType == EBundleType.Directory)
                {
                    if (!Directory.Exists(buildItem.assetPath))
                    {
                        throw new Exception($"不存在资源路径:{buildItem.assetPath}");
                    }
                }

                // 处理后缀：1. 按'|'分割后缀，存入数组 2. 移除字符串首尾的空白字符
                string[] prefixes = buildItem.suffix.Split('|');    // 分割后缀，存入数组
                // 每个分割出来的后缀，移除首尾的空白字符，判断是否为空，不为空则加入到后缀列表中
                for (int ii = 0; ii < prefixes.Length; ii++)
                {
                    // 移除字符串首尾的空白字符
                    string prefix = prefixes[ii].Trim();
                    // 如果后缀为空，跳过
                    if (!string.IsNullOrEmpty(prefix))
                        // 处理好的后缀加入到后缀列表中
                        buildItem.suffixes.Add(prefix);
                }

                // 检查资源路径是否重复
                if (itemDic.ContainsKey(buildItem.assetPath))
                {
                    throw new Exception($"重复的资源路径:{buildItem.assetPath}");
                }
                
                // 加入字典，键为资源路径，值为buildItem
                itemDic.Add(buildItem.assetPath, buildItem);
            }
        }

        /// <summary>
        /// 获取xml文件中每个BuildItem需要打包的文件列表
        /// 遍历所有BuildItem，收集指定文件：指定路径，指定EResourceType，指定后缀
        /// 最小收集粒度是文件夹，若本路径下有文件夹，则忽略该文件夹的文件（该文件夹下的文件单独收集）
        /// </summary>
        /// <returns>文件列表</returns>
        public HashSet<string> Collect()
        {
            float min = Builder.collectRuleFileProgress.x;
            float max = Builder.collectRuleFileProgress.y;

            // 显示总进度条，设定标题，具体信息和进度值（该子任务的进度值映射总进度条的0~20%）
            EditorUtility.DisplayProgressBar($"{nameof(Collect)}", "搜集打包规则资源", min);

            // 双层for循环遍历所有BuildItem，对比每个BuildItem的资源路径是否是其他BuildItem的资源路径的前缀
            for (int i = 0; i < items.Count; i++)
            {
                BuildItem buildItem_i = items[i];

                // 如果不是直接打包，跳过
                if (buildItem_i.resourceType != EResourceType.Direct)
                    continue;

                buildItem_i.ignorePaths.Clear();
                for (int j = 0; j < items.Count; j++)
                {
                    BuildItem buildItem_j = items[j];
                    if (i != j && buildItem_j.resourceType == EResourceType.Direct)
                    {
                        if (buildItem_j.assetPath.StartsWith(buildItem_i.assetPath, StringComparison.InvariantCulture))
                        {
                            // 例如：items[j]的assetPath为A/B，items[i]的assetPath为A/B/C
                            // 则items[j]的assetPath为items[i]的assetPath的前缀，需要忽略items[j]的assetPath
                            // 把items[j]的assetPath加入到items[i]的ignorePaths中
                            buildItem_i.ignorePaths.Add(buildItem_j.assetPath);
                        }
                    }
                }
            }

            //存储被规则分析到的所有文件
            HashSet<string> files = new HashSet<string>();

            // 例子：规则i的assetPath（目录）为A/B，tempFiles会获取该目录下的所有文件
            // 规则j的assetPath（目录）为A/B/C，tempFiles会获取该目录下的所有文件
            
            // 双层for循环遍历所有BuildItem，只获取A/B目录下的所有文件，排除A/B/C目录下的文件
            for (int i = 0; i < items.Count; i++)
            {
                BuildItem buildItem = items[i];

                // 显示总进度条，进度值映射公式：(当前进度值-最小进度值)/(最大进度值-最小进度值)
                EditorUtility.DisplayProgressBar($"{nameof(Collect)}", "搜集打包规则资源", min + (max - min) * ((float)i / (items.Count - 1)));

                // 同上
                if (buildItem.resourceType != EResourceType.Direct)
                    continue;

                // 获取buildItem中assetPath目录下的所有文件（后缀名必须是buildItem中指定的后缀）
                List<string> tempFiles = Builder.GetFiles(buildItem.assetPath, null, buildItem.suffixes.ToArray());
                
                // 遍历buildItem中assetPath目录下的所有文件，过滤被忽略的文件
                for (int j = 0; j < tempFiles.Count; j++)
                {
                    string file = tempFiles[j];

                    // 过滤被忽略的
                    if (IsIgnore(buildItem.ignorePaths, file))
                        continue;

                    // 其余加入到文件列表中
                    files.Add(file);
                }

                // 更新总进度条
                EditorUtility.DisplayProgressBar($"{nameof(Collect)}", "搜集打包设置资源", (float)(i + 1) / items.Count);
            }

            return files;
        }

        /// <summary>
        /// 文件是否在忽略列表
        /// </summary>
        /// <param name="ignoreList">忽略路径列表</param>
        /// <param name="file">文件路径</param>
        /// <returns></returns>
        public bool IsIgnore(List<string> ignoreList, string file)
        {
            for (int i = 0; i < ignoreList.Count; i++)
            {
                string ignorePath = ignoreList[i];
                if (string.IsNullOrEmpty(ignorePath))
                    continue;
                if (file.StartsWith(ignorePath, StringComparison.InvariantCulture))
                    return true;    // 如果文件的路径是以“忽略清单”中任何一个路径开头的，就返回 true
            }

            return false;
        }

        /// <summary>
        /// 通过资源路径获取最匹配的BuildItem规则
        /// 返回路径最长的（最下面的目录）
        /// </summary>
        /// <param name="assetUrl">资源路径</param>
        /// <returns>打包选项</returns>
        public BuildItem GetBuildItem(string assetUrl)
        {
            BuildItem item = null;
            for (int i = 0; i < items.Count; ++i)
            {
                BuildItem tempItem = items[i];
                // 前面是否匹配
                if (assetUrl.StartsWith(tempItem.assetPath, StringComparison.InvariantCulture))
                {
                    // 找到优先级最高的Rule,路径越长说明优先级越高
                    if (item == null || item.assetPath.Length < tempItem.assetPath.Length)
                    {
                        item = tempItem;
                    }
                }
            }

            return item;
        }

        /// <summary>
        /// 获取BundleName
        /// </summary>
        /// <param name="assetUrl">资源路径</param>
        /// <param name="resourceType">资源类型</param>
        /// <returns>BundleName</returns>
        public string GetBundleName(string assetUrl, EResourceType resourceType)
        {
            BuildItem buildItem = GetBuildItem(assetUrl);

            if (buildItem == null)
            {
                return null;
            }

            string name;

            // 如果是依赖类型，一定要匹配后缀
            if (buildItem.resourceType == EResourceType.Dependency)
            {
                // 提取文件扩展名（后缀名），转小写
                string extension = Path.GetExtension(assetUrl).ToLower();
                bool exist = false;
                // 查看是否在后缀列表中
                for (int i = 0; i < buildItem.suffixes.Count; i++)
                {
                    if (buildItem.suffixes[i] == extension)
                    {
                        exist = true;
                    }
                }

                if (!exist)
                {
                    return null;
                }
            }

            switch (buildItem.bundleType)
            {
                // 所有资源都打包到一个Bundle中，同样使用assetPath来命名
                case EBundleType.All:
                    name = buildItem.assetPath;
                    if (buildItem.assetPath[buildItem.assetPath.Length - 1] == '/')
                        name = buildItem.assetPath.Substring(0, buildItem.assetPath.Length - 1);
                    name = $"{name}{Builder.BUNDLE_SUFFIX}".ToLowerInvariant();
                    break;
                // 一个目录一个包：规则中定义的目录路径作为BundleName
                case EBundleType.Directory:
                    name = $"{assetUrl.Substring(0, assetUrl.LastIndexOf('/'))}{Builder.BUNDLE_SUFFIX}".ToLowerInvariant();
                    break;
                // 直接使用assetUrl(资源自己的路径)作为基础来命名。每个资源都会有自己的BundleName。
                case EBundleType.File:
                    name = $"{assetUrl}{Builder.BUNDLE_SUFFIX}".ToLowerInvariant();
                    break;
                default:
                    throw new Exception($"无法获取{assetUrl}的BundleName");
            }

            buildItem.Count += 1;

            return name;
        }

        public static BuildSetting Create(string file)
        {
            BuildSetting buildSetting = new BuildSetting();
            XmlUtility.Save(file, buildSetting);
            return buildSetting;
        }

        public void Save()
        {
            XmlUtility.Save(Builder.BuildSettingPath, this);
        }

        /// <summary>
        /// 删除
        /// </summary>
        /// <param name="index"></param>
        public void RemoveRule(int index)
        {
            if (items == null || items.Count <= index)
                return;

            items.RemoveAt(index);

            Save();
        }


        /// <summary>
        /// 添加规则
        /// </summary>
        /// <param name="path">路径</param>
        /// <param name="rule">规则</param>
        /// <param name="suffix">后缀</param>
        public void AddRule(string path, EBundleType rule, SearchOption searchOption)
        {
            if (string.IsNullOrEmpty(path))
            {
                Debug.LogError("添加的规则路径不能为空!!");
                return;
            }

            if (!Directory.Exists(path))
            {
                Debug.LogError($"不存在路径:{path}!!");
                return;
            }

            if (GetBuildItem(path) != null)
            {
                Debug.LogError($"该规则已经存在:{path}!!");
                return;
            }

            BuildItem ruleEntry = new BuildItem { assetPath = path, bundleType = rule };
            items.Add(ruleEntry);

            Save();
        }

        public void AddRule(BuildItem item)
        {
            if (string.IsNullOrEmpty(item.assetPath))
            {
                Debug.LogError("添加的规则路径不能为空!!");
                return;
            }

            if (!Directory.Exists(item.assetPath))
            {
                Debug.LogError($"不存在路径:{item.assetPath}!!");
                return;
            }

            if (GetBuildItem(item.assetPath) != null)
            {
                Debug.LogError($"该规则已经存在:{item.assetPath}!!");
                return;
            }

            items.Add(item);
            Save();
        }

        public void AddSuffix(string suffix)
        {
            if (suffixList.Contains(suffix))
            {
                Debug.LogError("重复后缀");
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                BuildItem item = items[i];
            }

            suffixList.Add(suffix);
            Save();
        }

        public void RemoveSuffix(int index)
        {
            if (suffixList.Count <= index)
                return;

            suffixList.RemoveAt(index);

            for (int i = 0; i < items.Count; i++)
            {
                BuildItem item = items[i];

                item.suffix = string.Empty;

                for (int idx = 0; idx < suffixList.Count; idx++)
                {
                    if (!string.IsNullOrEmpty(item.suffix))
                        item.suffix = item.suffix + "|" + suffixList[idx];
                    else
                        item.suffix = item.suffix + suffixList[idx];
                }
            }
        }
    }
}