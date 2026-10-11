using EmptyEngine.Core;

namespace EmptyEngine.Wesl.Editor;

/// <summary>インポータがその場でリンクした WGSL を本体として公開する <see cref="IAssetBinary"/></summary>
internal sealed class LinkedShaderBinary(byte[] bytes) : IAssetBinary
{
    public long Length => bytes.Length;

    public Stream OpenRead() => new MemoryStream(bytes, writable: false);
}
