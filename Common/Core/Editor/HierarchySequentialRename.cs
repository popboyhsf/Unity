using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class HierarchySequentialRename
{
    private const string MenuPath = "GameObject/YuanJi/Rename/按层级顺序命名（从1开始）";

    [MenuItem(MenuPath, false, 30)]
    private static void RenameSelectedObjects()
    {
        GameObject[] selectedObjects = Array.FindAll(
            Selection.gameObjects,
            gameObject => !EditorUtility.IsPersistent(gameObject) && gameObject.scene.IsValid());

        Array.Sort(selectedObjects, CompareHierarchyOrder);

        Undo.RecordObjects(selectedObjects, "按层级顺序命名");

        HashSet<Scene> changedScenes = new HashSet<Scene>();
        for (int i = 0; i < selectedObjects.Length; i++)
        {
            selectedObjects[i].name = (i + 1).ToString();
            changedScenes.Add(selectedObjects[i].scene);
        }

        foreach (Scene scene in changedScenes)
        {
            EditorSceneManager.MarkSceneDirty(scene);
        }
    }

    [MenuItem(MenuPath, true)]
    private static bool ValidateRenameSelectedObjects()
    {
        return Array.Exists(
            Selection.gameObjects,
            gameObject => !EditorUtility.IsPersistent(gameObject) && gameObject.scene.IsValid());
    }

    private static int CompareHierarchyOrder(GameObject left, GameObject right)
    {
        int sceneOrderComparison = GetSceneOrder(left.scene).CompareTo(GetSceneOrder(right.scene));
        if (sceneOrderComparison != 0)
        {
            return sceneOrderComparison;
        }

        int[] leftPath = GetSiblingIndexPath(left.transform);
        int[] rightPath = GetSiblingIndexPath(right.transform);
        int sharedDepth = Math.Min(leftPath.Length, rightPath.Length);

        for (int i = 0; i < sharedDepth; i++)
        {
            int siblingComparison = leftPath[i].CompareTo(rightPath[i]);
            if (siblingComparison != 0)
            {
                return siblingComparison;
            }
        }

        return leftPath.Length.CompareTo(rightPath.Length);
    }

    private static int GetSceneOrder(Scene scene)
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            if (SceneManager.GetSceneAt(i) == scene)
            {
                return i;
            }
        }

        return int.MaxValue;
    }

    private static int[] GetSiblingIndexPath(Transform transform)
    {
        List<int> path = new List<int>();
        Transform current = transform;

        while (current != null)
        {
            path.Add(current.GetSiblingIndex());
            current = current.parent;
        }

        path.Reverse();
        return path.ToArray();
    }
}
