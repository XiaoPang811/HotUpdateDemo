using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Networking;

public class HotUpdateBootstrap : MonoBehaviour
{
    [SerializeField] private string hotUpdateAssemblyName = "HotUpdate";
    [SerializeField] private string entryTypeName = "HotUpdate.HotUpdateEntry";
    [SerializeField] private string entryMethodName = "Hello";
    [SerializeField] private string hotfixSubDir = "HotUpdate";
    [SerializeField] private string hotfixFileName = "HotUpdate.dll.bytes";

    public bool IsDownloadFinished { get; private set; }

    // --- 进阶优化：将反射找到的方法缓存为委托 ---
    // 因为 HotUpdateEntry.Hello 返回的是 string，且没有参数，所以用 Func<string>
    private Func<string> _cachedHelloFunc;

    public void RunHotUpdateEntry()
    {
        // 如果已经缓存了委托，直接运行，性能提升几十倍！
        if (_cachedHelloFunc != null)
        {
            Debug.Log("<color=cyan>[HotUpdate] 使用缓存的委托运行（高性能）</color>");
            string fastResult = _cachedHelloFunc();
            Debug.Log($"<color=yellow>HotUpdate (Fast) result: {fastResult}</color>");
            return;
        }

        Debug.Log("--- [HotUpdate] 首次运行，开始执行反射并转为委托 ---");
        
        byte[] dllBytes = LoadDllBytes();
        Assembly asm = null;

        if (dllBytes != null && dllBytes.Length > 0)
        {
            // 只要找到了文件（无论是缓存还是首包），就通过 Assembly.Load 加载
            asm = Assembly.Load(dllBytes);
        }
        else
        {
#if UNITY_EDITOR
            // 只有找不到文件时，才尝试从编辑器内存里找
            asm = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, hotUpdateAssemblyName, StringComparison.Ordinal));
#endif
        }

        if (asm == null)
        {
            Debug.LogError($"[HotUpdate] 无法加载程序集: {hotUpdateAssemblyName}");
            return;
        }

        var type = asm.GetType(entryTypeName, false);
        if (type == null)
        {
            Debug.LogError($"HotUpdate entry type not found: {entryTypeName}");
            return;
        }

        var method = type.GetMethod(entryMethodName, BindingFlags.Public | BindingFlags.Static);
        if (method == null)
        {
            Debug.LogError($"HotUpdate entry method not found: {entryMethodName}");
            return;
        }

        // --- 核心改动：反射转委托 ---
        // 1. 原来的反射直接调用（已隐藏并备注）
        /*
        var result = method.Invoke(null, null);
        Debug.Log($"<color=yellow>HotUpdate call result: {result}</color>");
        */

        // 2. 将 MethodInfo 转换为 Func<string> 委托并缓存
        _cachedHelloFunc = (Func<string>)Delegate.CreateDelegate(typeof(Func<string>), method);
        
        // 3. 运行新创建的委托
        string result = _cachedHelloFunc();
        Debug.Log($"<color=yellow>HotUpdate (First Time) result: {result}</color>");
    }

    /// <summary>
    /// 当下载了新 DLL 或清除了缓存时，必须清理委托缓存，否则它会一直指向旧的代码
    /// </summary>
    private void ClearDelegateCache()
    {
        _cachedHelloFunc = null;
        Debug.Log("[HotUpdate] 已清理委托缓存，下次运行将重新加载 DLL");
    }

    /// <summary>
    /// 从缓存或首包目录加载 DLL 字节数组
    /// </summary>
    /// <returns>热更 DLL 字节数组，或 null 如果未找到</returns>
    private byte[] LoadDllBytes()
    {
        // 1. 优先从热更缓存目录读取（persistentDataPath）
        var cacheDir = Path.Combine(Application.persistentDataPath, hotfixSubDir);
        var cachePath = Path.Combine(cacheDir, hotfixFileName);
        if (File.Exists(cachePath))
        {
            Debug.Log($"[HotUpdate] 从缓存读取 DLL: {cachePath}");
            return File.ReadAllBytes(cachePath);
        }

        // 2. 备选：从首包目录读取（StreamingAssets）
        var streamPath = Path.Combine(Application.streamingAssetsPath, hotfixSubDir);
        var streamFile = Path.Combine(streamPath, hotfixFileName);
        if (File.Exists(streamFile))
        {
            Debug.Log($"[HotUpdate] 从首包读取 DLL: {streamFile}");
            return File.ReadAllBytes(streamFile);
        }
        return null;
    }

    /// <summary>
    /// 真实的 HTTP 下载逻辑，支持进度回调
    /// </summary>
    public IEnumerator DownloadHotfixDllAsync(string serverUrl, Action<float> onProgress = null)
    {
        ClearDelegateCache(); // 核心：下载新 DLL 前，必须先让旧的委托失效
        IsDownloadFinished = false;
        var downloadUrl = $"{serverUrl}/{hotfixSubDir}/{hotfixFileName}";
        var dstDir = Path.Combine(Application.persistentDataPath, hotfixSubDir);
        var dstPath = Path.Combine(dstDir, hotfixFileName);

        Debug.Log($"[HotUpdate] 开始从网络下载 DLL: {downloadUrl}");

        using (var request = UnityWebRequest.Get(downloadUrl))
        {
            var op = request.SendWebRequest();
            while (!op.isDone)
            {
                onProgress?.Invoke(request.downloadProgress);
                yield return null;
            }

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"[HotUpdate] DLL 下载失败: {request.error}");
            }
            else
            {
                if (!Directory.Exists(dstDir)) Directory.CreateDirectory(dstDir);
                File.WriteAllBytes(dstPath, request.downloadHandler.data);
                Debug.Log($"[HotUpdate] DLL 下载并保存成功: {dstPath}");
                IsDownloadFinished = true;
            }
        }
    }

    /// <summary>
    /// 清除热更代码缓存（persistentDataPath）
    /// </summary>
    public void ClearHotfixCache()
    {
        ClearDelegateCache(); // 核心：清理缓存前，先让委托失效
        var dir = Path.Combine(Application.persistentDataPath, hotfixSubDir);
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, true);
            Debug.Log($"[HotUpdate] 已清理热更代码缓存: {dir}");
        }
    }
}
