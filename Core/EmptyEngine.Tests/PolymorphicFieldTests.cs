using System.Text;
using System.Text.Json;
using EmptyEngine.Editor.Authoring;
using EmptyEngine.Editor.Catalog;
using EmptyEngine.Editor.ViewModels.Inspector;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EmptyEngine.Tests;

/// <summary>null にできる union（C# の <c>[Polymorphic]</c>）の読み取りとバリアントの切り替えの検証</summary>
public sealed class PolymorphicFieldTests
{
    private const string Repeat = """
        "Game.Repeat": { "x-kind": "struct", "title": "Repeat",
          "default": { "Count": 3, "Steps": [ { "Game.Curve": { "Speed": 2 } } ] },
          "properties": { "Count": { "$ref": "#/$defs/int" }, "Steps": { "$ref": "#/$defs/IBehaviour%5B%5D" } } }
        """;

    private const string Union = """
        "IBehaviour": { "x-kind": "union", "x-nullable": true, "properties": {
          "Game.Curve": { "$ref": "#/$defs/Game.Curve" }, "Game.Repeat": { "$ref": "#/$defs/Game.Repeat" } } }
        """;

    private const string Rest = """
        "Game.Source": { "x-kind": "struct", "x-attachable": true, "default": { "Behaviour": null, "Many": [] },
          "properties": { "Behaviour": { "$ref": "#/$defs/IBehaviour" }, "Many": { "$ref": "#/$defs/IBehaviour%5B%5D" } } },
        "Game.Curve": { "x-kind": "struct", "default": { "Speed": 2 }, "properties": { "Speed": { "$ref": "#/$defs/float" } } },
        "IBehaviour[]": { "x-kind": "array", "items": { "$ref": "#/$defs/IBehaviour" } },
        "float": { "x-kind": "float" }, "int": { "x-kind": "int" }
        """;

    private static ObjectSchema Source(params string[] defs) =>
        Assert.Single(
            TypeCatalogDocument.Parse(
                Encoding.UTF8.GetBytes("{\"$defs\":{" + string.Join(",", defs) + "}}"), NullLogger.Instance).Types,
            entry => entry.Attachable).Schema;

    private static FieldViewModel Behaviour() => new("Behaviour", Source(Rest, Union, Repeat).Fields["Behaviour"], FieldValue.Nil());

    /// <summary>循環のどこから読み始めても、バリアントも既定値も欠けない</summary>
    [Fact]
    public void A_variant_that_contains_its_own_union_resolves_in_any_order()
    {
        string[][] orders = [[Rest, Union, Repeat], [Repeat, Rest, Union], [Union, Repeat, Rest]];
        foreach (string[] order in orders)
        {
            FieldTypeInfo union = Source(order).Fields["Behaviour"];
            Assert.Equal(["Game.Curve", "Game.Repeat"], union.Members!.Keys);

            FieldTypeInfo inner = union.Member("Game.Repeat").Member("Steps").Element!;
            Assert.Equal(["Game.Curve", "Game.Repeat"], inner.Members!.Keys);

            FieldValue step = Assert.Single(union.CreateVariant("Game.Repeat").Get("Game.Repeat")!.Get("Steps")!.Items);
            Assert.Equal(2, step.Get("Game.Curve")!.Get("Speed")!.Real);
        }
    }

    [Fact]
    public void Unset_is_the_default_and_a_new_element_starts_unset()
    {
        ObjectSchema schema = Source(Rest, Union, Repeat);
        Assert.True(schema.Fields["Behaviour"].CreateDefault().IsNull);

        var many = new FieldViewModel("Many", schema.Fields["Many"], new FieldValue());
        many.AddArrayElement();
        Assert.Equal(string.Empty, Assert.Single(many.Children).VariantValue);
        Assert.Equal("[null]", FieldJson.Encode(many.Capture(), schema.Fields["Many"])!.ToJsonString());
    }

    [Fact]
    public void Switching_variants_starts_from_the_defaults_of_the_new_type_and_can_be_cleared()
    {
        FieldViewModel field = Behaviour();
        field.VariantValue = "Game.Repeat";
        Assert.Equal(3, field.Capture().Get("Game.Repeat")!.Get("Count")!.Integer);

        field.VariantValue = "Game.Curve";
        Assert.Equal("Curve", field.DisplayText);
        Assert.Equal(["Game.Curve"], field.Capture().Entries.Select(entry => entry.Key));
        field.Children[0].Children[0].NumericValue = 8;
        Assert.Equal(8, field.Capture().Get("Game.Curve")!.Get("Speed")!.Real);

        field.VariantValue = string.Empty;
        Assert.True(field.Capture().IsNull);
    }

    [Fact]
    public void Switching_is_reported_as_one_edit_and_a_read_only_field_does_not_switch()
    {
        FieldTypeInfo type = Source(Rest, Union, Repeat).Fields["Behaviour"];
        var edits = new List<string?>();
        var field = new FieldViewModel("Behaviour", type, FieldValue.Nil(), edits.Add);

        field.VariantValue = "Game.Curve";
        field.VariantValue = "Game.Curve";
        field.MarkReadOnly();
        field.VariantValue = string.Empty;

        Assert.Equal(["Behaviour"], edits);
        Assert.Equal("Game.Curve", field.VariantValue);
    }

    /// <summary>実装が消えても、選び直すまで元の値を失わない</summary>
    [Fact]
    public void An_undeclared_variant_is_shown_and_kept_until_another_is_chosen()
    {
        var gone = new FieldValue();
        gone.Add("Game.Gone", new FieldValue { Integer = 5 });
        FieldViewModel field = Behaviour();

        field.Apply(gone);
        Assert.Equal("Game.Gone", field.VariantValue);
        Assert.Equal(5, field.Capture().Get("Game.Gone")!.Integer);

        field.VariantValue = "Game.Curve";
        Assert.Equal(["Game.Curve"], field.Capture().Entries.Select(entry => entry.Key));
    }

    [Fact]
    public void Loading_an_undeclared_variant_names_it()
    {
        using var json = JsonDocument.Parse("""{ "Game.Gone": {} }""");
        var error = Assert.Throws<InvalidDataException>(
            () => FieldJson.Decode(json.RootElement, Source(Rest, Union, Repeat).Fields["Behaviour"]));
        Assert.Contains("Game.Gone", error.Message);
    }

    /// <summary>実装へ後から足したメンバは、選択中の値へも既定値で補う</summary>
    [Fact]
    public void Missing_members_inside_a_variant_are_filled_from_its_defaults()
    {
        ObjectSchema schema = Source(Rest, Union, Repeat);
        using var json = JsonDocument.Parse("""{ "Many": [ { "Game.Curve": {} } ] }""");
        FieldValue data = FieldJson.Decode(json.RootElement, schema.Root);

        schema.FillMissing(data);

        Assert.Equal(2, data.Get("Many")!.Items[0].Get("Game.Curve")!.Get("Speed")!.Real);
    }
}
