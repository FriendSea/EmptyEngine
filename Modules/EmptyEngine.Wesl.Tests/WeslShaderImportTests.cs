using System.Text;
using EmptyEngine.Editor;
using EmptyEngine.Editor.Assets;
using EmptyEngine.Modules.Testing;
using EmptyEngine.WebGpu;
using EmptyEngine.WebGpu.Editor;
using EmptyEngine.Wesl.Editor;
using Xunit;

namespace EmptyEngine.Wesl.Tests;

/// <summary><c>.wesl</c> が import を解決した素の WGSL として取り込まれ、import 先の変更で取り込み直されることの確認</summary>
public sealed class WeslShaderImportTests : IDisposable
{
    private const string FogModule = """
        @group(1) @binding(0) var<uniform> fogColor : vec4<f32>;

        fn apply_fog(color : vec3<f32>) -> vec3<f32> {
            return mix(color, fogColor.rgb, FOG_AMOUNT);
        }

        const FOG_AMOUNT : f32 = 0.25;
        """;

    private const string VaryingsModule = """
        struct VsOut {
            @builtin(position) position : vec4<f32>,
            @location(0) uv : vec2<f32>,
        };

        struct VsIn {
            @location(0) position : vec2<f32>,
            @location(1) uv : vec2<f32>,
        };
        """;

    private const string MainShader = """
        import package::shared::fog::apply_fog;
        import package::shared::varyings::{VsOut, VsIn as Input};

        struct Params {
            cutoff : f32, // default 0.5
            tint : vec4<f32>, // default #ff8040cc
        };
        @group(2) @binding(0) var<uniform> params : Params;
        @group(2) @binding(1) var extraSampler : sampler;
        @group(2) @binding(2) var mask : texture_2d<f32>;

        @vertex
        fn vs_main(in : Input) -> VsOut {
            var out : VsOut;
            out.position = vec4<f32>(in.position, 0.0, 1.0);
            out.uv = in.uv;
            return out;
        }

        @fragment
        fn fs_main(in : VsOut) -> @location(0) vec4<f32> {
            if (params.cutoff > in.uv.x) { discard; }
            return vec4<f32>(apply_fog(params.tint.rgb), 1.0);
        }
        """;

    private readonly string _assets = Path.Combine(Path.GetTempPath(), "ee-wesl-" + Guid.NewGuid().ToString("N"));
    private readonly AssetCatalog _catalog = new();

    public WeslShaderImportTests() => Directory.CreateDirectory(Path.Combine(_assets, "shared"));

    public void Dispose()
    {
        try { Directory.Delete(_assets, recursive: true); } catch { }
    }

    [Fact]
    public async Task Imports_are_linked_into_plain_wgsl_that_keeps_the_declared_interface()
    {
        Write("shared/fog.wesl", FogModule);
        Write("shared/varyings.wesl", VaryingsModule);
        string main = Write("Shaders/Main.wesl", MainShader);

        ShaderAsset shader = await ImportAsync(main, "Shaders/Main.wesl");
        string wgsl = SourceOf(shader);

        Assert.DoesNotContain("import", wgsl);
        Assert.Contains("fn vs_main(", wgsl);
        Assert.Contains("fn fs_main(", wgsl);
        Assert.Contains("FOG_AMOUNT", wgsl);

        Assert.True(shader.HasVertex);
        Assert.True(shader.HasFragment);
        Assert.Equal(["0:vec2<f32>", "1:vec2<f32>"], shader.VertexInputs.Select(i => $"{i.Location}:{i.Type}"));
        Assert.Equal(["cutoff", "tint"], shader.FragmentParams.Select(p => p.Name));
        // 使っていない宣言もメインモジュールのものは残るので、枠は .wgsl で書いたときと同じ。
        Assert.Equal("mask", Assert.Single(shader.TextureSlots).Name);
    }

