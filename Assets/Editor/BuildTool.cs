using System.IO;
using UnityEditor;
using UnityEngine;
using HybridCLR.Editor.Commands;

public static class BuildTool
{
    // 这个方法可以被 Unity 菜单调用，也可以被 Jenkins 命令行调用
    [MenuItem("Tools/OneKey Build Hotfix (For Jenkins)")]
    public static void BuildHotfix()
    {
        Debug.Log("--- [BuildTool] 开始自动化构建热更补丁 ---");

        // 1. 编译热更 DLL
        Debug.Log("[BuildTool] 步骤 1: 编译热更 DLL...");
        CompileDllCommand.CompileDllActiveBuildTarget();

        // 2. 处理 DLL 文件 (改名并移动到 Bundles 目录)
        string dllSourcePath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "HybridCLRData", "HotUpdateDlls", EditorUserBuildSettings.activeBuildTarget.ToString(), "HotUpdate.dll");
        string dllDestDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Bundles", "HotUpdate");
        string dllDestPath = Path.Combine(dllDestDir, "HotUpdate.dll.bytes");

        if (File.Exists(dllSourcePath))
        {
            if (!Directory.Exists(dllDestDir)) Directory.CreateDirectory(dllDestDir);
            File.Copy(dllSourcePath, dllDestPath, true);
            Debug.Log($"[BuildTool] 步骤 2: DLL 已成功发布至服务器目录: {dllDestPath}");
        }
        else
        {
            Debug.LogError($"[BuildTool] 错误: 未找到生成的 DLL 文件: {dllSourcePath}");
            return;
        }

        // 3. 刷新 xasset (这里调用 xasset 的打包逻辑)
        // 注意：xasset 的打包通常涉及多个步骤，这里我们先模拟刷新
        Debug.Log("[BuildTool] 步骤 3: 刷新资源版本 (模拟 xasset Build)...");
        // xasset.Editor.BuildScript.BuildBundles(); // 如果你想自动打 Bundle 可以取消注释

        Debug.Log("--- [BuildTool] 热更补丁构建完成！ ---");
        
        // 如果是 Jenkins 调用，我们可以强制保存并退出
        if (Application.isBatchMode)
        {
            EditorApplication.Exit(0);
        }
    }
}
