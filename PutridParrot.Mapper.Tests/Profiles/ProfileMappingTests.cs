using Microsoft.Extensions.DependencyInjection;
using PutridParrot.Mapper.Tests.Generated;

namespace PutridParrot.Mapper.Tests.Profiles;

/// <summary>
/// The AutoMapper-compatible API: Profiles, CreateMap/ForMember, IMapper, DI registration.
/// </summary>
[TestFixture]
public class ProfileMappingTests
{
    private static IMapper CreateMapper(Action<IMapperConfigurationExpression> configure) =>
        new MapperConfiguration(configure).CreateMapper();

    private static IMapper CustomerMapper() => CreateMapper(cfg => cfg.AddProfile<CustomerProfile>());

    private static Customer CreateCustomer() => new()
    {
        Id = 42,
        FirstName = "Ada",
        LastName = "Lovelace",
        Email = "ada@example.com",
        Address = new Address { City = "London", ZipCode = "N1" },
        Orders = [new Order { Id = 1, Total = 9.99m }, new Order { Id = 2, Total = 20m }],
        Status = CustomerStatus.Closed,
        LoyaltyPoints = "150"
    };

    #region Map overloads

    [Test]
    public void Map_ByRuntimeType_MapsConventionsAndConfiguration()
    {
        var dto = CustomerMapper().Map<CustomerDto>(CreateCustomer());

        Assert.That(dto.Id, Is.EqualTo("42"), "int -> string");
        Assert.That(dto.FullName, Is.EqualTo("Ada Lovelace"), "MapFrom delegate");
        Assert.That(dto.Email, Is.EqualTo("ada@example.com"));
        Assert.That(dto.AddressCity, Is.EqualTo("London"), "flattened");
        Assert.That(dto.Town, Is.EqualTo("London"), "MapFrom member path");
        Assert.That(dto.Postcode, Is.EqualTo("N1"), "MapFrom string path");
        Assert.That(dto.OrderCount, Is.EqualTo(2));
        Assert.That(dto.Status, Is.EqualTo(CustomerStatusDto.Closed), "enum by name");
        Assert.That(dto.LoyaltyPoints, Is.EqualTo(150), "string -> int");
        Assert.That(dto.Internal, Is.Null, "ignored");
    }

    [Test]
    public void Map_WithSourceAndDestinationTypes_Maps()
    {
        var dto = CustomerMapper().Map<Customer, CustomerDto>(CreateCustomer());

        Assert.That(dto.FullName, Is.EqualTo("Ada Lovelace"));
    }

    [Test]
    public void Map_UntypedOverload_Maps()
    {
        var dto = CustomerMapper().Map(CreateCustomer(), typeof(Customer), typeof(CustomerDto));

        Assert.That(dto, Is.TypeOf<CustomerDto>());
    }

    [Test]
    public void Map_NullSource_ReturnsNull()
    {
        var mapper = CustomerMapper();

        Assert.That(mapper.Map<CustomerDto>(null), Is.Null);
        Assert.That(mapper.Map<Customer, CustomerDto>(null!), Is.Null);
    }

    [Test]
    public void Map_OntoExistingDestination_UpdatesAndReturnsIt()
    {
        var existing = new CustomerDto { Internal = "keep" };

        var result = CustomerMapper().Map(CreateCustomer(), existing);

        Assert.That(result, Is.SameAs(existing));
        Assert.That(existing.FullName, Is.EqualTo("Ada Lovelace"));
        Assert.That(existing.Internal, Is.EqualTo("keep"), "ignored members are left alone");
    }

    [Test]
    public void Map_MissingMap_ThrowsMappingException()
    {
        var ex = Assert.Throws<MappingException>(() => CustomerMapper().Map<ContactDto>(new Contact()));

        Assert.That(ex!.Message, Does.Contain("CreateMap<Contact, ContactDto>"));
    }

    #endregion

    #region Conventions and null handling

    [Test]
    public void Map_NullIntermediateInMemberPath_DoesNotThrow()
    {
        var customer = CreateCustomer();
        customer.Address = null;

        var dto = CustomerMapper().Map<CustomerDto>(customer);

        Assert.That(dto.AddressCity, Is.Null);
        Assert.That(dto.Town, Is.Null);
        Assert.That(dto.Postcode, Is.Null);
    }

    [Test]
    public void Map_NullCollection_MapsToEmpty()
    {
        var customer = CreateCustomer();
        customer.Orders = null;

        var dto = CustomerMapper().Map<CustomerDto>(customer);

        Assert.That(dto.Orders, Is.Not.Null.And.Empty);
        Assert.That(dto.OrderCount, Is.EqualTo(0), "null-safe path to a value type gives its default");
    }

    [Test]
    public void Map_NestedCollection_UsesElementMap()
    {
        var dto = CustomerMapper().Map<CustomerDto>(CreateCustomer());

        Assert.That(dto.Orders.Select(o => (o.Id, o.Total)), Is.EqualTo(new[] { (1, 9.99m), (2, 20m) }));
    }