    [Fact]
    public async Task Parameter_defaults_come_from_the_comments_the_linker_strips()
    {
        Write("shared/fog.wesl", FogModule);
        Write("shared/varyings.wesl", VaryingsModule);
        string main = Write("Shaders/Main.wesl", MainShader);

        ShaderAsset shader = await ImportAsync(main, "Shaders/Main.wesl");

        Assert.DoesNotContain("default", SourceOf(shader));
        Assert.Equal(0.5f, shader.FragmentParams[0].Default);
        Assert.Equal(ShaderParamKind.Color, shader.FragmentParams[1].Kind);
        Assert.Equal(204f / 255f, shader.FragmentParams[1].DefaultA, precision: 5);
    }

    [Fact]
    public async Task Imported_modules_are_reported_as_dependencies_by_their_guid()
    {
        string fog = WriteMeta(Write("shared/fog.wesl", FogModule));
        string varyings = WriteMeta(Write("shared/varyings.wesl", VaryingsModule));
        WriteMeta(Write("shared/unused.wesl", "const UNUSED : f32 = 1.0;"));
        string main = Write("Shaders/Main.wesl", MainShader);

        AssetImportResult result = await new WeslShaderImporter(CatalogStub.Schemas).ImportAsync(
            new AssetImportRequest(main, "Shaders/Main.wesl"));

        Assert.Equal(new[] { fog, varyings }.Order(StringComparer.Ordinal), result.Dependencies);
    }

