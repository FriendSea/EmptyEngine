using MessagePack;

namespace EmptyEngine.Serialization;

/// <summary><c>[Polymorphic]</c> なインターフェース型の値の読み書きと複製</summary>
/// <remarks>ワイヤ上は <c>{ 実装の型名: 中身 }</c>。null は nil。</remarks>
public static class PolymorphicValues
{
    /// <summary>実装の型名を添えた書き出し</summary>
    public static void Write(ref MessagePackWriter writer, object? value, MessagePackSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNil();
            return;
        }

        ITypeSerializer serializer = TypeSerializers.For(value.GetType());
        writer.WriteMapHeader(1);
        writer.Write(serializer.TypeName);
        serializer.Write(ref writer, value, options);
    }

    /// <summary>添えられた型名の実装としての読み戻し</summary>
    /// <exception cref="MessagePackSerializationException">
    /// 型名に対応する実装が無い（改名・削除された）か、<typeparamref name="T"/> を実装していないとき
    /// </exception>
    public static T? Read<T>(ref MessagePackReader reader, MessagePackSerializerOptions options) where T : class
    {
        if (reader.TryReadNil())
            return null;

        int count = reader.ReadMapHeader();
        if (count != 1)
            throw new MessagePackSerializationException(
                $"A value of '{typeof(T)}' must name exactly one implementation, but {count} were found.");

        string name = reader.ReadString() ?? string.Empty;
        if (TypeSerializers.Lookup(name) is not { } serializer || !typeof(T).IsAssignableFrom(serializer.Type))
            throw new MessagePackSerializationException(
                $"'{name}' is not a known implementation of '{typeof(T)}'. It may have been renamed or removed.");

        object instance = serializer.CreateUninitialized();
        serializer.Read(ref reader, instance, options);
        return (T)instance;
    }

    /// <summary>複製元から独立した同じ実装の値</summary>
    public static T? Clone<T>(T? value) where T : class
    {
        if (value is null)
            return null;

        ITypeSerializer serializer = TypeSerializers.For(value.GetType());
        object copy = serializer.CreateUninitialized();
        serializer.CopyDeep(copy, value);
        return (T)copy;
    }
}
