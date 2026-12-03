using System.IO;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

// A small entry point so the actual tool can stay outside Assets, in ReleaseTool.
[InitializeOnLoad]
public static class ReleaseToolInstaller
{
    private static AddRequest request;

    static ReleaseToolInstaller()
    {
        EditorApplication.delayCall += InstallIfNeeded;
    }

    [MenuItem("Tools/Release Tool/安装或重新连接本地工具")]
    public static void InstallIfNeeded()
    {
        if (request != null || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!File.Exists("ReleaseTool/UnityPackage/package.json")) return;
        if (File.ReadAllText("Packages/manifest.json").Contains("file:../ReleaseTool/UnityPackage")) return;
        request = Client.Add("file:../ReleaseTool/UnityPackage");
        EditorApplication.update += Poll;
    }

    private static void Poll()
    {
        if (request == null || !request.IsCompleted) return;
        EditorApplication.update -= Poll;
        if (request.Status == StatusCode.Success)
            Debug.Log("[ReleaseTool] 已连接本地工具。菜单：Tools > Release Tool > 正式与测试配置。");
        else
            Debug.LogError("[ReleaseTool] 安装失败：" + request.Error.message);
        request = null;
    }
}
