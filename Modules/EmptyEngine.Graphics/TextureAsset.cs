using EmptyEngine.Core;
using EmptyEngine.ObjectModel;

namespace EmptyEngine.Graphics;

/// <summary>1 ピクセルの形式</summary>
/// <remarks>2 は <see cref="TextureDataEncoding"/> を分ける前の圧縮テクスチャが使っていた値なので、再利用しない。</remarks>
public enum TexturePixelFormat
{
    /// <summary>4 チャンネル 8bit 正規化</summary>
    Rgba8Unorm = 1,

    /// <summary>1 チャンネル半精度浮動小数点（符号付きの値をそのまま持てる）</summary>
    R16Float = 3,

    /// <summary>2 チャンネル半精度浮動小数点（符号付きの値をそのまま持てる）</summary>
    Rg16Float = 4,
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

    private byte[]? _writablePixels;

    /// <summary><see cref="SetPixels"/> のたびに進む版数（描画側が再転送の要否を決めるのに使う）</summary>
    public int Version { get; private set; }

    /// <summary>実行時に <see cref="SetPixels"/> で中身を書き換えられるテクスチャの生成</summary>
    public static TextureAsset CreateWritable(int width, int height, TexturePixelFormat format)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));

        var pixels = new byte[width * height * BytesPerPixel(format)];
        return new TextureAsset
        {
            Width = width,
            Height = height,
            Format = format,
            Pixels = new WritablePixels(pixels),
            _writablePixels = pixels,
        };
    }

    /// <summary>全ピクセルの書き換え（GPU へは次の描画で反映される）</summary>
    /// <remarks>反映されるのは、描画側が共有キャッシュから借りているテクスチャだけ。自前で GPU テクスチャを作った側は作り直すこと。</remarks>
    /// <param name="pixels">上の行から詰めて並べた、テクスチャ全体のバイト列</param>
    /// <exception cref="InvalidOperationException"><see cref="CreateWritable"/> で作ったテクスチャではない</exception>
    public void SetPixels(ReadOnlySpan<byte> pixels)
    {
        if (_writablePixels is null)
            throw new InvalidOperationException("Only textures made by CreateWritable can be rewritten.");
        if (pixels.Length != _writablePixels.Length)
            throw new ArgumentException($"Expected {_writablePixels.Length} bytes but got {pixels.Length}.", nameof(pixels));

        pixels.CopyTo(_writablePixels);
        Version++;
    }

    /// <summary>展開した状態の 1 ピクセルあたりのバイト数</summary>
    public static int BytesPerPixel(TexturePixelFormat format) => format switch
    {
        TexturePixelFormat.Rgba8Unorm => 4,
        TexturePixelFormat.R16Float => 2,
        TexturePixelFormat.Rg16Float => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown pixel format."),
    };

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

    private sealed class WritablePixels(byte[] pixels) : IAssetBinary
    {
        public long Length => pixels.Length;

        public Stream OpenRead() => new MemoryStream(pixels, writable: false);
    }
}
