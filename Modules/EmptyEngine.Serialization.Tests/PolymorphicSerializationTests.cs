using EmptyEngine.ObjectModel;
using MessagePack;
using Xunit;

namespace EmptyEngine.Serialization.Tests;

[Polymorphic]
public interface ITestBehaviour;

public sealed class TestCurve : ITestBehaviour
{
    public float Speed { get; set; } = 2f;
    public float[] Keys { get; set; } = [];
}

public struct TestShift : ITestBehaviour
{
    public int X;
}

public sealed class TestPause : ITestBehaviour;

/// <summary>自分のインターフェースを中に持つ実装</summary>
public sealed class TestRepeat : ITestBehaviour
{
    public int Count { get; set; }
    public ITestBehaviour[] Steps { get; set; } = [];
}

/// <summary>別の [Polymorphic] から先に辿られる実装を、具象型としても持つ部品</summary>
public sealed class TestPolymorphicHolder : IAttachable
{
    public TestRepeat? Direct { get; set; }
    public ITestBehaviour? Single { get; set; }
    public ITestBehaviour?[] Many { get; set; } = [];
    public List<ITestBehaviour> Listed { get; set; } = [];
}

/// <summary><c>[Polymorphic]</c> なメンバが実装の型ごと往復・複製できることの検証</summary>
public sealed class PolymorphicSerializationTests
{
    private static TestPolymorphicHolder RoundTrip(TestPolymorphicHolder holder) =>
        (TestPolymorphicHolder)TypeSerializers.Deserialize(
            typeof(TestPolymorphicHolder), TypeSerializers.Serialize(typeof(TestPolymorphicHolder), holder));

    [Fact]
    public void Class_struct_empty_and_null_values_keep_their_implementation()
    {
        TestPolymorphicHolder restored = RoundTrip(new TestPolymorphicHolder
        {
            Single = new TestShift { X = 7 },
            Many = [new TestCurve { Speed = 5, Keys = [1, 2] }, null, new TestPause()],
            Listed = [new TestShift { X = 3 }],
        });

        Assert.Equal(7, Assert.IsType<TestShift>(restored.Single).X);
        var curve = Assert.IsType<TestCurve>(restored.Many[0]);
        Assert.Equal(5, curve.Speed);
        Assert.Equal([1f, 2f], curve.Keys);
        Assert.Null(restored.Many[1]);
        Assert.IsType<TestPause>(restored.Many[2]);
        Assert.Equal(3, Assert.IsType<TestShift>(Assert.Single(restored.Listed)).X);
    }

    [Fact]
    public void An_implementation_can_hold_its_own_interface()
    {
        TestPolymorphicHolder restored = RoundTrip(new TestPolymorphicHolder
        {
            Direct = new TestRepeat { Steps = [new TestPause()] },
            Single = new TestRepeat { Count = 2, Steps = [new TestRepeat { Steps = [new TestShift { X = 9 }] }] },
        });

        var inner = Assert.IsType<TestRepeat>(Assert.IsType<TestRepeat>(restored.Single).Steps[0]);
        Assert.Equal(9, Assert.IsType<TestShift>(inner.Steps[0]).X);
        Assert.IsType<TestPause>(restored.Direct!.Steps[0]);
    }

    [Fact]
    public void Deep_copies_do_not_share_the_values()
    {
        ITypeSerializer serializer = TypeSerializers.For(typeof(TestPolymorphicHolder));
        var source = new TestPolymorphicHolder
        {
            Single = new TestShift { X = 1 },
            Many = [new TestRepeat { Steps = [new TestCurve { Keys = [1] }] }],
        };
        var copy = new TestPolymorphicHolder();

        serializer.CopyDeep(copy, source, services: null);

        Assert.NotSame(source.Single, copy.Single);
        Assert.Equal(1, Assert.IsType<TestShift>(copy.Single).X);
        var original = (TestCurve)((TestRepeat)source.Many[0]!).Steps[0];
        var copied = (TestCurve)((TestRepeat)copy.Many[0]!).Steps[0];
        Assert.NotSame(original, copied);
        original.Keys[0] = 5;
        Assert.Equal(1, copied.Keys[0]);
    }

    [Theory]
    [InlineData("Game.Removed")]
    [InlineData("EmptyEngine.Serialization.Tests.TestPolymorphicHolder")]
    public void A_name_that_is_not_an_implementation_is_rejected_by_name(string name)
    {
        byte[] wire = MessagePackSerializer.ConvertFromJson("{\"Single\":{\"" + name + "\":{}}}");

        var error = Assert.Throws<MessagePackSerializationException>(
            () => TypeSerializers.Deserialize(typeof(TestPolymorphicHolder), wire));

        Assert.Contains(name, error.Message);
    }
}
