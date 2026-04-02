using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace xasset
{
    public class Download : CustomYieldInstruction
    {
        /// <summary>
        ///     等待下载的队列
        /// </summary>
        private static readonly Queue<Download> Prepared = new Queue<Download>();

        /// <summary>
        ///     下载中的队列，通过 <see cref="MaxDownloads" />> 控制并发数量
        /// </summary>
        private static readonly List<Download> Progressing = new List<Download>();

        /// <summary>
        ///     下载失败的队列，在 <see cref="Progressing" /> 处理完后，会自动添加到 Prepared 中重新下载。
        /// </summary>
        private static readonly Queue<Download> Errors = new Queue<Download>();

        /// <summary>
        ///     下载缓存，防止重复下载
        /// </summary>
        private static readonly Dictionary<string, Download> Cache = new Dictionary<string, Download>();

        private static float _lastSampleTime;
        private static long _lastTotalDownloadedBytes;
        private static int _retryTimes;

        public static Action onFailed;
        private long _bandWidth;

        private long _lastDownloadedBytes;


        private UnityWebRequest _request;

        private Download()
        {
            status = DownloadStatus.Wait;
            downloadedBytes = 0;
        }

        public static bool RetryEnabled { get; set; } = true;

        /// <summary>
        ///     最大并行下载数量
        /// </summary>
        public static uint MaxDownloads { get; set; } = 10;

        /// <summary>
        ///     获取当前下载的总带宽，可以用来显示速度
        /// </summary>
        public static long TotalBandwidth { get; private set; }

        /// <summary>
        ///     当前是否有下载任务
        /// </summary>
        public static bool Working => Progressing.Count > 0;

        /// <summary>
        ///     当前总下载的字节数
        /// </summary>
        public static long TotalDownloadedBytes
        {
            get
            {
                var value = 0L;
                foreach (var item in Cache) value += item.Value.downloadedBytes;

                return value;
            }
        }

        /// <summary>
        ///     当前总下载大小
        /// </summary>
        public static long TotalSize
        {
            get
            {
                var value = 0L;
                foreach (var item in Cache) value += item.Value.info.size;

                return value;
            }
        }

        /// <summary>
        ///     自动重启下载的次数
        /// </summary>
        public static int MaxRetryTimes { get; set; } = 3;

        public DownloadInfo info { get; private set; }
        public DownloadStatus status { get; private set; }
        public string error { get; private set; }
        public Action<Download> completed { get; set; }
        public Action<Download> updated { get; set; } = null;

        public bool isDone => status == DownloadStatus.Failed || status == DownloadStatus.Success || status == DownloadStatus.Canceled;

        public float progress => info.size > 0 ? downloadedBytes * 1f / info.size : 0f;

        public long downloadedBytes { get; private set; }
        
        public long startDownloadedBytes { get; private set; }

        public override bool keepWaiting => !isDone;

        public static void ClearAllDownloads()
        {
            foreach (var download in Progressing) download.Cancel();

            Prepared.Clear();
            Progressing.Clear();
            Cache.Clear();
            Errors.Clear();
        }

        public static Download DownloadAsync(string url, string savePath, Action<Download> completed = null,
            long size = 0, string hash = null)
        {
            return DownloadAsync(new DownloadInfo
            {
                url = url,
                savePath = savePath,
                hash = hash,
                size = size
            }, completed);
        }

        public static Download DownloadAsync(DownloadInfo info, Action<Download> completed = null)
        {
            if (!Cache.TryGetValue(info.url, out var download))
            {
                download = new Download
                {
                    info = info
                };
                Prepared.Enqueue(download);
                Cache.Add(info.url, download);
            }
            else
            {
                Logger.W("Download url {0} already exist.", info.url);
            }
            if (completed != null) download.completed += completed;
            if (Progressing.Count == 0) BeganSample();
            return download;
        }

        private static void OnDownloaded(Download download)
        {
            download.Complete();
            if (download.status == DownloadStatus.Failed)
            {
                if (RetryEnabled) Errors.Enqueue(download);
                Logger.E("Unable to download {0} with error {1}", download.info.url, download.error);
            }
            else
            {
                if (download.status == DownloadStatus.Success) Logger.I("Success to download {0}", download.info.url);
                Cache.Remove(download.info.url);
            }

            if (Working || Errors.Count == 0) return;

            if (!RetryEnabled)
            {
                onFailed?.Invoke();
                return;
            }

            if (_retryTimes >= MaxRetryTimes)
            {
                _retryTimes = 0;
                onFailed?.Invoke();
                return;
            }

            Retry();
        }

        public static void Retry()
        {
            Cache.Clear();
            while (Errors.Count > 0)
            {
                var item = Errors.Dequeue();
                item.OnRetry();
                Cache[item.info.url] = item;
            }

            _retryTimes++;
            BeganSample();
        }

        public static void UpdateAll()
        {
            while ((Prepared.Count > 0 && Progressing.Count < MaxDownloads) || MaxDownloads == 0)
            {
                var download = Prepared.Dequeue();
                download.Start();
                Progressing.Add(download);
            }

            if (Progressing.Count <= 0) return;

            for (var index = 0; index < Progressing.Count; index++)
            {
                var download = Progressing[index];
                download.Update();

                if (!download.isDone) continue;
                Progressing.RemoveAt(index);
                index--;
                OnDownloaded(download);
            }
        }

        public static void Retry(Download download)
        {
            download.OnRetry();
        }

        private void OnRetry()
        {
            Prepared.Enqueue(this);
            status = DownloadStatus.Wait;
            Dispose();
            Start();
        }

        public void UnPause()
        {
            OnRetry();
        }

        public void Pause()
        {
            Cancel();
        }

        public void Cancel()
        {
            error = "User Cancel.";
            status = DownloadStatus.Canceled;
            Dispose();
        }

        private void Complete()
        {
            if (completed == null) return;
            completed.Invoke(this);
            completed = null;
        }

        private void Update()
        {
            if (status != DownloadStatus.Progressing) return;

            downloadedBytes = (long) _request.downloadedBytes;
            OnReceiveData(downloadedBytes - _lastDownloadedBytes);
            _lastDownloadedBytes = downloadedBytes;
            updated?.Invoke(this);
            if (!_request.isDone) return;
            error = _request.error;
            Dispose();

            if (status == DownloadStatus.Canceled) return;

            CheckResult();
        }

        private void CheckResult()
        {
            if (!string.IsNullOrEmpty(error))
            {
                status = DownloadStatus.Failed;
                return;
            }

            var file = new FileInfo(info.savePath);
            if (!file.Exists)
            {
                error = "File not found.";
                status = DownloadStatus.Failed;
                return;
            }

            if (info.size > 0 && file.Length != info.size)
            {
                error = $"Download lenght {file.Length} mismatch to {info.size}";
                status = DownloadStatus.Failed;
                return;
            }

            if (string.IsNullOrEmpty(info.hash))
            {
                status = DownloadStatus.Success;
                return;
            }

            if (info.encryption)
            {
                using (var reader = new BinaryReader(File.OpenRead(info.savePath)))
                {
                    var hash = reader.ReadString();
                    var size = reader.ReadInt64();
                    if (size == info.size)
                    {
                        var stream = reader.BaseStream;
                        if (Utility.ComputeHash(stream) != hash)
                        {
                            error = $"Download hash {hash} mismatch to {info.hash}";
                            status = DownloadStatus.Failed;
                        }
                    }
                    else
                    {
                        error = $"Download size {size} mismatch to {info.size}";
                        status = DownloadStatus.Failed;
                    }
                }
            }
            else
            {
                var hash = Utility.ComputeHash(info.savePath);
                if (info.hash != hash)
                {
                    error = $"Download hash {hash} mismatch to {info.hash}";
                    status = DownloadStatus.Failed;
                }
            }

            if (status == DownloadStatus.Failed)
            {
                if (File.Exists(info.savePath)) File.Delete(info.savePath);
            }
            else
            {
                status = DownloadStatus.Success;
            }
        }

        private void Dispose()
        {
            if (_request == null) return;
            _request.Abort();
            _request.Dispose();
            _request = null;
        }

        private void Start()
        {
            if (status != DownloadStatus.Wait) return;
            Logger.I("Start download {0}", info.url);
            status = DownloadStatus.Progressing;

            // 获取文件长度。
            if (info.size == 0)
            {
                var header = UnityWebRequest.Head(info.url);
                header.SendWebRequest();
                while (!header.isDone)
                {
                }

                if (string.IsNullOrEmpty(header.error))
                {
                    const string key = "Content-Length";
                    var value = header.GetResponseHeader(key);
                    long.TryParse(value, out info.size);
                }
            }

            var file = new FileInfo(info.savePath);
            _request = UnityWebRequest.Get(info.url);
            _request.timeout = 0;
            _request.certificateHandler = new UnityCertificateHandler();
            startDownloadedBytes = 0;
            if (file.Exists && file.Length > 0)
            {
                startDownloadedBytes = file.Length;
#if UNITY_2019_4_OR_NEWER
                _request.downloadHandler = new DownloadHandlerFile(info.savePath, true);
                _request.SetRequestHeader("Range", $"bytes={file.Length}-");
#else
                _request.downloadHandler = new DownloadHandlerFile(info.savePath);
#endif
            }
            else
            {
                file.Delete();
                _request.downloadHandler = new DownloadHandlerFile(info.savePath);
            }

            Utility.CreateDirectoryIfNecessary(info.savePath);

            _request.disposeDownloadHandlerOnDispose = true;
            _request.disposeCertificateHandlerOnDispose = true;
            _request.disposeUploadHandlerOnDispose = true;
            _request.SendWebRequest();
        }

        public static void OnReceiveData(long dataLength)
        {
            _lastTotalDownloadedBytes += dataLength;
            var elapsed = Time.realtimeSinceStartup - _lastSampleTime;
            if (!(elapsed >= 1f)) return;
            TotalBandwidth = (long) (_lastTotalDownloadedBytes * 1f / elapsed); 
            BeganSample();
        }

        private static void BeganSample()
        {
            _lastTotalDownloadedBytes = 0;
            _lastSampleTime = Time.realtimeSinceStartup;
        }
    }

    public class UnityCertificateHandler : CertificateHandler
    {
        protected override bool ValidateCertificate(byte[] certificateData)
        {
            return true;
        }
    }
}
