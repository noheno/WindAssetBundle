using UnityEngine;
using AssetBundleFramework;
using System.IO;
using System.Threading.Tasks;

public class Test_Await_Async : MonoBehaviour
{
    private string PrefixPath { get; set; }
    private string Platform { get; set; }

    private void Start()
    {
        Platform = GetPlatform();
        // 路径拆解：
        // 1. Path.Combine会智能拼接路径，从A出发，到达B（相对路径）
        // 2. Application.dataPath为Asset文件夹路径，（这里的绝对路径为E:\GameDev\Projects\WindAssetBundle\Assets）
        // 3. .. 代表 “上一级目录”，而../../ 则代表 “上两级目录”。（这里的绝对路径为E:\GameDev\Projects\AssetBundle）
        // 4. \\ 是转义字符，其实就是 \，这里是把反斜杠替换为正斜杠 （全平台统一）
        // 5. 加上平台目录
        PrefixPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../AssetBundle")).Replace("\\", "/");
        PrefixPath += $"/{Platform}";
        
        ResourceManager.instance.Initialize(GetPlatform(), GetFileUrl, false, 0);

        Initialize();
    }

    private async void Initialize()
    {
        ResourceAwaiter uiRootAwaiter = ResourceManager.instance.LoadWithAwaiter("Assets/AssetBundle/UI/UIRoot.prefab");
        await uiRootAwaiter;
        uiRootAwaiter.GetResult().Instantiate();

        Transform uiParent = GameObject.Find("Canvas").transform;

        ResourceAwaiter testUiResource = ResourceManager.instance.LoadWithAwaiter("Assets/AssetBundle/UI/TestUI.prefab");
        await testUiResource;
        testUiResource.GetResult().Instantiate(uiParent, false);
    }

    private string GetPlatform()
    {
        switch (Application.platform)
        {
            case RuntimePlatform.WindowsEditor:
            case RuntimePlatform.WindowsPlayer:
                return "Windows";
            case RuntimePlatform.Android:
                return "Android";
            case RuntimePlatform.IPhonePlayer:
                return "iOS";
            default:
                throw new System.Exception($"未支持的平台:{Application.platform}");
        }
    }

    private string GetFileUrl(string assetUrl)
    {
        return $"{PrefixPath}/{assetUrl}";  // 即 return PrefixPath + “/” + assetUrl
    }

    private void Update()
    {
        ResourceManager.instance.Update();
    }

    private void LateUpdate()
    {
        ResourceManager.instance.LateUpdate();
    }
}