    [Fact]
    public async Task A_module_reached_through_super_and_an_inline_path_is_a_dependency_too()
    {
        string noise = WriteMeta(Write("shared/noise.wgsl", "fn hash(p : f32) -> f32 { return fract(sin(p) * 43758.5453); }"));
        string fog = WriteMeta(Write("shared/fog.wesl", """
            fn apply_fog(color : vec3<f32>) -> vec3<f32> { return color * super::noise::hash(1.0); }
            """));
        string main = Write("Main.wesl", """
            @fragment
            fn fs_main() -> @location(0) vec4<f32> { return vec4<f32>(package::shared::fog::apply_fog(vec3<f32>(1.0)), 1.0); }
            """);

        AssetImportResult result = await new WeslShaderImporter(CatalogStub.Schemas).ImportAsync(
            new AssetImportRequest(main, "Main.wesl"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(new[] { fog, noise }.Order(StringComparer.Ordinal), result.Dependencies);
    }

    [Fact]
    public async Task Super_in_the_shader_itself_is_relative_to_its_own_directory()
    {
        string local = WriteMeta(Write("Effects/Water/local.wesl", "const LOCAL : f32 = 0.5;"));
        string shared = WriteMeta(Write("Effects/shared.wesl", "const SHARED : f32 = 0.25;"));
        string main = Write("Effects/Water/Main.wesl", """
            import super::local::LOCAL;
            import super :: super::shared::SHARED;
            @fragment
            fn fs_main() -> @location(0) vec4<f32> { return vec4<f32>(LOCAL, SHARED, 0.0, 1.0); }
            """);

        AssetImportResult result = await new WeslShaderImporter(CatalogStub.Schemas).ImportAsync(
            new AssetImportRequest(main, "Effects/Water/Main.wesl"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(new[] { local, shared }.Order(StringComparer.Ordinal), result.Dependencies);
    }

    [Fact]
    public async Task A_package_asset_source_is_imported_by_its_name()
    {
        string package = Path.Combine(_assets, ".package");
        Directory.CreateDirectory(Path.Combine(package, "detail"));
        string varyings = Path.Combine(package, "varyings.wesl");
        // パッケージの中の package:: と super:: は、そのパッケージ自身を指す。
        File.WriteAllText(varyings, """
            import package::detail::base::BASE;
            struct Varyings {
                @builtin(position) position : vec4<f32>,
                @location(0) uv : vec2<f32>,
            };
            fn scale() -> f32 { return BASE * super::detail::base::BASE; }
            """);
        string varyingsGuid = WriteMeta(varyings);
        string detail = Path.Combine(package, "detail", "base.wesl");
        File.WriteAllText(detail, "const BASE : f32 = 0.5;");
        string detailGuid = WriteMeta(detail);
        string main = Write("Effects/Main.wesl", """
            import Sample_Shaders::varyings::{Varyings, scale};
            @fragment
            fn fs_main(in : Varyings) -> @location(0) vec4<f32> { return vec4<f32>(in.uv * scale(), 0.0, 1.0); }
            """);

        var layout = new ProjectAssetLayout(_assets, [ProjectAssetLayout.Package("Sample.Shaders", package)]);
        AssetImportResult result = await new WeslShaderImporter(CatalogStub.Schemas, layout).ImportAsync(
            new AssetImportRequest(main, "Effects/Main.wesl"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(new[] { varyingsGuid, detailGuid }.Order(StringComparer.Ordinal), result.Dependencies);
    }

    [Theory]
    [InlineData("Packages/EmptyEngine.WebGpu", "EmptyEngine_WebGpu")]
    [InlineData("Packages/my-shaders", "my_shaders")]
    [InlineData("Packages/3d", "_3d")]
    public void A_package_is_mounted_under_its_name_as_an_identifier(string displayName, string expected)
        => Assert.Equal(expected, WeslLinker.MountName(displayName));

    [Fact]
    public async Task Package_root_is_the_asset_source_even_under_a_display_prefix()
    {
        Write("shared/fog.wesl", FogModule);
        Write("shared/varyings.wesl", VaryingsModule);
        string main = Write("Shaders/Main.wesl", MainShader);

        ShaderAsset shader = await ImportAsync(main, "Packages/Sample/Shaders/Main.wesl");

        Assert.True(shader.HasFragment);
    }

    [Fact]
    public async Task A_link_error_fails_the_import_with_the_compiler_message()
    {
        string main = Write("Broken.wesl", """
            import package::shared::missing::thing;
            @fragment fn fs_main() -> @location(0) vec4<f32> { return vec4<f32>(thing()); }
            """);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new WeslShaderImporter(CatalogStub.Schemas).ImportAsync(new AssetImportRequest(main, "Broken.wesl")));

        Assert.Contains("missing", error.Message);
    }

    [Fact]
    public async Task The_shader_is_reimported_when_a_module_it_imports_changes()
    {
        string fog = Write("shared/fog.wesl", FogModule);
        Write("shared/varyings.wesl", VaryingsModule);
        Write("Shaders/Main.wesl", MainShader);

        var service = new AssetImportService(_catalog, new ProjectAssetLayout(_assets).Sources,
            new IAssetImporter[] { new WeslShaderImporter(CatalogStub.Schemas), new ShaderImporter(CatalogStub.Schemas) }, Path.Combine(_assets, ".artifacts", "import-stamps"));
        service.SetArtifacts(TestArtifacts.At(Path.Combine(_assets, ".artifacts", "store")));

        IReadOnlyList<AssetImportResult> first = await service.ImportAllAsync();
        Assert.All(first, r => Assert.True(r.Success, r.Message));

        File.WriteAllText(fog, FogModule.Replace("0.25", "0.75"));
        File.SetLastWriteTimeUtc(fog, DateTime.UtcNow.AddSeconds(5));

        IReadOnlyList<AssetImportResult> results = await service.ImportIfChangedAsync();

        Assert.All(results, r => Assert.True(r.Success, r.Message));
        Assert.Equal(new[] { "Shaders/Main.wesl", "shared/fog.wesl" },
            results.Select(r => r.Asset!.RelativePath).Order(StringComparer.Ordinal));
    }

    private string Write(string relativePath, string content)
    {
        string path = Path.Combine(_assets, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static string WriteMeta(string sourcePath)
    {
        string guid = Guid.NewGuid().ToString("N");
        File.WriteAllText(sourcePath + ".meta", $"{{\"guid\":\"{guid}\"}}");
        return guid;
    }

    private async Task<ShaderAsset> ImportAsync(string sourcePath, string relativePath)
    {
        AssetImportResult result = await new WeslShaderImporter(CatalogStub.Schemas).ImportAsync(
            new AssetImportRequest(sourcePath, relativePath));
        Assert.True(result.Success, result.Message);

        return await AuthoringTestHelpers.ResolveAsync<ShaderAsset>(
            Path.Combine(_assets, ".resolved"), AuthoringTestHelpers.AssetOf(result));
    }

    private static string SourceOf(ShaderAsset shader)
    {
        using Stream stream = shader.Source.OpenRead();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
