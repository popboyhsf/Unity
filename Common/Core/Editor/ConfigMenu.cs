using System.IO;
using UnityEngine;
using UnityEditor;

[InitializeOnLoad]
public static class ConfigMenu
{
    public static void Load<T>() where T : ScriptableObject //SerializedScriptableObject
    {
        var type       = typeof(T);
        var configPath = $"Assets/Game/DataBase/{type.Name}.asset";
        var directory  = Path.GetDirectoryName(configPath);
        if (!string.IsNullOrEmpty(directory) && !AssetDatabase.IsValidFolder(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (!File.Exists(configPath))
        {
            var obj = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(obj, configPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        var asset = AssetDatabase.LoadAssetAtPath(configPath, type);
        AssetDatabase.OpenAsset(asset);
    }

    
    [MenuItem("Tools/Database/资源映射表")]
    public static void LoadGirlsModeInfo()
    {
        //Load<ResourceMapTable>();
    }

    /**
     #if UNITY_EDITOR

    [Button("保存", ButtonSizes.Medium)]
    private void Save()
    {
        AssetDatabase.SaveAssets();
    }
    #endif
     */
}
