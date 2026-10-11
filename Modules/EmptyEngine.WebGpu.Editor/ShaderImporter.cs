using EmptyEngine.Core;
using EmptyEngine.Editor;
using EmptyEngine.Editor.Assets;
using EmptyEngine.Editor.Authoring;

namespace EmptyEngine.WebGpu.Editor;

/// <summary>WGSL シェーダファイルの <see cref="ShaderAsset"/> としての取り込み</summary>
public sealed class ShaderImporter(ISchemaSource schemas) : IAssetImporter
{
    public IReadOnlyCollection<string> SupportedExtensions => [".wgsl"];

    public Task<AssetImportResult> ImportAsync(AssetImportRequest request, CancellationToken cancellationToken = default)
    {
        ShaderAsset asset = Describe(File.ReadAllText(request.SourcePath), new FileAssetBinary(request.SourcePath));

        var imported = new ImportedAsset(request.RelativePath, ImporterUtils.FromClr(asset, schemas), request.SourcePath);
        return Task.FromResult(AssetImportResult.Succeeded(
            $"Imported shader {request.RelativePath}",
            imported));
    }

    /// <summary>WGSL ソースが宣言するインターフェースを読んだ <see cref="ShaderAsset"/></summary>
    /// <param name="wgsl">インターフェースを読む WGSL</param>
    /// <param name="source">アセットの本体にする WGSL</param>
    public static ShaderAsset Describe(string wgsl, IAssetBinary source) => new()
    {
        Source = source,
        HasVertex = WgslShaderParams.HasVertexEntry(wgsl),
        HasFragment = WgslShaderParams.HasFragmentEntry(wgsl),
        VertexInputs = WgslShaderParams.ParseVertexInputs(wgsl),
        VertexParams = WgslShaderParams.ParseVertexParams(wgsl),
        FragmentParams = WgslShaderParams.ParseFragmentParams(wgsl),
        TextureSlots = WgslShaderParams.ParseTextureSlots(wgsl),
    };
}
