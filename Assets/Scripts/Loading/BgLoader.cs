using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using xasset;

public class BgLoader : MonoBehaviour
{
    // xasset 加载资源用的是“资源路径字符串”（通常是 Assets/xxx/xxx.prefab）
    [Tooltip("要加载的背景预制件的 xasset 路径")]
    [SerializeField] private string prefabPath = "Assets/Art/MainArt/Prefabs/Bg.prefab";

    [Header("First Package UI")]
    [Tooltip("整个加载界面的根 UI 对象，用于显示/隐藏")]
    [SerializeField] private GameObject firstPackageRoot;
    
    [Tooltip("你点击的“下一步/更新”按钮")]
    [SerializeField] private Button nextButton;
    
    [Tooltip("你点击的“清除缓存”按钮")]
    [SerializeField] private Button clearCacheButton;
    
    [Tooltip("你点击的“运行当前代码”按钮")]
    [SerializeField] private Button runCodeButton;
    
    [Tooltip("进度条的根 UI 对象，用于显示/隐藏")]
    [SerializeField] private GameObject progressRoot;
    
    [Tooltip("进度条的 UI 组件，用于显示下载进度")]
    [SerializeField] private Slider progressSlider;
    
    [Tooltip("进度条的文本显示，用于显示下载进度")]
    [SerializeField] private Text progressText;
    
    [Tooltip("你点击的“下一步/更新”按钮后，要加载的场景名称")]
    [SerializeField] private string nextSceneName;

    [Header("HotUpdate Settings")]
    [Tooltip("热更引导类，用于处理热更逻辑")]
    [SerializeField] private HotUpdateBootstrap hotUpdateBootstrap;

    private bool _requestedLoad;

    private void Awake()
    {
        if (nextButton != null)
        {
            nextButton.onClick.RemoveListener(RequestLoad);
            nextButton.onClick.AddListener(RequestLoad);
        }

        if (clearCacheButton != null)
        {
            clearCacheButton.onClick.RemoveListener(ClearCache);
            clearCacheButton.onClick.AddListener(ClearCache);
        }

        if (runCodeButton != null)
        {
            runCodeButton.onClick.RemoveListener(RunCurrentCode);
            runCodeButton.onClick.AddListener(RunCurrentCode);
        }
    }
    /// <summary>
    /// 启动加载流程
    /// </summary>
    public void RequestLoad()
    {
        _requestedLoad = true;
    }
    /// <summary>
    /// 运行热更代码。
    /// 核心 ：它不涉及下载，只负责执行当前内存中或磁盘上已有的热更代码
    /// </summary>
    public void RunCurrentCode()
    {
        if (hotUpdateBootstrap != null)
        {
            hotUpdateBootstrap.RunHotUpdateEntry();
        }
    }
    /// <summary>
    /// 清除本地下载缓存（persistentDataPath/Bundles）。
    /// 以及清除热更代码缓存（persistentDataPath）。
    /// </summary>
    public void ClearCache()
    {
        ///这是 xasset 提供的 API，用于删除 persistentDataPath 下的资源 Bundle。
        Versions.ClearAll();
        Debug.Log("[xasset] 已清除本地下载缓存（persistentDataPath/Bundles）。");
        
        if (hotUpdateBootstrap != null)
        {
            hotUpdateBootstrap.ClearHotfixCache();
        }
    }

