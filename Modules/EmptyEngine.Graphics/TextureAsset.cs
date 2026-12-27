using EmptyEngine.Core;
using EmptyEngine.ObjectModel;

namespace EmptyEngine.Graphics;

/// <summary>1 ピクセルの形式</summary>
/// <remarks>2 は <see cref="TextureDataEncoding"/> を分ける前の圧縮テクスチャが使っていた値なので、再利用しない。</remarks>
public enum TexturePixelFormat
{
    /// <summary>4 チャンネル 8bit 正規化</summary>
    Rgba8Unorm = 1,
}

/// <summary>ピクセル本体のバイト列への詰め方</summary>
public enum TextureDataEncoding
{
    /// <summary>ピクセルを上の行から詰めて並べた非圧縮のバイト列</summary>
    Raw = 0,

    /// <summary>Basis Universal UASTC を格納した KTX2（1 mip、Zstandard なし）</summary>
    BasisUniversalKtx2 = 1,
}

/// <summary>インポート済みテクスチャ</summary>
[Asset]
public sealed class TextureAsset
{
    private readonly Dictionary<BasisTranscodeTarget, TranscodedTexture> _transcodedTextures = [];

    /// <summary>テクスチャ幅（px）</summary>
    public int Width;

    /// <summary>テクスチャ高さ（px）</summary>
    public int Height;

    /// <summary>1 ピクセルの形式（圧縮されているなら、展開した後の形式）</summary>
    public TexturePixelFormat Format = TexturePixelFormat.Rgba8Unorm;

    /// <summary>ピクセル本体の詰め方</summary>
    public TextureDataEncoding Encoding;

    /// <summary>ピクセル本体（中身は <see cref="Encoding"/> に従う）</summary>
    public IAssetBinary Pixels = null!;

    /// <summary>Basis Universal KTX2 を指定ターゲット形式へ変換し、アセットが破棄されるまで再利用する</summary>
    public TranscodedTexture Transcode(BasisTranscodeTarget target)
    {
        if (_transcodedTextures.TryGetValue(target, out TranscodedTexture cached))
            return cached;

        if (Encoding != TextureDataEncoding.BasisUniversalKtx2)
            throw new InvalidOperationException("Only Basis Universal KTX2 textures can be transcoded.");

        if (Width <= 0 || Height <= 0)
            throw new InvalidDataException($"Invalid texture size {Width}x{Height}.");

        byte[] source;
        using (Stream stream = Pixels.OpenRead())
        using (var memory = new MemoryStream())
        {
            stream.CopyTo(memory);
            source = memory.ToArray();
        }

        TranscodedTexture transcoded = BasisUniversalTranscoder.Transcode(this, target, source);
        _transcodedTextures[target] = transcoded;
        return transcoded;
    }
}
