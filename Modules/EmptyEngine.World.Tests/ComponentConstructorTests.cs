using EmptyEngine.ObjectModel;
using EmptyEngine.Serialization;
using EmptyEngine.Storage;
using EmptyEngine.Tests;
using Xunit;

namespace EmptyEngine.World.Tests;

/// <summary>ヒエラルキー構築時のコンストラクタ呼び出しと DI 注入の契約検証</summary>
public sealed class ComponentConstructorTests
{
    /// <summary>テスト用の最小コンテナ</summary>
    private sealed class Services(params object[] instances) : IServiceProvider
    {
        public object? GetService(Type serviceType)
            => Array.Find(instances, i => serviceType.IsInstanceOfType(i));
    }

    private static byte[] SceneWith(params ComponentData[] components)
        => SceneBlob.Encode([new RootInstanceData("inst", new ObjectData("obj", "O", components, []))]);

    private static ComponentData Component(IAttachable component)
        => new(component.GetType().FullName!, component);

    private static T Attached<T>(SceneWorld world) where T : class, IAttachable
        => Assert.IsType<T>(((IObject)world.Roots[0]).GetAttachable<T>());

    [Fact]
    public void Only_components_new_to_the_world_get_new_instances()
    {
        byte[] initial = SceneWith(Component(new CtorProbe { Value = 5 }));
        byte[] updated = SceneWith(Component(new CtorProbe { Value = 6 }));
        byte[] added = SceneWith(Component(new CtorProbe { Value = 6 }), Component(new CtorProbe { Value = 9 }));
        using var world = new SceneWorld();

        world.DeserializeSceneNow(initial, isPlaying: true);
        CtorProbe first = Attached<CtorProbe>(world);
        Assert.True(first.CtorRan);
        Assert.Equal(5, first.Value);

        world.DeserializeSceneNow(updated, isPlaying: true);
        Assert.Same(first, Attached<CtorProbe>(world));
        Assert.Equal(6, first.Value);

        world.DeserializeSceneNow(added, isPlaying: true);
        CtorProbe[] components = world.Roots[0].GetAllAttachables().OfType<CtorProbe>().ToArray();
        Assert.Same(first, components[0]);
        Assert.True(components[1].CtorRan);
        Assert.Equal(new[] { 6, 9 }, components.Select(c => c.Value));
    }

    [Fact]
    public void Constructor_parameters_are_resolved_from_the_container()
    {
        var clock = new Clock();
        var world = new SceneWorld(assetResolver: null, log: null, services: new Services(clock));

        world.DeserializeSceneNow(SceneWith(Component(new InjectedProbe(clock))), isPlaying: true);

        Assert.Same(clock, Attached<InjectedProbe>(world).Clock);
    }

    [Fact]
    public void Unresolvable_parameter_reports_the_component_type()
    {
        var world = new SceneWorld();

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => world.DeserializeSceneNow(SceneWith(Component(new InjectedProbe(new Clock()))), isPlaying: true));

