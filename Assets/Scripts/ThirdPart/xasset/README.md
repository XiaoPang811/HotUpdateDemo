# About

## What？

https://xasset.pro/docs/about

## What's news？

https://www.xasset.pro/docs/changes

## How to use?

https://www.xasset.pro/docs/getstarted

## License

https://www.xasset.pro/license

## Q&A Runtime

####Q1：热更的文件写入是如何操作的

A1：使用的是Unity的标准UnityWebRequest下载文件，使用的DownloadHandlerFile作为UWR的下载句柄，实现把网络文件下载到本地，使用的“Range”头信息实现了断点续传的功能

####Q2：如何把文件载入内存中的

A2：AB资源是通过【AssetBundle.LoadFromFileAsync】或【AssetBundle.LoadFromFile】接口加载，Scene资源是通过【SceneManager.LoadScene】或【SceneManager.LoadSceneAsync】加载，
其中，原始资源加载在免费版本中没有实现

####Q3：Xasset的AB资源如何处理依赖的

A3：Xasset自定义了ManifestBundle文件描述AB资源的依赖，在加载指定AB资源时会查询配置，当所有依赖和主包依次加载完毕后完成AB资源的加载

####Q4：Xasset的热更流程是什么

A4：
前提：总体上来看有三个抽象概念，Version，Build，Bundle/File, 依次是囊括关系，即Version > Build > Bundle/File, 
* Version是App资源版本信息文件，包括了打包的信息和Build的信息，储存在Version.json文件中
* Build是一个成体系的独立的资源包，成体系体现在资源在加载时处理的依赖只在本包查询，不会在其他包中查询。Build本质是一份资源清单（包括资源的版本信息和依赖信息及资源地址映射），储存在Json文件中
* Bundle/File是热更新真正热更的资源对象，实体就是AssetBundle资源或原生文件资源
流程：初始化本地版本信息（主要是Build的信息，包括本次更新前更新到本地的版本信息）-> 下载服务器的Version文件获取远端的各个Build信息-> 检查差异是否需要更新 -> 解析Build获取需要更显的散列文件-> 更新文件

####Q5：Xasset如何保证热更中断后重新热更的正确性的

A5：每次遍历检查清单的文件是否完整

## 项目打包潜规则说明

# 1, SpriteAtlas 打包相关

* 项目中已开启SpriteAtlas资源的IncludeInBuild属性自动设置，为了配合XAsset的加载依赖流程，打包时不会对SpriteAtlas类型的资源打包
* Unity的AB资源打包管线中，如果对一个SpriteAtlas资源中的子Sprite单独打包，AssetBundle中会含有SpriteAtlas的纹理，严重造成资源浪费
* 所以SpriteAtlas资源分组有以下规则：
    * SpriteAtlas的配置属性 IncludeInBuild 要设置为 False，否则会打包成BuildIn资源，造成资源浪费 （现在新创建的默认为False）
    * SpriteAtlas的ObjectsForPacking的列表元素有且只能是一个文件夹（文件夹下不能有子文件夹），不能是离散的Sprite对象列表（与XAsset打包相关）

