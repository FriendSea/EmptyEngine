using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using EmptyEngine.Editor;
using EmptyEngine.Editor.Assets;
using EmptyEngine.Modules.Testing;
using EmptyEngine.Wesl.Editor;
using Xunit;

namespace EmptyEngine.Wesl.Tests;

/// <summary>EmptyEngine.WebGpu.Editor が同梱するモジュールを、プロジェクトのシェーダが import できることの確認</summary>
public sealed class ShippedModuleTests : IDisposable
{
    private readonly string _assets = Path.Combine(Path.GetTempPath(), "ee-wesl-shipped-" + Guid.NewGuid().ToString("N"));

    public ShippedModuleTests() => Directory.CreateDirectory(_assets);

    public void Dispose()
    {
        try { Directory.Delete(_assets, recursive: true); } catch { }
    }

    [Fact]
    public async Task A_project_shader_imports_the_shipped_varyings()
    {
        AssetImportResult result = await ImportAsync("""
            import EmptyEngine_WebGpu::varyings::Varyings;
            @group(3) @binding(0) var tex : texture_2d<f32>;
            @group(3) @binding(1) var samp : sampler;
            @fragment
            fn fs_main(in : Varyings) -> @location(0) vec4<f32> { return textureSample(tex, samp, in.uv) * in.color; }
            """);

        Assert.True(AuthoringTestHelpers.AssetOf(result).Data.Get("HasFragment")!.Bool);
        Assert.Equal(["2a8cc3608afa4279a269400871ecc888"], result.Dependencies);
    }

    /// <summary>同梱の頂点シェーダは <c>.wgsl</c> のままでも、コンポーネントの uniform を import する先になる</summary>
    [Theory]
    [InlineData("Sprite", "u.color")]
    [InlineData("Mesh", "u.tint")]
    [InlineData("Line", "u.color")]
    public async Task A_project_shader_imports_the_component_uniform_of_a_bundled_vertex_shader(string module, string read)
    {
        AssetImportResult result = await ImportAsync($$"""
            import EmptyEngine_WebGpu::{{module}}::u;
            @fragment
            fn fs_main() -> @location(0) vec4<f32> { return {{read}}; }
            """);

        // import したのは u だけで、同梱シェーダの vs_main は付いてこない。
        Assert.False(AuthoringTestHelpers.AssetOf(result).Data.Get("HasVertex")!.Bool);
    }

    [Fact]
    public async Task A_project_shader_reads_the_emitter_history_through_the_shipped_module()
    {
        AssetImportResult result = await ImportAsync("""
            import EmptyEngine_WebGpu::Effect::fx;
            import EmptyEngine_WebGpu::emitter_history::emitter_sample_at;
            @vertex
            fn vs_main(@builtin(vertex_index) index : u32) -> @builtin(position) vec4<f32> {
                return fx.projection * emitter_sample_at(f32(index)).transform * vec4<f32>(0.0, 0.0, 0.0, 1.0);
            }
            """);

        Assert.True(AuthoringTestHelpers.AssetOf(result).Data.Get("HasVertex")!.Bool);
    }

    /// <summary>同梱の頂点シェーダは import を使えないので、varying の定義を自分で持つ。共有モジュールと食い違わないこと</summary>
    [Theory]
    [InlineData("Sprite")]
    [InlineData("Mesh")]
    [InlineData("Line")]
    [InlineData("Effect")]
    public void The_shipped_varyings_module_matches_what_each_bundled_vertex_shader_writes(string shader)
    {
        string module = StructBody(File.ReadAllText(Path.Combine(ShippedPath(), "varyings.wesl")), "Varyings");
        string bundled = StructBody(File.ReadAllText(Path.Combine(ShippedPath(), shader + ".wgsl")), "VsOut");

        Assert.NotEmpty(module);
        Assert.Equal(module, bundled);
    }

    private static string StructBody(string source, string name) =>
        Regex.Replace(Regex.Match(source, @"struct\s+" + name + @"\s*\{(?<body>[^}]*)\}").Groups["body"].Value, @"\s", string.Empty);

    private async Task<AssetImportResult> ImportAsync(string wesl)
    {
        string source = Path.Combine(_assets, "Probe.wesl");
        await File.WriteAllTextAsync(source, wesl);

        var layout = new ProjectAssetLayout(_assets, [ProjectAssetLayout.Package("EmptyEngine.WebGpu", ShippedPath())]);
        AssetImportResult result = await new WeslShaderImporter(CatalogStub.Schemas, layout).ImportAsync(
            new AssetImportRequest(source, "Probe.wesl"));
        Assert.True(result.Success, result.Message);
        return result;
    }

    private static string ShippedPath([CallerFilePath] string? thisFile = null) =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "EmptyEngine.WebGpu.Editor", "assets"));
}
