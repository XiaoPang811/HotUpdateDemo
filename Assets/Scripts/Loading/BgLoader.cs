using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using xasset;

public class BgLoader : MonoBehaviour
{
    // xasset 加载资源用的是“资源路径字符串”（通常是 Assets/xxx/xxx.prefab）
    [SerializeField] private string prefabPath = "Assets/Art/MainArt/Prefabs/Bg.prefab";

    [Header("First Package UI")]
    [SerializeField] private GameObject firstPackageRoot;
    [SerializeField] private Button nextButton;
    [SerializeField] private Button clearCacheButton;
    [SerializeField] private GameObject progressRoot;
    [SerializeField] private Slider progressSlider;
    [SerializeField] private Text progressText;
    [SerializeField] private string nextSceneName;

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
    }

    public void RequestLoad()
    {
        _requestedLoad = true;
    }

    public void ClearCache()
    {
        Versions.ClearAll();
        Debug.Log("已清除本地下载缓存（persistentDataPath/Bundles）。");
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

        yield return new WaitUntil(() => _requestedLoad);

        SetButtonsVisible(false);
        SetProgressVisible(true);
        SetProgressValue(0f);

        // Versions.Initialized 表示版本系统是否已初始化；未初始化就先初始化。
        if (!Versions.Initialized)
        {
            // yield return：等待 InitializeAsync 这个异步 Operation 执行完成。
            yield return Versions.InitializeAsync();
        }

        SetProgressValue(0.05f);

        // 设置下载根地址为本机 Bundles 目录，用 file:// 模拟“服务器版本”
        var projectRoot = Directory.GetParent(Application.dataPath).FullName.Replace("\\", "/");
        var urlRoot = $"file:///{projectRoot}/Bundles/";
        Versions.SetUrl(urlRoot);

        // 检查并下载差异（若有）
        var check = Versions.CheckUpdateAsync();
        yield return check;
        if (check.status == OperationStatus.Failed)
        {
            Debug.LogError($"CheckUpdate failed: {check.error}");
            SetProgressVisible(false);
            SetButtonsVisible(true);
            yield break;
        }

        if (check.downloadSize > 0)
        {
            var dl = check.DownloadAsync();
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
