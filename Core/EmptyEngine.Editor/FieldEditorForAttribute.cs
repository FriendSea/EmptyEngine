namespace EmptyEngine.Editor;

/// <summary>この Razor コンポーネントが専用の編集欄として受け持つ、フィールドの型</summary>
/// <remarks>
/// コンポーネントは <see cref="Components.Inspector.FieldEditorBase"/> を継承する。その型のフィールドは、
/// どのコンポーネントやアセットの中にあっても（配列の要素や入れ子でも）この編集欄で描かれる。
/// 対象は struct・class・enum・union。参照と、数値などの組み込みの型は受け持てない。
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class FieldEditorForAttribute : Attribute
{
    /// <param name="typeName">受け持つ型のオーサリング側の型名</param>
    public FieldEditorForAttribute(string typeName) => TypeName = typeName;

    /// <param name="type">受け持つ型。型名はその <see cref="Type.FullName"/> を使う</param>
    public FieldEditorForAttribute(Type type)
        : this(type.FullName ?? throw new ArgumentException("The type has no full name.", nameof(type)))
    {
    }

    /// <summary>受け持つ型の名前</summary>
    public string TypeName { get; }
}
