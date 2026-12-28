using System.Text;
using EmptyEngine.Editor;
using EmptyEngine.Editor.Assets;
using EmptyEngine.Editor.Authoring;
using EmptyEngine.Editor.Catalog;
using EmptyEngine.Editor.Components.Inspector;
using EmptyEngine.Editor.Hosting;
using EmptyEngine.Editor.Inspection;
using EmptyEngine.Editor.ViewModels.Inspector;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Xunit;

namespace EmptyEngine.Tests;

/// <summary>フィールドの型ごとの専用の編集欄（<see cref="FieldEditorForAttribute"/>）の選択と描画の検証</summary>
public sealed class CustomFieldEditorTests
{
    private const string Catalog = """
        { "$defs": {
          "Game.Source": { "x-kind": "struct", "x-attachable": true, "properties": {
            "Speed": { "$ref": "#/$defs/Game.Range" }, "Many": { "$ref": "#/$defs/Game.Range%5B%5D" },
            "Shape": { "$ref": "#/$defs/IShape" }, "Plain": { "$ref": "#/$defs/float" },
            "Link": { "$ref": "#/$defs/link" } } },
          "Game.Range": { "x-kind": "struct", "properties": { "Min": { "$ref": "#/$defs/float" } } },
          "Game.Range[]": { "x-kind": "array", "items": { "$ref": "#/$defs/Game.Range" } },
          "IShape": { "x-kind": "union", "x-nullable": true, "properties": { "Game.Range": { "$ref": "#/$defs/Game.Range" } } },
          "link": { "type": "string", "x-kind": "assetRef", "x-target": "Game.Range" },
          "float": { "x-kind": "float" } } }
        """;

    private static readonly ObjectSchema Schema = Assert.Single(
        TypeCatalogDocument.Parse(Encoding.UTF8.GetBytes(Catalog), NullLogger.Instance).Types, entry => entry.Attachable).Schema;

    [Fact]
    public async Task Fields_of_the_type_are_drawn_by_the_custom_editor_wherever_they_appear()
    {
        var range = new FieldValue();
        range.Add("Min", new FieldValue { Real = 4 });
        var many = new FieldValue();
        many.Items.Add(range.Clone());
        many.Items.Add(range.Clone());
        var shape = new FieldValue();
        shape.Add("Game.Range", range.Clone());

        Assert.Equal(1, Count(await Render("Speed", range)));
        Assert.Equal(2, Count(await Render("Many", many)));
        Assert.Equal(1, Count(await Render("Shape", shape)));
        Assert.Equal(0, Count(await Render("Plain", new FieldValue { Real = 1 })));
        Assert.Equal(0, Count(await Render("Link", new FieldValue { Text = "key" })));

        static int Count(string html) => html.Split("custom-range").Length - 1;
    }

    [Fact]
    public async Task A_member_can_be_drawn_by_the_default_editor_under_another_label()
    {
        var range = new FieldValue();
        range.Add("Min", new FieldValue { Real = 4 });

        string html = await Render("Speed", range);

        Assert.Contains(">Speed</label>", html);
        Assert.DoesNotContain(">Min</label>", html);
        Assert.Contains("value=\"4\"", html);
    }

    [Fact]
    public void Conflicting_or_unusable_editors_are_rejected()
    {
        FieldEditorForAttribute[] claim = [new("Game.Range")];

        Assert.Throws<InvalidOperationException>(
            () => new FieldEditorRegistry([(typeof(RangeEditor), claim), (typeof(OtherRangeEditor), claim)]));
        Assert.Throws<InvalidOperationException>(() => new FieldEditorRegistry([(typeof(DefaultInspector), claim)]));
    }

    private static async Task<string> Render(string name, FieldValue value)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<EditorDispatcher>();
        services.AddSingleton<AssetCatalog>();
        services.AddSingleton<IJSRuntime, NoJs>();
        services.AddSingleton(EditorFixture.NewEditor());
        services.AddSingleton(new FieldEditorRegistry([(typeof(RangeEditor), [new FieldEditorForAttribute("Game.Range")])]));
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());

        var field = new FieldViewModel(name, Schema.Fields[name], value);
        return await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<FieldEditor>(
            ParameterView.FromDictionary(new Dictionary<string, object?> { ["Field"] = field }))).ToHtmlString());
    }

    private class RangeEditor : FieldEditorBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "div");
            builder.AddAttribute(1, "class", "custom-range");
            builder.OpenComponent<FieldEditor>(2);
            builder.AddComponentParameter(3, "Field", Field.Get("Min"));
            builder.AddComponentParameter(4, "Label", Field.Name);
            builder.CloseComponent();
            builder.CloseElement();
        }
    }

    private sealed class OtherRangeEditor : RangeEditor;

    private sealed class NoJs : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => throw new NotSupportedException();

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
            => throw new NotSupportedException();
    }
}