    [Test]
    public void Map_EnumWithoutSameNamedMember_MapsByValue()
    {
        var customer = CreateCustomer();
        customer.Status = CustomerStatus.Suspended;

        var dto = CustomerMapper().Map<CustomerDto>(customer);

        Assert.That((int)dto.Status, Is.EqualTo((int)CustomerStatus.Suspended));
    }

    [Test]
    public void Map_PositionalRecord_UsesConstructor()
    {
        var dto = CreateMapper(cfg => cfg.AddProfile<RecordProfile>()).Map<PositionalPersonDto>(new PersonDomain { Name = "Bob", Age = 7 });

        Assert.That(dto, Is.EqualTo(new PositionalPersonDto("Bob", 7)));
    }

    [Test]
    public void Map_DerivedSourceWithoutOwnMap_UsesBaseTypeMap()
    {
        var mapper = CreateMapper(cfg => cfg.AddProfile<RecordProfile>());
        BaseDomain source = new DerivedDomain { Id = 1, Name = "n", Description = "d" };

        Assert.That(mapper.Map<DerivedDto>(source).Description, Is.EqualTo("d"), "runtime type map");
        Assert.That(mapper.Map<BaseDomain, BaseDto>(new BaseDomain { Id = 3 }).Id, Is.EqualTo(3));
    }

    #endregion

    #region Member options

    [Test]
    public void PreCondition_False_LeavesMemberUnmapped()
    {
        var dto = CreateMapper(cfg => cfg.AddProfile<ContactProfile>()).Map<ContactDto>(new Contact { Name = "n", Phone = "123", Priority = 0 });

        Assert.That(dto.Phone, Is.Null);
    }

    [Test]
    public void NullSubstitute_ReplacesNullSourceValue()
    {
        var dto = CreateMapper(cfg => cfg.AddProfile<ContactProfile>()).Map<ContactDto>(new Contact { Name = "n", Phone = null, Priority = 1 });

        Assert.That(dto.Phone, Is.EqualTo("n/a"));
    }

    [Test]
    public void Condition_WithDestination_IsEvaluatedAgainstExistingValue()
    {
        var mapper = CreateMapper(cfg => cfg.AddProfile<ContactProfile>());
        var existing = new ContactDto { Name = "already set" };

        mapper.Map(new Contact { Name = "new", Priority = 1 }, existing);

        Assert.That(existing.Name, Is.EqualTo("already set"));
        Assert.That(mapper.Map<ContactDto>(new Contact { Name = "new" }).Name, Is.EqualTo("new"));
    }

    [Test]
    public void MapFrom_ForConstructorParameter_RunsOnce_AndStillAppliesToExistingDestination()
    {
        var mapper = CreateMapper(cfg => cfg.AddProfile<WidgetProfile>());
        WidgetProfile.NameCalls = 0;

        var created = mapper.Map<Widget>(new WidgetSource { Name = "a" });
        var callsForNew = WidgetProfile.NameCalls;
        var existing = new Widget("old");
        mapper.Map(new WidgetSource { Name = "b" }, existing);

        Assert.That(created.Name, Is.EqualTo("A"));
        Assert.That(callsForNew, Is.EqualTo(1), "passed to the constructor, not assigned again");
        Assert.That(existing.Name, Is.EqualTo("B"), "assigned when the destination already exists");
    }

    #endregion

    #region Map options

    [Test]
    public void ReverseMap_ReversesSimpleRenames()
    {
        var mapper = CreateMapper(cfg => cfg.AddProfile<RenameProfile>());
        var domain = new DomainWithContractId { ContractId = 5, ContractName = "c", Amount = 1.5m };

        var roundTripped = mapper.Map<DomainWithContractId>(mapper.Map<DtoWithId>(domain));

        Assert.That(roundTripped.ContractId, Is.EqualTo(5));
        Assert.That(roundTripped.ContractName, Is.EqualTo("c"));
        Assert.That(roundTripped.Amount, Is.EqualTo(1.5m));
    }

    [Test]
    public void ConstructUsing_BeforeMap_AfterMap_And_ConvertUsing()
    {
        var mapper = CreateMapper(cfg => cfg.AddProfile<AccountProfile>());

        var dto = mapper.Map<AccountDto>(new Account { Owner = "Ann", Balance = new Money { Amount = 3, Currency = "GBP" } });

        Assert.That(dto.Owner, Is.EqualTo("Ann"), "ConstructUsing");
        Assert.That(dto.Log, Is.EqualTo(new[] { "before", "after" }));
        Assert.That(dto.Balance, Is.EqualTo("3.00 GBP"), "nested ConvertUsing map");
    }

    [Test]
    public void PreserveReferences_CyclicGraph_Terminates()
    {
        var root = new Node { Name = "root" };
        root.Children.Add(new Node { Name = "child", Parent = root });

        var model = CreateMapper(cfg => cfg.AddProfile<GraphProfile>()).Map<NodeModel>(root);

        Assert.That(model.Children.Single().Parent, Is.SameAs(model));
    }

