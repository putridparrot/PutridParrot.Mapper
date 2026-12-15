using Microsoft.Extensions.DependencyInjection;
using PutridParrot.Mapper.QueryableExtensions;

namespace PutridParrot.Mapper.Tests.Profiles;

/// <summary>
/// Cyclic graphs, combined AddMapper calls, maps from interfaces and string to enum conversion.
/// Maps are declared inline because assembly scanning tests pick up every Profile in this project.
/// </summary>
[TestFixture]
public class BehaviourTests
{
    #region Cyclic graphs

    private static Node CreateCycle()
    {
        var root = new Node { Name = "root" };
        root.Children.Add(new Node { Name = "child", Parent = root });
        return root;
    }

    [Test]
    public void Profile_CyclicGraph_WithoutPreserveReferences_ThrowsInsteadOfOverflowing()
    {
        var mapper = new MapperConfiguration(cfg => cfg.CreateMap<Node, NodeModel>()).CreateMapper();

        var ex = Assert.Throws<MappingException>(() => mapper.Map<NodeModel>(CreateCycle()));

        Assert.That(ex!.Message, Does.Contain("PreserveReferences"));
    }

    [Test]
    public void AttributeMapper_CyclicGraph_WithoutPreserveReferences_ThrowsInsteadOfOverflowing()
    {
        var ex = Assert.Throws<MappingException>(() => new UntrackedNodeMapper().Map(CreateCycle()));

        Assert.That(ex!.Message, Does.Contain("PreserveReferences"));
    }

    [Test]
    public void DeepAcyclicGraph_StillMaps()
    {
        var mapper = new MapperConfiguration(cfg => cfg.CreateMap<Node, NodeModel>()).CreateMapper();
        var root = new Node();
        for (var i = 0; i < 500; i++)
            root = new Node { Children = { root } };

        var depth = 0;
        for (var model = mapper.Map<NodeModel>(root); model.Children.Count > 0; model = model.Children[0])
            depth++;

        Assert.That(depth, Is.EqualTo(500));
    }

    #endregion

    #region Combined AddMapper calls

    [Test]
    public void AddMapper_CalledTwice_CombinesMaps()
    {
        using var provider = new ServiceCollection()
            .AddMapper(cfg => cfg.AddProfile<CustomerProfile>())
            .AddMapper(cfg => cfg.AddProfile<ContactProfile>())
            .BuildServiceProvider();

        var mapper = provider.GetRequiredService<IMapper>();

        Assert.That(mapper.Map<OrderDto>(new Order { Id = 1 }).Id, Is.EqualTo(1));
        Assert.That(mapper.Map<ContactDto>(new Contact { Name = "c" }).Name, Is.EqualTo("c"));
    }

    [Test]
    public void AddMapper_SameProfileInSeveralCalls_IsUsedOnce()
    {
        using var provider = new ServiceCollection()
            .AddMapper(cfg => cfg.AddProfile<ContactProfile>())
            .AddMapper(cfg => cfg.AddProfile<ContactProfile>())
            .AddMapper(typeof(ContactProfile))
            .AddMapper(typeof(ContactProfile))
            .BuildServiceProvider();

        Assert.DoesNotThrow(() => provider.GetRequiredService<IMapper>());
    }

    [Test]
    public void AddMapper_ConflictingMapsInSeveralCalls_Throws()
    {
        using var provider = new ServiceCollection()
            .AddMapper(cfg => cfg.CreateMap<Order, OrderDto>())
            .AddMapper(cfg => cfg.CreateMap<Order, OrderDto>())
            .BuildServiceProvider();

        var ex = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IMapper>());

