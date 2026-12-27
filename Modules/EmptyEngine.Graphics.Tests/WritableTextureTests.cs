using System.Runtime.InteropServices;
using Xunit;

namespace EmptyEngine.Graphics.Tests;

/// <summary>実行時に書き換えるテクスチャの確認</summary>
public sealed class WritableTextureTests
{
    [Fact]
    public void SetPixels_replaces_the_contents_and_advances_the_version()
    {
        TextureAsset texture = TextureAsset.CreateWritable(2, 1, TexturePixelFormat.R16Float);
        int before = texture.Version;
        Half[] values = [(Half)(-0.5f), (Half)2f];

        texture.SetPixels(MemoryMarshal.AsBytes<Half>(values));

        var read = new byte[texture.Pixels.Length];
        using Stream stream = texture.Pixels.OpenRead();
        stream.ReadExactly(read);
        Assert.Equal(values, MemoryMarshal.Cast<byte, Half>(read).ToArray());
        Assert.NotEqual(before, texture.Version);
    }

    [Fact]
    public void SetPixels_rejects_a_wrong_size_and_an_imported_texture()
    {
        TextureAsset texture = TextureAsset.CreateWritable(2, 2, TexturePixelFormat.Rgba8Unorm);

        Assert.Throws<ArgumentException>(() => texture.SetPixels(new byte[4]));
        Assert.Throws<InvalidOperationException>(() => new TextureAsset { Width = 1, Height = 1 }.SetPixels(new byte[4]));
    }

    [Fact]
    public void Rg16Float_stores_four_bytes_per_pixel()
    {
        TextureAsset texture = TextureAsset.CreateWritable(3, 2, TexturePixelFormat.Rg16Float);

        texture.SetPixels(new byte[3 * 2 * 4]);

        Assert.Equal(24, texture.Pixels.Length);
    }
}