    #endregion

    #region Top-level collections (intercepted Map calls)

    [Test]
    public void Map_ListToList()
    {
        var customers = new List<Customer> { CreateCustomer(), CreateCustomer() };

        var dtos = CustomerMapper().Map<List<CustomerDto>>(customers);

        Assert.That(dtos, Has.Count.EqualTo(2));
        Assert.That(dtos[0].FullName, Is.EqualTo("Ada Lovelace"));
    }

    [Test]
    public void Map_EnumerableToArrayAndInterfaces()
    {
        var mapper = CustomerMapper();
        IEnumerable<Order> orders = new[] { new Order { Id = 1 }, new Order { Id = 2 } };

        var array = mapper.Map<OrderDto[]>(orders);
        var enumerable = mapper.Map<IEnumerable<OrderDto>>(orders);
        var typed = mapper.Map<IEnumerable<Order>, IReadOnlyList<OrderDto>>(orders);

        Assert.That(array.Select(o => o.Id), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(enumerable.Select(o => o.Id), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(typed.Select(o => o.Id), Is.EqualTo(new[] { 1, 2 }));
    }

    [Test]
    public void Map_NullCollection_ReturnsEmpty()
    {
        List<Order>? orders = null;

        Assert.That(CustomerMapper().Map<List<OrderDto>>(orders), Is.Empty);
    }

    [Test]
    public void Map_CollectionFromObject_ThrowsWithGuidance()
    {
        object orders = new List<Order>();

        var ex = Assert.Throws<MappingException>(() => CustomerMapper().Map<List<OrderDto>>(orders));

        Assert.That(ex!.Message, Does.Contain("static type"));
    }

    #endregion

    #region Configuration

    [Test]
    public void InlineCreateMap_InMapperConfiguration()
    {
        var mapper = CreateMapper(cfg =>
        {
            cfg.CreateMap<SimpleDomain, SimpleDto>()
                .ForMember(d => d.Age, o => o.MapFrom(s => s.Age * 2));
        });

        var dto = mapper.Map<SimpleDto>(new SimpleDomain { Name = "n", Age = 21 });

        Assert.That(dto.Name, Is.EqualTo("n"));
        Assert.That(dto.Age, Is.EqualTo(42));
    }

    [Test]
    public void SameProfileTwice_ThrowsDuplicateMap()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new MapperConfiguration(cfg =>
        {
            cfg.AddProfile<CustomerProfile>();
            cfg.AddProfile<CustomerProfile>();
        }));

        Assert.That(ex!.Message, Does.Contain("Duplicate map"));
    }

    [Test]
    public void ConfigurationNotVisibleToGenerator_ThrowsWhenBuilt()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new MapperConfiguration(cfg => cfg.AddProfile(new StoredResultProfile())));

        Assert.That(ex!.Message, Does.Contain("not visible to the source generator"));
    }

    [Test]
    public void AssertConfigurationIsValid_DoesNotThrow()
    {
        Assert.DoesNotThrow(() => new MapperConfiguration(cfg => cfg.AddProfile<CustomerProfile>()).AssertConfigurationIsValid());
    }

    #endregion

    #region Dependency injection

    [Test]
    public void AddMapper_WithProfile_ResolvesMapper()
    {
        using var provider = new ServiceCollection()
            .AddMapper(cfg => cfg.AddProfile<CustomerProfile>())
            .BuildServiceProvider();

        var mapper = provider.GetRequiredService<IMapper>();

        Assert.That(mapper.Map<CustomerDto>(CreateCustomer()).FullName, Is.EqualTo("Ada Lovelace"));
        Assert.That(provider.GetRequiredService<IConfigurationProvider>(), Is.SameAs(provider.GetRequiredService<MapperConfiguration>()));
    }

    [Test]
    public void AddMapper_ScanningAssembly_FindsProfiles()
    {
        using var provider = new ServiceCollection()
            .AddMapper(typeof(CustomerProfile))
            .BuildServiceProvider();

        var mapper = provider.GetRequiredService<IMapper>();

        Assert.That(mapper.Map<CustomerDto>(CreateCustomer()).FullName, Is.EqualTo("Ada Lovelace"));
        Assert.That(mapper.Map<ContactDto>(new Contact { Name = "c" }).Name, Is.EqualTo("c"));
    }

    #endregion
}

/// <summary>
/// Configures a map through a stored variable, which the generator can't see (reported as PPM010).
/// The constructor parameter keeps it out of assembly scanning.
/// </summary>
public class StoredResultProfile : Profile
{
#pragma warning disable PPM010
    public StoredResultProfile(bool unused = true)
    {
        _ = unused;
        var map = CreateMap<PersonDomain, PersonDto>();
        map.ForMember(d => d.Name, o => o.Ignore());
    }
#pragma warning restore PPM010
}
