using System.Collections.Generic;
using System.ComponentModel;
using System.Xml.Serialization;

namespace AssetBundleFramework
{
    /// <summary>
    /// 每种需要打包的资源对应的规则
    /// xml文件中：表示为每一行对应一个规则，即一个BuildItem
    /// </summary>
    public class BuildItem
    {
        [DisplayName("资源路径")]
        [XmlAttribute("AssetPath")]
        public string assetPath { get; set; }

        [DisplayName("资源类型")]
        [XmlAttribute("ResourceType")]
        public EResourceType resourceType { get; set; } = EResourceType.Direct;

        [DisplayName("ab粒度类型")]
        [XmlAttribute("BundleType")]
        public EBundleType bundleType { get; set; } = EBundleType.File;

        [DisplayName("资源后缀")]
        [XmlAttribute("Suffix")]
        public string suffix { get; set; } = ".prefab";

        [XmlIgnore]
        public List<string> ignorePaths { get; set; } = new List<string>();

        [XmlIgnore]
        public List<string> suffixes { get; set; } = new List<string>();

        /// <summary>
        /// 匹配该打包设置的个数
        /// 某条规则的Count是0 ——说明这条规则可能写错了，或者对应的资源不存在，它是一条“死规则”。
        /// 某条规则的Count远超预期——可能说明规则写得太宽泛，包含了不该包含的资源。
        /// </summary>
        [XmlIgnore]
        public int Count { get; set; }
    }
}
