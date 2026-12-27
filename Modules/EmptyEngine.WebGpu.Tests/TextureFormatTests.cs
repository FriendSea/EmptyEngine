using EmptyEngine.Core;
using EmptyEngine.Editor.Assets;
using EmptyEngine.Graphics;
using EmptyEngine.Modules.Testing;
using EmptyEngine.WebGpu.Editor;
using Xunit;

namespace EmptyEngine.WebGpu.Tests;

/// <summary>テクスチャのピクセル形式の扱い</summary>
public sealed class TextureFormatTests
{
    // TextureDataEncoding を分ける前の圧縮テクスチャが持っていた値
    private const TexturePixelFormat LegacyBasisUniversal = (TexturePixelFormat)2;

    [Fact]
    public void Rgba8_maps_to_the_gpu_format()
        => Assert.Equal(TextureFormat.Rgba8Unorm, SpriteRenderSupport.ToTextureFormat(TexturePixelFormat.Rgba8Unorm));

    /// <summary>古い取り込み結果を RGBA8 として読まない</summary>
    [Fact]
    public void A_texture_imported_before_the_encoding_was_split_is_rejected()
        => Assert.Throws<InvalidDataException>(() => SpriteRenderSupport.ToTextureFormat(LegacyBasisUniversal));

    [Fact]
    public void Preview_reads_rgba8_pixels_only()
    {
        Assert.Equal(new byte[8], Preview(TexturePixelFormat.Rgba8Unorm)?.Pixels);
        Assert.Null(Preview(LegacyBasisUniversal));
    }

    private static (int Width, int Height, byte[] Pixels)? Preview(TexturePixelFormat format)
        => MaterialPreviewSpec.ReadPixels(ImporterUtils.FromClr(
            new TextureAsset { Width = 2, Height = 1, Format = format, Pixels = new Bytes(new byte[8]) },
            CatalogStub.Schemas));

    private sealed class Bytes(byte[] bytes) : IAssetBinary
    {
        public long Length => bytes.Length;

        public Stream OpenRead() => new MemoryStream(bytes, writable: false);
    }
}
