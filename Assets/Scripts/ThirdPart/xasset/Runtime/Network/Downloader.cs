using System;
using System.Diagnostics;
using UnityEngine;
using System.Collections;
using System.Collections.Generic;
namespace xasset
{
    /// <summary>
    ///     下载器，集中管理下载地址和处理下载组件的更新业务。
    /// </summary>
    [DisallowMultipleComponent]
    public class Downloader : MonoBehaviour
    {
        [Tooltip("资源下载地址，指向平台目录的父目录")] [SerializeField]
        private string downloadURL = "http://127.0.0.1/Bundles/";

        [Tooltip("最大并发下载数量")] [SerializeField] [Range(1, 10)]
        public static uint maxDownloads = 5;

        [Tooltip("最大自修复异常次数")] [SerializeField] [Range(0, 5)]
        private int maxRetryTimes = 3;

        /// <summary>
        ///     自定义下载地址
        /// </summary>
        public static Func<string, string> CustomDownloader { get; set; }

        /// <summary>
        ///     基本下载地址，需要指向平台资源目录的上层
        /// </summary>
        public static string DownloadURL { get; set; }

        /// <summary>
        ///     下载数据目录，所有使用 <see cref="GetDownloadURL" /> 下载的文件默认保存在此目录
        /// </summary>
        public static string DownloadDataPath { get; private set; }

        public static Downloader Instance { get; set; }
        private static int DownTime = 1;
        private void Awake()
        {
            Instance = this;
            DownloadURL = downloadURL;
            DownloadDataPath = $"{Application.persistentDataPath}/{Utility.buildPath}";
            DontDestroyOnLoad(gameObject);
        }
        public void DownLoadListener(DownloadFiles download, string downType,string GroupName)
        {
            StartCoroutine(DownLoad(download, downType,GroupName));
        }

        public IEnumerator DownLoad(DownloadFiles downloadAsync, string downType,string GroupName)
        {
            UnityEngine.Debug.Log("开始下载");
            yield return downloadAsync;
            if (downloadAsync.status == OperationStatus.Failed && downType == "Manifest")
            {
                // 重试下载，内部实现是只针对下载失败的部分。
                UnityEngine.Debug.Log("尝试重新下载" + DownTime);
                if (DownTime <= 3)
                {
                    yield return new WaitForSeconds(1);
                    downloadAsync.Retry();
                    StartCoroutine(DownLoad(downloadAsync, downType, GroupName));
                    DownTime += DownTime;
                }
                else
                {
                    DownTime = 1;
                    Versions.DownLoadComplete("Fail", downloadAsync, downType,GroupName);
                    yield return 0;
                }
            }
            else if (downloadAsync.status == OperationStatus.Success)
            {
                if (downType == "Manifest")
                {
                    UnityEngine.Debug.Log("下载清单完成");

                }
                else if (downType == "DownLoadContent")
                {
                    UnityEngine.Debug.Log("下载内容完成");
                    // Versions.DownLoadComplete("Success", downloadAsync, downType,GroupName);
                }
            }
        }

        private void Update()
        {
            DebugUpdate();
            Download.UpdateAll();
        }

        private void OnDestroy()
        {
            Download.ClearAllDownloads();
        }

        [Conditional("UNITY_EDITOR")]
        private void DebugUpdate()
        {
            Download.MaxDownloads = maxDownloads;
            Download.MaxRetryTimes = maxRetryTimes;
        }

        /// <summary>
        ///     获取指定文件相对下载目录的路径，默认会自动创建目录
        /// </summary>
        /// <param name="file">指定的文件的文件名</param>
        /// <returns>指定文件相对下载目录的路径</returns>
        public static string GetDownloadDataPath(string file)
        {
            var path = $"{DownloadDataPath}/{file}";
            Utility.CreateDirectoryIfNecessary(path);
            return path;
        }

        /// <summary>
        ///     获取指定文件的下载地址
        /// </summary>
        /// <param name="file">指定的文件的文件名</param>
        /// <returns>指定文件的下载地址</returns>
        public static string GetDownloadURL(string file)
        {
            UnityEngine.Debug.Log("GetDownloadURL" + file);
            if (CustomDownloader == null)
            {
                return $"{DownloadURL}{PathManager.PlatformName}/{file}";
            }

            var url = CustomDownloader(file);
            return !string.IsNullOrEmpty(url) ? url : $"{DownloadURL}{PathManager.PlatformName}/{file}";
        }

        [RuntimeInitializeOnLoadMethod]
        private static void InitializeOnLoad()
        {
            var downloader = FindObjectOfType<Downloader>();
            if (downloader != null)
            {
                return;
            }
            new GameObject("Downloader").AddComponent<Downloader>();
        }
    }
}