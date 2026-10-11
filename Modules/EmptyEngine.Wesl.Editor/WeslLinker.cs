using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EmptyEngine.Editor;
using EmptyEngine.Editor.Assets;

namespace EmptyEngine.Wesl.Editor;

/// <summary>WESL ソースの、同梱のリンカー（<c>tools/wesl</c>）による素の WGSL へのリンク</summary>
internal static class WeslLinker
{
    public const string Extension = ".wesl";

    private const string WindowsLinkerResource = "EmptyEngine.Wesl.Editor.ee-wesl.win-x64.exe";
    private const string MacLinkerResource = "EmptyEngine.Wesl.Editor.ee-wesl.osx-arm64";
    private const UnixFileMode ExecutableMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
        UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
    private static readonly object LinkerGate = new();

    /// <summary>リンカーが出力の先頭へ並べる、読み込んだモジュールの行の前置き</summary>
    private const string DependencyPrefix = "//!dep ";

    /// <summary>リンク結果</summary>
    /// <param name="Wgsl">import を解決した素の WGSL</param>
    /// <param name="Dependencies">リンクに読み込まれた、メイン以外のモジュールのアーティファクトキー</param>
    public sealed record Linked(string Wgsl, string[] Dependencies);

    /// <summary>ソースの属する置き場をルートに、ほかのパッケージの置き場をその名前でマウントする配置</summary>
    /// <param name="PackageRoot"><c>package::</c> の指すディレクトリ</param>
    /// <param name="Mounts"><c>名前::</c> で import できるディレクトリ</param>
    public sealed record Layout(string PackageRoot, IReadOnlyList<(string Name, string Path)> Mounts);

    public static bool IsWesl(string path) =>
        Path.GetExtension(path).Equals(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>取り込むソースから見た置き場の配置</summary>
    /// <remarks>置き場の一覧が無いとき（テストなど）は、表示パスから割り出したルートだけになる。</remarks>
    public static Layout LayoutFor(AssetImportRequest request, IReadOnlyList<AssetSource>? sources)
    {
        string full = Path.GetFullPath(request.SourcePath);
        AssetSource? own = sources?
            .Where(source => full.StartsWith(source.Path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            .MaxBy(source => source.Path.Length);

        return new Layout(
            own?.Path ?? PackageRoot(request),
            [.. (sources ?? [])
                .Where(source => source != own && source.DisplayName.Length > 0)
                .Select(source => (MountName(source.DisplayName), source.Path))]);
    }

    /// <summary>パッケージの置き場を import するときの名前（表示パスの末尾を WGSL の識別子にしたもの）</summary>
    /// <remarks><c>Packages/EmptyEngine.WebGpu</c> は <c>EmptyEngine_WebGpu</c>。</remarks>
    public static string MountName(string displayName)
    {
        string name = Regex.Replace(displayName[(displayName.LastIndexOf('/') + 1)..], @"[^A-Za-z0-9_]", "_");
        return char.IsAsciiDigit(name[0]) ? "_" + name : name;
    }

    /// <summary>表示パスと実パスの一致する末尾を剥がした、置き場のルート</summary>
    /// <remarks>表示パスの前置き（<c>Packages/名前</c>）は実パスに現れない。</remarks>
    private static string PackageRoot(AssetImportRequest request)
    {
        string[] physical = Path.GetFullPath(request.SourcePath)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string[] display = request.RelativePath.Split('/', '\\');

        int shared = 0;
        while (shared < display.Length && shared < physical.Length - 1
            && string.Equals(display[^(shared + 1)], physical[^(shared + 1)], StringComparison.OrdinalIgnoreCase))
            shared++;

        return string.Join(Path.DirectorySeparatorChar, physical[..^Math.Max(shared, 1)]);
    }

    /// <summary>import を解決した素の WGSL と、そのために読み込まれたモジュール</summary>
    /// <remarks>
    /// メインモジュールの宣言は使われていなくても残るので、シェーダの宣言するインターフェースは
    /// <c>.wgsl</c> で書いたときと変わらない。エントリポイントとメインモジュールの名前はそのまま出る。
    /// </remarks>
    public static Linked Link(string sourcePath, Layout layout)
    {
        var start = new ProcessStartInfo(EnsureLinker())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        start.ArgumentList.Add(Path.GetFullPath(sourcePath));
        start.ArgumentList.Add("--root");
        start.ArgumentList.Add(layout.PackageRoot);
        foreach ((string name, string path) in layout.Mounts)
        {
            start.ArgumentList.Add("--mount");
            start.ArgumentList.Add($"{name}={path}");
        }

        using Process process = Process.Start(start)
            ?? throw new InvalidOperationException("Could not start the WESL linker.");
        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        string stdout = stdoutTask.GetAwaiter().GetResult();
        string stderr = stderrTask.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"WESL linking failed.{Environment.NewLine}{stderr.Trim()}");

        var modules = new List<string>();
        int body = 0;
        while (stdout.AsSpan(body).StartsWith(DependencyPrefix))
        {
            int end = stdout.IndexOf('\n', body);
            modules.Add(stdout[(body + DependencyPrefix.Length)..end].TrimEnd('\r'));
            body = end + 1;
        }

        return new Linked(
            stdout[body..],
            modules.Select(ReadGuid).OfType<string>().Order(StringComparer.Ordinal).ToArray());
    }

    private static string? ReadGuid(string sourcePath)
    {
        try
        {
            using JsonDocument meta = JsonDocument.Parse(File.ReadAllText(sourcePath + ".meta"));
            return meta.RootElement.TryGetProperty("guid", out JsonElement guid) ? guid.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string EnsureLinker()
    {
        (string resource, string fileName) = SelectLinker();

        string directory = Path.Combine(Path.GetTempPath(), "EmptyEngine", "ee-wesl-v0.1.1");
        string path = Path.Combine(directory, fileName);
        lock (LinkerGate)
        {
            if (File.Exists(path))
                return path;

            Directory.CreateDirectory(directory);
            // Stage before renaming so another editor cannot execute an incomplete or non-executable linker.
            string staging = $"{path}.{Environment.ProcessId}.tmp";
            using (Stream source = typeof(WeslLinker).Assembly.GetManifestResourceStream(resource)
                ?? throw new PlatformNotSupportedException(
                    $"This build of the editor has no WESL linker for this host (missing '{resource}'). " +
                    "Build one with tools/wesl/build-linker.sh and rebuild EmptyEngine.Wesl.Editor."))
            using (FileStream destination = File.Create(staging))
                source.CopyTo(destination);

            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(staging, ExecutableMode);

            try
            {
                File.Move(staging, path);
            }
            catch (IOException) when (File.Exists(path))
            {
                File.Delete(staging);
            }
        }
        return path;
    }

    /// <summary>Selects the embedded linker build for the running editor host.</summary>
    private static (string Resource, string FileName) SelectLinker()
    {
        if (OperatingSystem.IsWindows())
            return (WindowsLinkerResource, "ee-wesl.exe");

        // OSArchitecture, not ProcessArchitecture: an x64 .NET under Rosetta still runs the arm64 linker.
        if (OperatingSystem.IsMacOS() && RuntimeInformation.OSArchitecture == Architecture.Arm64)
            return (MacLinkerResource, "ee-wesl");

        throw new PlatformNotSupportedException(
            "The bundled WESL linker targets Windows x64 and macOS arm64. " +
            "Build one for this host with tools/wesl/build-linker.sh and embed it alongside the others.");
    }
}