        Assert.Contains(typeof(InjectedProbe).FullName!, error.Message);
    }

    [Fact]
    public void Instantiate_runs_the_constructor_on_the_copy()
    {
        byte[] scene = SceneWith(Component(new CtorProbe { Value = 1 }));
        var world = new SceneWorld();
        world.DeserializeSceneNow(scene, isPlaying: true);
        int before = CtorProbe.Constructed;

        IObject copy = world.Instantiate(world.Roots[0]);

        Assert.Equal(before + 1, CtorProbe.Constructed);
        Assert.NotSame(Attached<CtorProbe>(world), copy.GetAttachable<CtorProbe>());
        Assert.True(copy.GetAttachable<CtorProbe>()!.CtorRan);
    }

    [Fact]
    public void Polymorphic_values_are_constructed_from_the_container_on_load_edit_and_copy()
    {
        var clock = new Clock();
        var world = new SceneWorld(assetResolver: null, log: null, services: new Services(clock));
        byte[] Scene(int value) => SceneWith(Component(new NestedHolder
        {
            Steps = [new InjectedGroup(new Clock()) { Steps = [new InjectedStep(new Clock()) { Value = value }] }],
        }));

        void Verify(IObject owner, int value)
        {
            var group = Assert.IsType<InjectedGroup>(Assert.Single(owner.GetAttachable<NestedHolder>()!.Steps));
            Assert.Same(clock, group.Clock);
            var step = Assert.IsType<InjectedStep>(Assert.Single(group.Steps));
            Assert.Same(clock, step.Clock);
            Assert.Equal(value, step.Value);
        }

        world.DeserializeSceneNow(Scene(1), isPlaying: true);
        Verify(world.Roots[0], 1);

        world.DeserializeSceneNow(Scene(2), isPlaying: true);
        Verify(world.Roots[0], 2);

        IObject copy = world.Instantiate(world.Roots[0]);
        IObject copyOfCopy = world.Instantiate(copy);
        Verify(copy, 2);
        Verify(copyOfCopy, 2);
        Assert.NotSame(
            copy.GetAttachable<NestedHolder>()!.Steps[0], copyOfCopy.GetAttachable<NestedHolder>()!.Steps[0]);

        // コードから直接作って差した値も、複製先のコンテナから組み直す。
        copy.GetAttachable<NestedHolder>()!.Steps =
            [new InjectedGroup(new Clock()) { Steps = [new InjectedStep(new Clock()) { Value = 4 }] }];
        Verify(world.Instantiate(copy), 4);
    }

    [Fact]
    public void Polymorphic_value_without_its_dependency_reports_its_type()
    {
        byte[] scene = SceneWith(Component(new NestedHolder { Steps = [new InjectedStep(new Clock())] }));

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => new SceneWorld().DeserializeSceneNow(scene, isPlaying: true));

        Assert.Contains(typeof(InjectedStep).FullName!, error.Message);
    }

    [Fact]
    public void Polymorphic_values_in_assets_are_constructed_on_load_and_update()
    {
        var clock = new Clock();
        var services = new Services(clock);
        using var store = AssetStorage.FromDirectory(Path.GetTempPath());
        Stream Artifact(int value)
        {
            var stream = new MemoryStream();
            AssetBlob.SerializeTo(stream, new NestedAsset { Step = new InjectedStep(new Clock()) { Value = value } });
            stream.Position = 0;
            return stream;
        }

        var asset = Assert.IsType<NestedAsset>(AssetBlob.Deserialize(store, "a", Artifact(1), services));
        Assert.Same(clock, Assert.IsType<InjectedStep>(asset.Step).Clock);

        Assert.True(AssetBlob.UpdateInto(asset, store, "a", Artifact(2), services));
        var updated = Assert.IsType<InjectedStep>(asset.Step);
        Assert.Same(clock, updated.Clock);
        Assert.Equal(2, updated.Value);
    }

    [Fact]
    public void Polymorphic_value_keeps_constructor_defaults_for_missing_keys()
    {
        byte[] wire = MessagePack.MessagePackSerializer.ConvertFromJson(
            "{\"Steps\":[{\"" + typeof(DefaultedStep).FullName + "\":{}}]}");

        var holder = (NestedHolder)TypeSerializers.Deserialize(typeof(NestedHolder), wire);

        Assert.Equal(3, Assert.IsType<DefaultedStep>(Assert.Single(holder.Steps)).Value);
    }
}

[Polymorphic]
public interface INestedStep;

public sealed class NestedHolder : IAttachable
{
    public INestedStep[] Steps { get; set; } = [];
}

[Asset]
public sealed class NestedAsset
{
    public INestedStep? Step { get; set; }
}

public sealed class InjectedStep(Clock clock) : INestedStep
{
    private readonly Clock _clock = clock;

    public Clock Clock => _clock;

    public int Value { get; set; }
}

/// <summary>中にも依存を求める実装を持つ実装</summary>
public sealed class InjectedGroup(Clock clock) : INestedStep
{
    private readonly Clock _clock = clock;

    public Clock Clock => _clock;

    public INestedStep[] Steps { get; set; } = [];
}

public sealed class DefaultedStep : INestedStep
{
    public int Value { get; set; } = 3;
}

/// <summary>ctor が走ったか（＋走った回数）を観測するコンポーネント</summary>
public sealed class CtorProbe : IAttachable
{
    public static int Constructed;

    private readonly bool _ctorRan;

    public CtorProbe()
    {
        _ctorRan = true;
        Constructed++;
    }

    /// <summary>計算プロパティ＝シリアライズ契約の対象外</summary>
    public bool CtorRan => _ctorRan;

    public int Value { get; set; }
}

/// <summary>DI コンテナから引く依存</summary>
public sealed class Clock
{
    public int Frame { get; set; }
}

/// <summary>引数付き ctor を持つコンポーネント</summary>
public sealed class InjectedProbe(Clock clock) : IAttachable
{
    private readonly Clock _clock = clock;

    public Clock Clock => _clock;

    public int Value { get; set; }
}
