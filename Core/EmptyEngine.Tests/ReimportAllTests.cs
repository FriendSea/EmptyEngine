using EmptyEngine.Editor;
using EmptyEngine.Editor.Assets;
using EmptyEngine.Editor.Authoring;
using EmptyEngine.Editor.ViewModels;
using Xunit;

namespace EmptyEngine.Tests;

/// <summary>取り込みスタンプを無視した全アセットの再インポート</summary>
public sealed class ReimportAllTests : IDisposable
{
    private readonly string _assetsRoot =
        Path.Combine(Path.GetTempPath(), "ee-reimport-" + Guid.NewGuid().ToString("N"));

    public ReimportAllTests() => Directory.CreateDirectory(_assetsRoot);

    public void Dispose()
    {
        try { Directory.Delete(_assetsRoot, recursive: true); } catch { }
    }

    /// <summary>ソースが変わっていなくても全部取り込み直す</summary>
    [Fact]
    public async Task Unchanged_sources_are_imported_again()
    {
        var importer = new CountingImporter();
        EditorViewModel editor = await EditorWith(importer, "A.probe", "B.probe");
        Assert.Equal(2, importer.Count);

        AssetReimportSummary? summary = await editor.ReimportAllAssetsAsync();

        Assert.Equal(new AssetReimportSummary(2, 0, []), summary with { Errors = [] });
        Assert.Empty(summary!.Errors);
        Assert.Equal(4, importer.Count);
        Assert.False(editor.IsReimportingAll);
    }

    [Fact]
    public async Task Failures_are_counted_with_their_messages()
    {
        EditorViewModel editor = await EditorWith(new CountingImporter(fail: "Bad.probe"), "Good.probe", "Bad.probe");

        AssetReimportSummary? summary = await editor.ReimportAllAssetsAsync();

        Assert.Equal(1, summary?.Succeeded);
        Assert.Equal(1, summary?.Failed);
        Assert.Equal(["broken: Bad.probe"], summary?.Errors);
    }

    /// <summary>プレイ中は取り込みを止めているので受け付けない</summary>
    [Fact]
    public async Task Refused_while_playing()
    {
        var importer = new CountingImporter();
        EditorViewModel editor = await EditorWith(importer, "A.probe");
        editor.SetPlayMode(true);

        Assert.False(editor.CanReimportAll);
        Assert.Null(await editor.ReimportAllAssetsAsync());
        Assert.Equal(1, importer.Count);
    }

    private async Task<EditorViewModel> EditorWith(CountingImporter importer, params string[] files)
    {
        foreach (string file in files)
            await File.WriteAllTextAsync(Path.Combine(_assetsRoot, file), file);

        var catalog = new AssetCatalog();
        var layout = new ProjectAssetLayout(_assetsRoot);
        var service = new AssetImportService(catalog, layout.Sources, [importer], Path.Combine(_assetsRoot, ".import-stamps"));
        await service.ImportIfChangedAsync();
        return EditorFixture.NewEditor(assets: catalog, imports: service, layout: layout);
    }

    private sealed class CountingImporter(string? fail = null) : IAssetImporter
    {
        private int _count;

        public int Count => _count;

        public IReadOnlyCollection<string> SupportedExtensions => [".probe"];

        public Task<AssetImportResult> ImportAsync(
            AssetImportRequest request, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _count);
            string name = Path.GetFileName(request.SourcePath);
            return Task.FromResult(name == fail
                ? AssetImportResult.Failed($"broken: {name}")
                : AssetImportResult.Succeeded(
                    "probe",
                    new ImportedAsset(request.RelativePath, new AuthoringObject(TestSchemas.Object("Probe"), new FieldValue()), request.SourcePath)));
        }
    }
}
