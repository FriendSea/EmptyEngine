namespace EmptyEngine.ObjectModel;

/// <summary>この型のメンバへ、どの実装を入れたかごと保存するインターフェースのマーカー</summary>
/// <remarks>
/// 値は実装の完全修飾名を添えて保存する。実装は class でも struct でもよいが、名前を変えると保存済みの値を読めなくなる。
/// 実装のコンストラクタの引数は、コンポーネントと同じく DI コンテナから解決する。
/// コンポーネント（<see cref="IAttachable"/>）とジェネリック型は候補にならない。
/// </remarks>
[AttributeUsage(AttributeTargets.Interface)]
public sealed class PolymorphicAttribute : Attribute;
