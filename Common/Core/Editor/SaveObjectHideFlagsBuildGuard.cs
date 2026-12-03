using System.Collections.Generic;
using System.IO;
using CarterGames.Assets.SaveManager;
using UnityEditor;
using UnityEngine;

public class SaveObjectHideFlagsCheckTool : EditorWindow
{
    private const string MenuPath = "Tools/YuanJi/SaveObject HideFlags 检测工具";
    private const string BadHideFlagsLine = "m_ObjectHideFlags: 52";
    private const string FixedHideFlagsLine = "m_ObjectHideFlags: 0";

    private readonly List<string> issueAssetPaths = new List<string>();
    private Vector2 scrollPosition;

    [MenuItem(MenuPath)]
    private static void OpenWindow()
    {
        SaveObjectHideFlagsCheckTool window = GetWindow<SaveObjectHideFlagsCheckTool>("SaveObject HideFlags");
        window.minSize = new Vector2(620f, 360f);
        window.Scan();
        window.Show();
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("SaveObject m_ObjectHideFlags 检测", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("检测所有继承 SaveObject 的资源，查找 YAML 中 m_ObjectHideFlags 被标记为 52 的 asset。", MessageType.Info);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("检测", GUILayout.Height(28f)))
        {
            Scan();
        }

        using (new EditorGUI.DisabledScope(issueAssetPaths.Count <= 0))
        {
            if (GUILayout.Button("一键修复", GUILayout.Height(28f)))
            {
                FixAll();
            }
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space();
        EditorGUILayout.LabelField($"问题数量: {issueAssetPaths.Count}");

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
        if (issueAssetPaths.Count <= 0)
        {
            EditorGUILayout.HelpBox("未发现 m_ObjectHideFlags 为 52 的 SaveObject 资源。", MessageType.None);
        }
        else
        {
            foreach (string assetPath in issueAssetPaths)
            {
                DrawIssueRow(assetPath);
            }
        }
        EditorGUILayout.EndScrollView();
    }

    private void DrawIssueRow(string assetPath)
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
        EditorGUILayout.SelectableLabel(assetPath, GUILayout.Height(EditorGUIUtility.singleLineHeight));

        if (GUILayout.Button("选中", GUILayout.Width(56f)))
        {
            Object asset = AssetDatabase.LoadAssetAtPath<Object>(assetPath);
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
        }

        if (GUILayout.Button("修复", GUILayout.Width(56f)))
        {
            if (FixAsset(assetPath))
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            Scan();
        }
        EditorGUILayout.EndHorizontal();
    }

    private void Scan()
    {
        issueAssetPaths.Clear();

        string[] guids = AssetDatabase.FindAssets($"t:{nameof(SaveObject)}");
        foreach (string guid in guids)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guid);
            SaveObject saveObject = AssetDatabase.LoadAssetAtPath<SaveObject>(assetPath);
            if (saveObject == null)
            {
                continue;
            }

            if (!AssetYamlContains(assetPath, BadHideFlagsLine))
            {
                continue;
            }

            issueAssetPaths.Add(assetPath);
        }

        Repaint();
    }

    private void FixAll()
    {
        if (issueAssetPaths.Count <= 0)
        {
            return;
        }

        List<string> pathsToFix = new List<string>(issueAssetPaths);
        int fixedCount = 0;

        foreach (string assetPath in pathsToFix)
        {
            if (FixAsset(assetPath))
            {
                fixedCount++;
            }
        }

        AssetDatabase.Refresh();
        AssetDatabase.SaveAssets();
        Scan();
        EditorUtility.DisplayDialog("SaveObject HideFlags 修复", $"修复完成，处理资源数量: {fixedCount}", "OK");
    }

    private static bool FixAsset(string assetPath)
    {
        SaveObject saveObject = AssetDatabase.LoadAssetAtPath<SaveObject>(assetPath);
        if (saveObject == null)
        {
            return false;
        }

        bool changed = false;
        if (saveObject.hideFlags == (HideFlags)52)
        {
            saveObject.hideFlags = HideFlags.None;
            EditorUtility.SetDirty(saveObject);
            changed = true;
        }

        string fullPath = GetFullPath(assetPath);
        if (File.Exists(fullPath))
        {
            string yaml = File.ReadAllText(fullPath);
            if (yaml.Contains(BadHideFlagsLine))
            {
                File.WriteAllText(fullPath, yaml.Replace(BadHideFlagsLine, FixedHideFlagsLine));
                changed = true;
            }
        }

        if (changed)
        {
            AssetDatabase.ImportAsset(assetPath);
        }

        return changed;
    }

    private static bool AssetYamlContains(string assetPath, string text)
    {
        string fullPath = GetFullPath(assetPath);
        return File.Exists(fullPath) && File.ReadAllText(fullPath).Contains(text);
    }

    private static string GetFullPath(string assetPath)
    {
        return Path.Combine(Directory.GetCurrentDirectory(), assetPath);
    }
}
