using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Quiblo.Editor
{
    internal sealed class QuibloXcodePatchWindow : EditorWindow
    {
        [SerializeField] private string original, updated, lastZip;
        [SerializeField] private bool useExisting;

        [MenuItem("Tools/Xcode/导出 Xcode 增量替换包")]
        private static void Open() => GetWindow<QuibloXcodePatchWindow>("Quiblo · Xcode 替换包");

        private void OnEnable()
        {
            minSize = new Vector2(510, 235);
            if (string.IsNullOrEmpty(original) && Directory.Exists("Builds/Quiblo"))
                original = Path.GetFullPath("Builds/Quiblo");
        }

        private static string Folder(string label, string path)
        {
            EditorGUILayout.BeginHorizontal();
            path = EditorGUILayout.TextField(label, path ?? "");
            if (GUILayout.Button("选择…", GUILayout.Width(56)))
            {
                var selected = EditorUtility.OpenFolderPanel(label, path ?? "", "");
                if (!string.IsNullOrEmpty(selected)) path = selected;
            }
            EditorGUILayout.EndHorizontal();
            return path;
        }

        private void OnGUI()
        {
            EditorGUILayout.HelpBox("基准选上次发给 Mac 的 Unity 原始导出目录。完成一次覆盖后，下次选本次的新版导出作为基准。", MessageType.Info);
            original = Folder("旧版 Xcode 工程", original);
            useExisting = EditorGUILayout.ToggleLeft("已有新版 Xcode 工程，直接比较两个导出", useExisting);
            if (useExisting) updated = Folder("新版 Xcode 工程", updated);
            else EditorGUILayout.LabelField("将从当前 Unity 项目导出新版，保存在 Builds/QuibloPatchExports。", EditorStyles.wordWrappedLabel);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer))
            {
                if (GUILayout.Button("生成增量 ZIP", GUILayout.Height(30))) Export();
            }
            EditorGUILayout.HelpBox("Mac 上先解压 ZIP，再运行 Apply.command，选择包含 Unity-iPhone.xcodeproj 的目录。工具逐文件合并并检查冲突。", MessageType.None);
            if (File.Exists(lastZip) && GUILayout.Button("显示上次生成的 ZIP")) EditorUtility.RevealInFinder(lastZip);
        }

        private void Export()
        {
            try
            {
                QuibloXcodePatch.ValidateExport(original);
                if (useExisting) QuibloXcodePatch.ValidateExport(updated);
                var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                var zip = EditorUtility.SaveFilePanel("保存 Xcode 替换包", Path.GetFullPath("Builds"), "Quiblo-XcodePatch-" + stamp, "zip");
                if (string.IsNullOrEmpty(zip)) return;
                if (!useExisting)
                {
                    updated = Path.GetFullPath(Path.Combine("Builds/QuibloPatchExports", stamp));
                    QuibloXcodePatch.CheckLocations(original, updated, zip);
                    if (Directory.Exists(updated)) throw new IOException("新版导出目录已存在，请稍后重试。");
                    BuildCurrent(updated);
                }
                EditorUtility.DisplayProgressBar("Quiblo", "正在校验导出并压缩有变化的文件…", .5f);
                int count = QuibloXcodePatch.Create(original, updated, zip);
                lastZip = zip;
                EditorUtility.DisplayDialog("替换包已生成", $"变更文件数 {count}\nZIP  {zip}\n本次新版基准  {updated}", "确定");
            }
            catch (Exception e)
            {
                Debug.LogError("Quiblo Xcode 替换包：" + e.Message);
                EditorUtility.DisplayDialog("替换包未生成", e.Message, "确定");
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        private static void BuildCurrent(string output)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.iOS ||
                !BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS))
                throw new InvalidOperationException("请在 Build Profiles 中激活 iOS，或选择已导出的新版 Xcode 工程。");
            BuildReport report;
            var profile = BuildProfile.GetActiveBuildProfile();
            if (profile != null)
                report = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions { buildProfile = profile, locationPathName = output });
            else
            {
                var options = BuildOptions.None;
                if (EditorUserBuildSettings.development)
                {
                    options |= BuildOptions.Development;
                    if (EditorUserBuildSettings.allowDebugging) options |= BuildOptions.AllowDebugging;
                    if (EditorUserBuildSettings.connectProfiler) options |= BuildOptions.ConnectWithProfiler;
                    if (EditorUserBuildSettings.buildWithDeepProfilingSupport) options |= BuildOptions.EnableDeepProfilingSupport;
                }
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    target = BuildTarget.iOS, locationPathName = output, options = options,
                    scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray()
                });
            }
            if (report == null || report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Unity iOS 导出未成功。请查看 Console 中的构建信息。");
        }
    }
}