        Assert.That(ex!.Message, Does.Contain("Duplicate map"));
    }

    [Test]
    public void ScannedProfile_AlsoAddedExplicitly_IsUsedOnce([Values] bool scanFirst)
    {
        Assert.DoesNotThrow(() => new MapperConfiguration(cfg =>
        {
            if (scanFirst)
                cfg.AddMaps(typeof(ContactProfile));
            cfg.AddProfile<ContactProfile>();
            if (!scanFirst)
                cfg.AddMaps(typeof(ContactProfile));
        }));
    }

    #endregion

    #region Maps from interfaces

    [Test]
    public void InterfaceMap_AppliesToImplementation()
    {
        var mapper = new MapperConfiguration(cfg => cfg.CreateMap<INamed, NamedDto>()).CreateMapper();

        Assert.That(mapper.Map<NamedDto>(new Product { Name = "p" }).Name, Is.EqualTo("p"));
        Assert.That(mapper.Map<Product, NamedDto>(new Product { Name = "p" }).Name, Is.EqualTo("p"));
        Assert.That(mapper.Map<List<NamedDto>>(new List<Product> { new() { Name = "p" } }).Single().Name, Is.EqualTo("p"));
    }

    [Test]
    public void InterfaceMap_MostSpecificInterfaceWins_AndClassMapsComeFirst()
    {
        var interfaces = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<INamed, NamedDto>();
            cfg.CreateMap<ITitled, NamedDto>().ForMember(d => d.Name, o => o.MapFrom(s => s.Title));
        }).CreateMapper();
        var withClass = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<ITitled, NamedDto>().ForMember(d => d.Name, o => o.MapFrom(s => s.Title));
            cfg.CreateMap<Product, NamedDto>();
        }).CreateMapper();
        var product = new Product { Name = "name", Title = "title" };

        Assert.That(interfaces.Map<NamedDto>(product).Name, Is.EqualTo("title"));
        Assert.That(withClass.Map<NamedDto>(product).Name, Is.EqualTo("name"));
    }

    [Test]
    public void InterfaceMap_Ambiguous_ThrowsUnlessTheStaticTypeDecides()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<INamed, NamedDto>();
            cfg.CreateMap<ICoded, NamedDto>().ForMember(d => d.Name, o => o.MapFrom(s => s.Code));
        }).CreateMapper();
        var product = new Product { Name = "name", Code = "code" };

        var ex = Assert.Throws<MappingException>(() => mapper.Map<NamedDto>(product));

        Assert.That(ex!.Message, Does.Contain(nameof(INamed)).And.Contain(nameof(ICoded)));
        Assert.That(mapper.Map<ICoded, NamedDto>(product).Name, Is.EqualTo("code"));
    }

    #endregion

    #region Required members

    [Test]
    public void RequiredMember_IsMappedOntoExistingDestination_AndAfterConstructUsing()
    {
        var mapper = new MapperConfiguration(cfg => cfg.CreateMap<Order, RequiredDto>()).CreateMapper();
        var constructing = new MapperConfiguration(cfg => cfg.CreateMap<Order, RequiredDto>()
            .ConstructUsing(s => new RequiredDto { Id = -1, Total = -1 })).CreateMapper();
        var existing = new RequiredDto { Id = 1, Total = 1 };

        mapper.Map(new Order { Id = 3, Total = 4 }, existing);

        Assert.That((existing.Id, existing.Total), Is.EqualTo((3, 1m)), "required is updated, init-only can't be");
        Assert.That(constructing.Map<RequiredDto>(new Order { Id = 3 }).Id, Is.EqualTo(3));
        Assert.That(mapper.Map<RequiredDto>(new Order { Id = 3, Total = 4 }).Total, Is.EqualTo(4m));
    }

    [Test]
    public void RequiredMember_MapFrom_RunsOnceForANewObject()
    {
        var calls = 0;
        var mapper = new MapperConfiguration(cfg => cfg.CreateMap<Order, RequiredDto>()
            .ForMember(d => d.Id, o => o.MapFrom(s => s.Id + Interlocked.Increment(ref calls) * 0))).CreateMapper();

        mapper.Map<RequiredDto>(new Order { Id = 3 });

        Assert.That(calls, Is.EqualTo(1));
    }

    #endregion

    #region String to enum

    [Test]
    public void StringToEnum_IgnoresCase()
    {
        var mapper = new MapperConfiguration(cfg => cfg.CreateMap<TextSource, StatusTarget>()).CreateMapper();

        Assert.That(mapper.Map<StatusTarget>(new TextSource { Value = "cLOSED" }).Value, Is.EqualTo(CustomerStatus.Closed));
        Assert.That(new[] { new TextSource { Value = "closed" } }.AsQueryable().ProjectTo<StatusTarget>(mapper.ConfigurationProvider).Single().Value,
            Is.EqualTo(CustomerStatus.Closed));
    }

    [Test]
    public void StringToEnum_MembersDifferingOnlyByCase_MatchExactly()
    {
        var mapper = new MapperConfiguration(cfg => cfg.CreateMap<TextSource, CaseTarget>()).CreateMapper();

        Assert.That(mapper.Map<CaseTarget>(new TextSource { Value = "Kilo" }).Value, Is.EqualTo(Prefix.Kilo));
        Assert.That(mapper.Map<CaseTarget>(new TextSource { Value = "kilo" }).Value, Is.EqualTo(Prefix.kilo));
    }

    #endregion
}

[Mapper]
public partial class UntrackedNodeMapper
{
    public partial NodeModel Map(Node source);
}

public interface INamed
{
    string? Name { get; }
}

public interface ITitled : INamed
{
    string? Title { get; }
}

public interface ICoded
{
    string? Code { get; }
}

public class Product : ITitled, ICoded
{
    public string? Name { get; set; }
    public string? Title { get; set; }
    public string? Code { get; set; }
}

public class NamedDto
{
    public string? Name { get; set; }
}

public class RequiredDto
{
    public required int Id { get; set; }
    public decimal Total { get; init; }
}

public class TextSource
{
    public string Value { get; set; } = "";
}

public class StatusTarget
{
    public CustomerStatus Value { get; set; }
}

public enum Prefix
{
    kilo,
    Kilo
}

public class CaseTarget
{
    public Prefix Value { get; set; }
}
