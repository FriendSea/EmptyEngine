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

    /// <summary>どの形式にも GPU の形式とピクセルの大きさがある</summary>
    [Fact]
    public void Every_pixel_format_maps_to_a_gpu_format_of_the_same_name()
        => Assert.All(Enum.GetValues<TexturePixelFormat>(), format =>
        {
            Assert.Equal(format.ToString(), SpriteRenderSupport.ToTextureFormat(format).ToString());
            Assert.True(TextureAsset.BytesPerPixel(format) > 0);
        });

    /// <summary>古い取り込み結果を RGBA8 として読まない</summary>
    [Fact]
    public void A_texture_imported_before_the_encoding_was_split_is_rejected()
        => Assert.Throws<InvalidDataException>(() => SpriteRenderSupport.ToTextureFormat(LegacyBasisUniversal));

    [Fact]
    public void Preview_reads_rgba8_pixels_only()
    {
        Assert.Equal(new byte[8], Preview(TexturePixelFormat.Rgba8Unorm)?.Pixels);
        Assert.Null(Preview(LegacyBasisUniversal));
        // 1 ピクセルの大きさは RGBA8 と同じでも、色としては読まない。
        Assert.Null(Preview(TexturePixelFormat.Rg16Float));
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
