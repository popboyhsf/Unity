using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Quiblo.Editor
{
    internal static class QuibloXcodePatch
    {
        private const string Pbx = "Unity-iPhone.xcodeproj/project.pbxproj";
        private const string DataFile = "Data/globalgamemanagers";
        private const string Metadata = "Data/Managed/Metadata/global-metadata.dat";
        private const string Generated = "Il2CppOutputProject/Source/il2cppOutput/";
        private const string Installer = "Assets/Common/XcodePatch/Editor/ApplyXcodePatch.txt";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        private static readonly string[] Trees = { "Data", "Il2CppOutputProject", "Libraries", "Classes", "Frameworks", "UnityFramework", "MainApp" };
        private static readonly HashSet<string> GeneratedLibraries = new HashSet<string>(StringComparer.Ordinal) {
            "Libraries/lib_burst_generated.a", "Libraries/lib_burst_generated.cpp",
            "Libraries/RegisterFeatures.cpp", "Libraries/RegisterFeatures.h", "Libraries/libiPhone-lib.a"
        };

        internal static void ValidateExport(string root)
        {
            if (string.IsNullOrWhiteSpace(root) || !File.Exists(Path.Combine(root, Pbx)) ||
                !File.Exists(Path.Combine(root, DataFile)) || !File.Exists(Path.Combine(root, Metadata)) ||
                !Directory.Exists(Path.Combine(root, Generated)))
                throw new IOException("请选择完整的 Unity iOS IL2CPP 原始导出目录，目录内应有 Unity-iPhone.xcodeproj、Data 和 Il2CppOutputProject。");
        }

        private static string Version(string root)
        {
            using var input = File.OpenRead(Path.Combine(root, DataFile));
            var header = new byte[160];
            int n = input.Read(header, 0, header.Length);
            var version = Regex.Match(Encoding.ASCII.GetString(header, 0, n), @"\b\d+\.\d+\.\d+[abfp]\d+(?:c\d+)?\b");
            if (!version.Success) throw new IOException("无法识别 Unity 数据版本：" + root);
            return version.Value;
        }

        private static IEnumerable<string> Files(string root, string sub)
        {
            var dir = Path.Combine(root, sub);
            if (!Directory.Exists(dir)) yield break;
            foreach (var item in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                if (item.Name == ".DS_Store" || item.Name.StartsWith("._", StringComparison.Ordinal)) continue;
                string relative = sub + "/" + item.Name;
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    if (IsPayload(relative)) throw new IOException("运行文件是符号链接，无法逐文件覆盖：" + relative);
                    continue; // Native framework/toolchain links are never followed or packaged.
                }
                if (item is DirectoryInfo)
                {
                    foreach (string child in Files(root, relative)) yield return child;
                }
                else yield return relative;
            }
        }

        private static string Digest(string path)
        {
            if (!File.Exists(path)) return "-";
            using var input = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
        }

        private static bool IsPayload(string path)
        {
            if (path.IndexOfAny(new[] { '\t', '\r', '\n', '\\' }) >= 0 ||
                path.EndsWith(".plist", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".entitlements", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".xcconfig", StringComparison.OrdinalIgnoreCase) || path.Contains(".xcodeproj/") || path.Contains(".xcworkspace/")) return false;
            return path.StartsWith("Data/", StringComparison.Ordinal) || path.StartsWith(Generated, StringComparison.Ordinal) || GeneratedLibraries.Contains(path);
        }

        // Only ignore navigator entries for generated sources. Changes to targets, build phases or build settings still require a native merge.
        private static string ProjectGraph(string root)
        {
            var lines = File.ReadAllLines(Path.Combine(root, Pbx));
            if (!lines.Any(s => s.Contains("--generatedcppdir"))) return string.Join("\n", lines);
            var refs = new HashSet<string>(lines.Where(s => s.Contains("isa = PBXFileReference;") &&
                (s.Contains("path = " + Generated) || s.Contains("path = \"" + Generated)))
                .Select(s => s.TrimStart().Split(' ')[0]), StringComparer.Ordinal);
            return string.Join("\n", lines.Where(line => {
                var s = line.Trim();
                int space = s.IndexOf(' ');
                return space < 0 || !refs.Contains(s.Substring(0, space)) ||
                    !(s.Contains("isa = PBXFileReference;") || s.EndsWith("*/,", StringComparison.Ordinal));
            }));
        }

        private static bool Inside(string file, string folder) =>
            file.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        internal static void CheckLocations(string original, string updated, string output)
        {
            original = Path.GetFullPath(original).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            updated = Path.GetFullPath(updated).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            output = Path.GetFullPath(output);
            if (string.Equals(original, updated, StringComparison.OrdinalIgnoreCase) || Inside(original, updated) ||
                Inside(updated, original) || Inside(output, original) || Inside(output, updated))
                throw new IOException("请选择两个独立的导出目录，将 ZIP 保存到这两个目录之外。");
        }

        internal static int Create(string original, string updated, string output)
        {
            ValidateExport(original);
            ValidateExport(updated);
            CheckLocations(original, updated, output);
            if (Version(original) != Version(updated)) throw new IOException("两个原始工程的 Unity 版本不同，需要同步 Xcode 的 Unity 引擎和工具链。");
            if (ProjectGraph(original) != ProjectGraph(updated))
                throw new IOException("两份原始导出的 Xcode 工程配置或构建阶段有变化。需要先核对 project.pbxproj 中的原生变更，单纯覆盖运行文件无法保证等效。");

            var paths = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string tree in Trees)
            {
                paths.UnionWith(Files(original, tree));
                paths.UnionWith(Files(updated, tree));
            }
            var changed = new List<string>();
            var manifest = new StringBuilder();
            var native = new List<string>();
            foreach (string path in paths)
            {
                string a = Path.Combine(original, path), b = Path.Combine(updated, path);
                string before = Digest(a), after = Digest(b);
                if (before == after && path != DataFile && path != Metadata) continue;
                if (path == "Data/boot.config" && File.Exists(a) && File.Exists(b) &&
                    File.ReadAllLines(a).Where(s => !s.StartsWith("build-guid=", StringComparison.Ordinal))
                        .SequenceEqual(File.ReadAllLines(b).Where(s => !s.StartsWith("build-guid=", StringComparison.Ordinal)))) continue;
                if (!IsPayload(path) || path == "Data/boot.config") { native.Add(path); continue; }
                if (before != after) changed.Add(path);
                manifest.Append(before).Append('\t').Append(after).Append('\t').Append(path).Append('\n');
            }
            if (native.Count > 0) throw new IOException("下列原生集成或引擎配置有变化，需要单独合并，未生成替换包：\n" + string.Join("\n", native.Take(8)));
            if (changed.Count == 0) throw new InvalidOperationException("Unity 运行文件内容一致，无需生成替换包。");

            string temp = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite))
                {
                    using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
                    {
                        var command = zip.CreateEntry("Apply.command");
                        command.ExternalAttributes = unchecked((int)0x81ED0000); // regular file, 0755
                        using (var writer = new StreamWriter(command.Open(), Utf8))
                            writer.Write(File.ReadAllText(Installer).Replace("\r\n", "\n"));
                        using (var writer = new StreamWriter(zip.CreateEntry("Changes.tsv").Open(), Utf8))
                            writer.Write(manifest.ToString());
                        using (var writer = new StreamWriter(zip.CreateEntry("使用说明.txt").Open(), Utf8))
                        {
                            writer.WriteLine("请先在 Xcode 工程外解压本 ZIP，再双击 Apply.command，在弹窗选择包含 Unity-iPhone.xcodeproj 的文件夹。");
                            writer.WriteLine("也可在终端输入 /bin/bash 加一个空格，将 Apply.command 拖入终端并回车。");
                            writer.WriteLine("脚本校验所有待变更文件后逐个合并。遇到本地修改会显示冲突路径。请勿用 Finder 整目录替换 Data、Libraries 或 Il2CppOutputProject。");
                            writer.WriteLine("完成后用原来的 Xcode 工程或 workspace 重新 Build / Archive。再次导出补丁时，用本次新版 Unity 原始导出作为下一次的旧版基准。");
                        }
                        foreach (string path in changed)
                        {
                            string source = Path.Combine(updated, path);
                            if (!File.Exists(source)) continue; // Manifest records a deletion.
                            using var input = File.OpenRead(source);
                            using var entry = zip.CreateEntry("Payload/" + path, CompressionLevel.Optimal).Open();
                            input.CopyTo(entry);
                        }
                    }
                    SetUnixCreatorForFirstEntry(file);
                }
                if (File.Exists(output)) File.Replace(temp, output, null);
                else File.Move(temp, output);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return changed.Count;
        }

        // ZipArchive on Windows labels entries as DOS. Finder needs Unix attributes to launch Apply.command.
        private static void SetUnixCreatorForFirstEntry(FileStream file)
        {
            using var reader = new BinaryReader(file, Encoding.UTF8, true);
            file.Position = file.Length - 22; // ZipArchive writes no archive comment.
            if (reader.ReadUInt32() != 0x06054b50) throw new InvalidDataException("ZIP directory is missing.");
            file.Position = file.Length - 6;
            long central = reader.ReadUInt32();
            if (central == uint.MaxValue)
            {
                file.Position = file.Length - 42 + 8; // ZIP64 locator: offset of ZIP64 end record.
                long end64 = reader.ReadInt64();
                file.Position = end64 + 48;
                central = reader.ReadInt64();
            }
            file.Position = central;
            if (reader.ReadUInt32() != 0x02014b50) throw new InvalidDataException("Invalid ZIP directory.");
            file.Position = central + 5;
            file.WriteByte(3); // Unix creator OS, first entry only.
        }
    }
}
