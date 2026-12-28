using EmptyEngine.Editor.ViewModels.Inspector;
using Microsoft.AspNetCore.Components;

namespace EmptyEngine.Editor.Components.Inspector;

/// <summary>特定の型のフィールドを描く専用の編集欄の基底</summary>
/// <remarks>
/// 見出しも含めた欄の全体を描く。中のメンバは <see cref="FieldViewModel.Get"/> で引き、<c>FieldEditor</c> に渡して描く
/// （<see cref="Field"/> 自身を渡すと、この編集欄がまた選ばれて終わらない）。
/// </remarks>
public abstract class FieldEditorBase : ObservingComponentBase
{
    private FieldViewModel? _bound;

    /// <summary>編集するフィールド</summary>
    [Parameter, EditorRequired] public FieldViewModel Field { get; set; } = null!;

    /// <summary>横並びの組の一員として幅を詰めて描くか</summary>
    [Parameter] public bool Compact { get; set; }

    protected sealed override void OnParametersSet()
    {
        if (ReferenceEquals(_bound, Field)) return;

        Unobserve();
        _bound = Field;
        Observe(Field);
        ObserveCollection(Field.Children);
        OnFieldBound();
    }

    /// <summary>編集するフィールドが決まった（差し替わった）とき</summary>
    protected virtual void OnFieldBound()
    {
    }
}
