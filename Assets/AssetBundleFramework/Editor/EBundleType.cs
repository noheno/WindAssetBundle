namespace AssetBundleFramework
{
    /// <summary>
    /// 控制ab粒度
    /// </summary>
    public enum EBundleType
    {
        /// <summary>
        /// 以文件作为ab名字（最小粒度）
        /// 一个资产一个包。每个单独的资产文件都会被打包成一个独立的AssetBundle
        /// </summary>
        File,

        /// <summary>
        /// 以目录作为ab的名字
        /// 一个文件夹一个包。某个目录下的所有资产（根据实现，可能包含子目录）会被打包进一个 AssetBundle。
        /// </summary>
        Directory,

        /// <summary>
        /// 一个规则一个包
        /// 所有被这条 BuildItem 规则匹配到的资产，无论它们在哪个子文件夹，都会被打包进一个大的 AssetBundle。
        /// </summary>
        All
    }
}
