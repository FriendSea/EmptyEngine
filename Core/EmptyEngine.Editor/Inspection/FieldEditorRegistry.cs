using EmptyEngine.Editor.Authoring;
using EmptyEngine.Editor.Components.Inspector;

namespace EmptyEngine.Editor.Inspection;

/// <summary><see cref="FieldEditorForAttribute"/> の付いたコンポーネントの、フィールドの型への割り当て</summary>
public sealed class FieldEditorRegistry
{
    private readonly Dictionary<string, Type> _byTypeName = new(StringComparer.Ordinal);

    internal FieldEditorRegistry(IEnumerable<(Type Component, FieldEditorForAttribute[] Attributes)> annotated)
    {
        foreach ((Type component, FieldEditorForAttribute[] attributes) in annotated)
        {
            if (!component.IsSubclassOf(typeof(FieldEditorBase)))
                throw new InvalidOperationException(
                    $"'{component.FullName}' has [FieldEditorFor] but does not inherit '{typeof(FieldEditorBase).FullName}'.");

            foreach (FieldEditorForAttribute attribute in attributes)
            {
                if (_byTypeName.TryGetValue(attribute.TypeName, out Type? taken) && taken != component)
                    throw new InvalidOperationException(
                        $"Two field editors claim '{attribute.TypeName}': '{taken.FullName}' and " +
                        $"'{component.FullName}'. Remove one [FieldEditorFor] or narrow it to a different type.");

                _byTypeName[attribute.TypeName] = component;
            }
        }
    }

    /// <summary>この型のフィールドを描く専用のコンポーネント（無ければ <c>null</c>）</summary>
    /// <remarks>参照の型名は指す先の型なので、照合しない。</remarks>
    public Type? Resolve(FieldTypeInfo type) =>
        type.Kind is FieldKind.Map or FieldKind.Union or FieldKind.Enum ? _byTypeName.GetValueOrDefault(type.TypeName) : null;
}
