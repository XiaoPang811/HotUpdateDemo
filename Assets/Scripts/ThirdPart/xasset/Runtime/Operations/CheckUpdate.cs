using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace xasset
{
    /// <summary>
    ///     检查版本更新，先下载 versions.json 文件，同步后根据改文件记录的版本信息更新和下载清单文件。
    /// </summary>
    public sealed class CheckUpdate : Operation
    {
        private readonly List<BuildVersion> _changes = new List<BuildVersion>();
        private Download _download;
        private DownloadFiles downloadTask;
        private string _savePath;
        public string hash;
        public string url;

        /// <summary>
        ///     需要更新的大小
        /// </summary>
        public long downloadSize { get; private set; }

        /// <summary>
        ///     下载更新的内容。
        /// </summary>
        /// <returns></returns>
        public DownloadFiles DownloadAsync()
        {
            var infos = _changes.ConvertAll(input => Versions.GetDownloadInfo(input.file, input.hash, input.size,true,input.name));
            string[] sourceName = null;
            if (!string.IsNullOrEmpty(Versions.VersionAddSource))
            {
                sourceName = Versions.VersionAddSource.Split('|');
                if (infos != null && sourceName != null)
                {
                    bool isContain = false;
                    List<int> removeList = new List<int>();
                    for (int j = 0; j < infos.Count; j++)
                    {
                        // Debug.Log("DownloadAsync 远端资源  "+infos[j].name.ToLower());
                        for (int i = 0; i < sourceName.Length; i++)
                        {
                            if (string.IsNullOrEmpty(sourceName[i]))
                            {
                                continue;
                            }
                            if (infos[j].name.ToLower().Equals(sourceName[i].ToLower()))
                             {
                               isContain = true;
                               break;
                             }
                        }
                        if (!isContain)
                        {
                            Debug.Log("DownloadAsync  .." + infos[j].url.ToLower()+" 名字 "+infos[j].name.ToLower());
                            removeList.Insert(0,j);
                            //infos.RemoveAt(j);
                        }
                        isContain = false;
                    }
                    // foreach(var item in removeList){
                    //     infos.RemoveAt(item);
                    // }
                }
            }

            downloadTask = Versions.DownloadAsync( "", "Manifest",infos.ToArray());
            downloadTask.completed = operation => { ApplyChanges(); };
            return downloadTask;
        }
        /// <summary>
        /// 重新绑定 DownloadFiles   complete
        /// </summary>
        public void ReBindcompleted()
        {
            //if (downloadTask==null)
            //{
            //    return;
            //}
            //if (downloadTask.completed !=null)
            //{
            //    return;
            //}
            //Debug.Log("重新绑定回调");
            //downloadTask.completed = operation => { ApplyChanges(); };
        }
        /// <summary>
        ///     加载下载后的版本文件。
        /// </summary>
        private void ApplyChanges()
        {
            foreach (var version in _changes)
                // 加载没有加载且已经下载到本地的版本文件。
                if (Versions.Changed(version) && Versions.Exist(version))
                    Versions.LoadVersion(version);

            // 覆盖 versions.json 文件
            if (File.Exists(_savePath)) File.Copy(_savePath, Downloader.GetDownloadDataPath(Versions.Filename), true);

            _changes.Clear();
        }

        public override void Start()
        {
            base.Start();
            if (Versions.OfflineMode || Application.platform == RuntimePlatform.WebGLPlayer)
            {
                Finish();
                return;
            } 
            if (string.IsNullOrEmpty(url)) url = Downloader.GetDownloadURL(Versions.Filename); 
            // 先放到临时目录.
            _savePath = PathManager.GetTemporaryPath(Versions.Filename);
            if (File.Exists(_savePath)) File.Delete(_savePath);
            _download = Download.DownloadAsync(url, _savePath, null, 0, hash);
            Download.RetryEnabled = false;
        }

        protected override void Update()
        {
            if (status != OperationStatus.Processing) return;

            if (!_download.isDone) return;

            if (_download.status == DownloadStatus.Success)
            {
                downloadSize = 0;
                var versions = BuildVersions.Load(_savePath); 
                // 服务器版本高于本地版本才加载服务器的资源。
                if (versions.timestamp > Versions.Timestamp)
                    foreach (var item in versions.data)
                    {

                        Debug.Log("DownloadAsync version里面有的资源.." + item.name);
                        //  string[] sourceName = Versions.VersionAddSource.Split('|');
                        // bool inGame = false;
                        // foreach (var gameName in sourceName)
                        // {
                        //     if (gameName == item.name)
                        //     {
                        //         Debug.Log("当前资源 true。。"+gameName);
                        //         inGame = true;
                        //         break;
                        //     }
                        // }
                        //  Debug.Log("当前资源downloadSize 。。"+downloadSize);
                        if (Versions.Exist(item)) continue;
                        Debug.Log("DownloadAsync version  _changes里面有的资源.." + item.name);
                        // if (!inGame) continue;
                        downloadSize += item.size;
                        _changes.Add(item);
                    }
                Download.RetryEnabled = true;
                Finish();
            }
            else
            {
                Finish(_download.error);
            }
        }
    }
}