    /// <summary>
    /// Unity 生命周期：Start 写成 IEnumerator 就是“协程 Start”，可以用 yield 等待异步操作完成。
    /// 这里做两件事：
    /// 1) 初始化 xasset 版本系统（读取 StreamingAssets 里的 versions.json 等）。
    /// 2) 按 prefabPath 异步加载并实例化一个预制件。
    /// </summary>
    private IEnumerator Start()
    {
        if (firstPackageRoot != null)
        {
            firstPackageRoot.SetActive(true);
        }

        SetProgressVisible(false);
        SetProgressValue(0f);
        SetButtonsVisible(true);
        //程序会在这里暂停，直到你点击“下一步/更新”按钮， _requestedLoad 变为 true ，它才会继续往下执行。
        yield return new WaitUntil(() => _requestedLoad);

        SetButtonsVisible(false);
        SetProgressVisible(true);
        SetProgressValue(0f);

        // Versions.Initialized 表示版本系统是否已初始化；未初始化就先初始化。
        if (!Versions.Initialized)
        {
            // yield return：等待 InitializeAsync 这个异步 Operation 执行完成。
            // 初始化版本系统。xasset 启动，读取本地 versions.json 等信息。

            
            yield return Versions.InitializeAsync();
        }

        SetProgressValue(0.05f);

        // 设置下载地址为本地 Python 服务器地址，注意末尾要有斜杠
        var urlRoot = "http://localhost:8080/Bundles/";
        Versions.SetUrl(urlRoot);

        // 检查并下载差异（若有）
        var check = Versions.CheckUpdateAsync();
        yield return check;
        if (check.status == OperationStatus.Failed)
        {
            Debug.LogError($"CheckUpdate failed: {check.error}");
            SetProgressVisible(false);
            SetButtonsVisible(true);
            //- 含义 ：相当于普通方法里的 return 。
            // 结果 ：直接杀掉这个协程，后面的代码（如下载、进入游戏）全都不跑了
            yield break;
        }
         // 如果有需要下载的资源
        if (check.downloadSize > 0)
        {
            var dl = check.DownloadAsync();// 开始下载
            /* 
                * 【匿名函数 / Lambda 表达式 知识点总结】
            * 
            * 1. 什么是匿名函数？
            *    - “匿名”即“没有名字”。它是一个临时的方法，不需要在类里专门写一个方法名。
            *    - 优点：逻辑直接写在调用处（原地），代码连贯，不需要起名字，随叫随到，干完就走。
            * 
            * 2. 语法拆解：d => { ... }
            *    - 左边 (d)：是输入参数。名字可以随便起（比如叫 data 也可以）。
            *    - 中间 (=>)：读作 "goes to"，意为“拿着左边的参数，去执行右边的逻辑”。
            *    - 右边 ({...})：是大括号里的代码块，即这个临时方法要执行的具体内容。
            * 
            * 3. 两种常见的“挂钩子”方式（订阅事件）：
            *    - 方式 A (+=)：用于原生 C# 事件（Event）。
            *      例如：dl.updated += d => { ... }; 
            *      意思是：“每当下载进度更新（updated）这个事件触发时，就执行右边的逻辑。”
            *    - 方式 B (.AddListener)：用于 Unity UI 事件（UnityEvent）。
            *      例如：button.onClick.AddListener(() => { ... });
            *      意思是：“每当按钮被点击，就执行右边的逻辑。”（括号为空 () 表示没有参数传过来）
            * 
            * 4. 底层逻辑：
            *    - 这是一种“合同/订阅”模式。左边（如 dl.updated）提供一个接口（钩子），
            *      右边（匿名函数）是你签下的执行合同。当条件触发（如下载中、按钮点下），
            *      框架会自动回头调用你写在右边的这段逻辑。
            * 
            * 5. 什么时候用？
            *    - 当某个逻辑只在这一处使用，且逻辑比较简短时，首选匿名函数，让代码更简洁。
                6.- () => ：表示这个“钩子”触发时， 不会 给你带任何数据包（就像按钮被点了，你只需要知道它被点了，不需要知道它是怎么被点的）。
                - d => ：表示这个“钩子”触发时， 会 给你带一个数据包 d （就像下载进度更新了，它必须带上“下载了多少”这个数据给你）。
            */
            dl.updated += d =>
            {
                if (d.totalSize <= 0)
                {
                    SetProgressValue(0.1f);
                    SetProgressText("下载中...");
                    return;
                }
                SetProgressValue(d.downloadedBytes * 1f / d.totalSize);
                SetProgressText($"{FormatBytes(d.downloadedBytes)}/{FormatBytes(d.totalSize)}");
            };
            yield return dl;
            if (dl.status == OperationStatus.Failed)
            {
                Debug.LogError($"Download failed: {dl.error}");
                SetProgressVisible(false);
                SetButtonsVisible(true);
                yield break;
            }
        }

        SetProgressValue(1f);
        if (check.downloadSize > 0)
        {
            SetProgressText($"{FormatBytes(check.downloadSize)}/{FormatBytes(check.downloadSize)}");
        }

        // --- 新增：资源更新完成后，执行代码热更下载并执行 ---
        if (hotUpdateBootstrap != null)
        {
            SetProgressText("正在下载热更代码...");
            // 使用 xasset 同样的 urlRoot (比如 http://localhost:8080)
            yield return hotUpdateBootstrap.DownloadHotfixDllAsync(urlRoot, p =>
            {
                SetProgressValue(p);
                SetProgressText($"下载代码中... {(p * 100):F0}%");
            });
            
            // 加载并运行 DLL
            hotUpdateBootstrap.RunHotUpdateEntry();
        }

        if (!string.IsNullOrEmpty(nextSceneName))
        {
            SceneManager.LoadScene(nextSceneName);
            yield break;
        }

        if (firstPackageRoot != null)
        {
            firstPackageRoot.SetActive(false);
        }
        SetProgressVisible(false);

        // InstantiateAsync：通过 xasset 异步“加载 + 实例化”指定路径的 GameObject 预制件。
        var op = InstantiateObject.InstantiateAsync(prefabPath);
        // 等待实例化完成
        yield return op;

        // op.status == Success 且 op.result != null 表示实例化成功
        if (op.status == OperationStatus.Success && op.result != null)
        {
            // 把实例化出来的对象挂到当前脚本所在节点下面（保持本地坐标不乱）
            ///11111
            op.result.transform.SetParent(transform, false);
        }
        else
        {
            // 失败时输出 xasset 给出的错误原因（比如找不到版本文件、找不到资源、bundle 加载失败等）
            Debug.LogError($"BgLoader load failed: {op.error}");
        }
    }

    private void SetButtonsVisible(bool visible)
    {
        if (nextButton != null)
        {
            nextButton.gameObject.SetActive(visible);
        }
        if (clearCacheButton != null)
        {
            clearCacheButton.gameObject.SetActive(visible);
        }
        if (runCodeButton != null)
        {
            runCodeButton.gameObject.SetActive(visible);
        }
    }

    private void SetProgressVisible(bool visible)
    {
        if (progressRoot != null)
        {
            progressRoot.SetActive(visible);
        }
        else if (progressSlider != null)
        {
            progressSlider.gameObject.SetActive(visible);
        }
    }

    private void SetProgressValue(float value)
    {
        if (progressSlider == null)
        {
            return;
        }
        progressSlider.value = Mathf.Clamp01(value);
    }

    private void SetProgressText(string value)
    {
        if (progressText == null)
        {
            return;
        }
        progressText.text = value ?? string.Empty;
    }

    private static string FormatBytes(long bytes)
    {
        const float kb = 1024f;
        const float mb = 1024f * 1024f;
        const float gb = 1024f * 1024f * 1024f;
        if (bytes >= gb) return $"{bytes / gb:0.##} GB";
        if (bytes >= mb) return $"{bytes / mb:0.##} MB";
        if (bytes >= kb) return $"{bytes / kb:0.##} KB";
        return $"{bytes} B";
    }
}
