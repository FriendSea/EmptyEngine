using System.Text;
using EmptyEngine.Editor;
using EmptyEngine.Editor.Assets;
using EmptyEngine.Editor.Authoring;
using EmptyEngine.WebGpu;
using EmptyEngine.WebGpu.Editor;

namespace EmptyEngine.Wesl.Editor;

/// <summary>WESL シェーダファイルの、import を解決した素の WGSL を本体とする <see cref="ShaderAsset"/> としての取り込み</summary>
/// <param name="layout">パッケージの置き場を import できるようにする配置。無ければ自分の置き場の中だけを import できる</param>
public sealed class WeslShaderImporter(ISchemaSource schemas, ProjectAssetLayout? layout = null) : IAssetImporter
{
    public IReadOnlyCollection<string> SupportedExtensions => [WeslLinker.Extension];

    public Task<AssetImportResult> ImportAsync(AssetImportRequest request, CancellationToken cancellationToken = default)
    {
        (string wgsl, string[] dependencies) = WeslLinker.Link(request.SourcePath, WeslLinker.LayoutFor(request, layout?.Sources));

        ShaderAsset asset = ShaderImporter.Describe(wgsl, new LinkedShaderBinary(Encoding.UTF8.GetBytes(wgsl)));
        // リンクで消える // default コメントを、リンク前のソースから補う。
        ShaderAsset declared = ShaderImporter.Describe(File.ReadAllText(request.SourcePath), asset.Source);
        asset.VertexParams = WithSourceDefaults(asset.VertexParams, declared.VertexParams);
        asset.FragmentParams = WithSourceDefaults(asset.FragmentParams, declared.FragmentParams);

        var imported = new ImportedAsset(request.RelativePath, ImporterUtils.FromClr(asset, schemas), request.SourcePath);
        return Task.FromResult(AssetImportResult.Succeeded(
            $"Imported shader {request.RelativePath}",
            imported) with { Dependencies = dependencies });
    }

    /// <remarks>Params 構造体を import している場合はソースに宣言が無いので、初期値は付かない。</remarks>
    private static ShaderParam[] WithSourceDefaults(ShaderParam[] linked, ShaderParam[] source) =>
        linked.Select(p => (p.Name, p.Kind)).SequenceEqual(source.Select(p => (p.Name, p.Kind))) ? source : linked;
}
