namespace PutridParrot.Mapper.Tests.Generated;

/// <summary>
/// Behaviour of source-generated mappers, ported from the runtime mapper's Tests.
/// </summary>
[TestFixture]
public class GeneratedMapperTests
{
    private readonly BasicMapper _basic = new();
    private readonly TypeHandlingMapper _types = new();
    private readonly CollectionMapper _collections = new();
    private readonly ConfiguredMapper _configured = new();

    #region Basic

    [Test]
    public void Map_SimpleProperties_ShouldMapCorrectly()
    {
        var dto = _basic.Map(new SimpleDomain { Name = "John Doe", Age = 30 });

        Assert.That(dto.Name, Is.EqualTo("John Doe"));
        Assert.That(dto.Age, Is.EqualTo(30));
    }

    [Test]
    public void Map_ReverseDirection_ShouldMapCorrectly()
    {
        var domain = _basic.Map(new SimpleDto { Name = "Test", Age = 30 });

        Assert.That(domain.Name, Is.EqualTo("Test"));
        Assert.That(domain.Age, Is.EqualTo(30));
    }

    [Test]
    public void Map_NullSource_ShouldThrowArgumentNullException()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => _basic.Map((SimpleDomain)null!));
        Assert.That(ex!.ParamName, Is.EqualTo("source"));
    }

    [Test]
    public void Map_NullStringProperty_ShouldMapAsNull()
    {
        var dto = _basic.Map(new SimpleDomain { Name = null, Age = 1 });

        Assert.That(dto.Name, Is.Null);
    }

    [Test]
    public void Map_EdgeCaseValues_ShouldBePreserved()
    {
        var domain = new DomainWithEdgeCases
        {
            VeryLongString = new string('x', 10_000),
            SpecialCharacters = "!@#$%^&*()_+-=[]{}|;':\",./<>?\n\t",
            MaxIntValue = int.MaxValue,
            MaxLongValue = long.MaxValue,
            LargeDecimal = decimal.MaxValue
        };

        var dto = _basic.Map(domain);

        Assert.That(dto.VeryLongString, Is.EqualTo(domain.VeryLongString));
        Assert.That(dto.SpecialCharacters, Is.EqualTo(domain.SpecialCharacters));
        Assert.That(dto.MaxIntValue, Is.EqualTo(int.MaxValue));
        Assert.That(dto.MaxLongValue, Is.EqualTo(long.MaxValue));
        Assert.That(dto.LargeDecimal, Is.EqualTo(decimal.MaxValue));
    }

    [Test]
    public void Map_InheritedProperties_ShouldBeMapped()
    {
        var created = new DateTime(2024, 1, 2);
        var dto = _basic.Map(new DerivedDomain { Id = 7, Name = "Base", Description = "Derived", CreatedDate = created });

        Assert.That(dto.Id, Is.EqualTo(7));
        Assert.That(dto.Name, Is.EqualTo("Base"));
        Assert.That(dto.Description, Is.EqualTo("Derived"));
        Assert.That(dto.CreatedDate, Is.EqualTo(created));
    }

    [Test]
    public void Map_Records_ShouldMapCorrectly()
    {
        var dto = _basic.Map(new PersonRecord { Name = "John Doe", Age = 30 });

        Assert.That(dto, Is.EqualTo(new PersonRecordDto { Name = "John Doe", Age = 30 }));
    }

    [Test]
    public void Map_InitOnlyProperties_ShouldMapCorrectly()
    {
        var dto = _basic.Map(new DomainWithInitProperties { Name = "Test", Age = 25 });

        Assert.That(dto.Name, Is.EqualTo("Test"));
        Assert.That(dto.Age, Is.EqualTo(25));
    }

    [Test]
    public void DeclaredCollectionMethod_MapsEachElement()
    {
        var people = _basic.MapPeople([new PersonDomain { Name = "a", Age = 1 }, new PersonDomain { Name = "b", Age = 2 }]);

        Assert.That(people.Select(p => (p.Name, p.Age)), Is.EqualTo(new[] { ("a", 1), ("b", 2) }));
    }

    [Test]
    public void DeclaredSimpleValueMethod_Converts()
    {
        Assert.That(_basic.MapStatus(Status.Completed), Is.EqualTo("Completed"));
    }

    [Test]
    public void Map_PositionalRecord_ShouldUseConstructor()
    {
        var dto = _basic.MapToRecord(new PersonDomain { Name = "Alice", Age = 41 });

        Assert.That(dto, Is.EqualTo(new PositionalPersonDto("Alice", 41)));
    }

    #endregion

    #region Nested objects

    [Test]
    public void Map_NestedObject_ShouldMapRecursively()
    {
        var domain = new DomainWithChild
        {
            Name = "Parent",
            Age = 40,
            Child = new SimpleDomainWithCollection { Name = "Child", Age = 10, Hobbies = ["Lego"] }
        };

        var dto = _basic.Map(domain);

        Assert.That(dto.Child, Is.Not.Null);
        Assert.That(dto.Child!.Name, Is.EqualTo("Child"));
        Assert.That(dto.Child.Age, Is.EqualTo(10));
        Assert.That(dto.Child.Hobbies, Is.EqualTo(new[] { "Lego" }));
    }

    [Test]
    public void Map_NullNestedObject_ShouldMapAsNull()
    {
        var dto = _basic.Map(new DomainWithChild { Name = "Parent", Child = null });

        Assert.That(dto.Child, Is.Null);
    }

    [Test]
    public void Map_DeepNesting_ShouldMapAllLevels()
    {
        var domain = new Level1Domain
        {
            Level1Value = "L1",
            Level2 = new Level2Domain { Level2Value = "L2", Level3 = new Level3Domain { Level3Value = "L3" } }
        };

        var dto = _basic.Map(domain);

        Assert.That(dto.Level1Value, Is.EqualTo("L1"));
        Assert.That(dto.Level2!.Level2Value, Is.EqualTo("L2"));
        Assert.That(dto.Level2.Level3!.Level3Value, Is.EqualTo("L3"));
    }

    [Test]
    public void Map_DeepNestingWithNullLevel_ShouldStopAtNull()
    {
        var dto = _basic.Map(new Level1Domain { Level1Value = "L1", Level2 = null });

        Assert.That(dto.Level2, Is.Null);
    }

    [Test]
    public void Map_CollectionOfComplexObjects_ShouldMapEachElement()
    {
        var domain = new TeamDomain
        {
            TeamName = "Dev",
            Members = [new() { Name = "Alice", Age = 30 }, new() { Name = "Bob", Age = 25 }]
        };

        var dto = _basic.Map(domain);

        Assert.That(dto.TeamName, Is.EqualTo("Dev"));
        Assert.That(dto.Members.Select(m => (m.Name, m.Age)), Is.EqualTo(new[] { ("Alice", 30), ("Bob", 25) }));
    }

    [Test]
    public void Map_SelfReferencingType_ShouldMapTree()
    {
        var root = new NodeDomain { Name = "root" };
        root.Children.Add(new NodeDomain { Name = "leaf" });

        var dto = _basic.Map(root);

        Assert.That(dto.Name, Is.EqualTo("root"));
        Assert.That(dto.Parent, Is.Null);
        Assert.That(dto.Children.Single().Name, Is.EqualTo("leaf"));
    }

    #endregion

    #region Enums and nullables

    [Test]
    public void Map_SameEnumType_ShouldCopyValue()
    {
        var dto = _types.Map(new DomainWithEnum { Status = Status.Completed, OptionalPriority = Priority.High });

        Assert.That(dto.Status, Is.EqualTo(Status.Completed));
        Assert.That(dto.OptionalPriority, Is.EqualTo(Priority.High));
    }

    [Test]
    public void Map_NullableEnum_WhenNull_ShouldMapAsNull()
    {
        var dto = _types.Map(new DomainWithEnum { Status = Status.Active, OptionalPriority = null });

        Assert.That(dto.OptionalPriority, Is.Null);
    }

    [Test]
    public void Map_EnumToString_ShouldUseName()
    {
        var dto = _types.MapToString(new DomainWithEnum { Status = Status.Cancelled });

        Assert.That(dto.Status, Is.EqualTo("Cancelled"));
    }

    [Test]
    public void Map_EnumToDifferentEnum_ShouldMatchByName()
    {
        // StatusDto declares the same names with different underlying values
        foreach (var status in Enum.GetValues<Status>())
        {
            var dto = _types.MapToStatusDto(new DomainWithEnum { Status = status });
            Assert.That(dto.Status.ToString(), Is.EqualTo(status.ToString()));
        }
    }

    [Test]
    public void Map_HandWrittenConverter_ShouldBeUsedForMatchingTypes()
    {
        var dto = UpperCaseStatusMapper.Map(new DomainWithEnum { Name = "n", Status = Status.Active });

        Assert.That(dto.Status, Is.EqualTo("ACTIVE"));
        Assert.That(dto.Name, Is.EqualTo("n"));
    }

    [Test]
    public void Map_NullableToNullable_WithValues()
    {
        var now = DateTime.UtcNow;
        var dto = _types.Map(new DomainWithNullables { NullableInt = 42, NullableDateTime = now, NullableDecimal = 1.5m, NullableBool = true });

        Assert.That(dto.NullableInt, Is.EqualTo(42));
        Assert.That(dto.NullableDateTime, Is.EqualTo(now));
        Assert.That(dto.NullableDecimal, Is.EqualTo(1.5m));
        Assert.That(dto.NullableBool, Is.True);
    }

    [Test]
    public void Map_NullableToNullable_WithNulls()
    {
        var dto = _types.Map(new DomainWithNullables());

        Assert.That(dto.NullableInt, Is.Null);
        Assert.That(dto.NullableDateTime, Is.Null);
        Assert.That(dto.NullableDecimal, Is.Null);
        Assert.That(dto.NullableBool, Is.Null);
    }

    [Test]
    public void Map_NullableToNonNullable_ShouldUseDefaultForNull()
    {
        var dto = _types.MapToNonNullable(new DomainWithNullables { NullableInt = 5 });

        Assert.That(dto.NullableInt, Is.EqualTo(5));
        Assert.That(dto.NullableDateTime, Is.EqualTo(default(DateTime)));
        Assert.That(dto.NullableDecimal, Is.EqualTo(0m));
        Assert.That(dto.NullableBool, Is.False);
    }

    #endregion

    #region Collections

    [Test]
    public void Map_ListOfStrings_ShouldCopyIntoNewList()
    {
        var domain = new SimpleDomainWithCollection { Hobbies = ["Reading", "Coding"] };

        var dto = _basic.Map(domain);

        Assert.That(dto.Hobbies, Is.EqualTo(domain.Hobbies));
        Assert.That(dto.Hobbies, Is.Not.SameAs(domain.Hobbies));
    }

    [Test]
    public void Map_EmptyCollection_ShouldBeEmpty()
    {
        var dto = _basic.Map(new SimpleDomainWithCollection { Hobbies = [] });

        Assert.That(dto.Hobbies, Is.Empty);
    }

    [Test]
    public void Map_NullCollection_ShouldMapAsNull()
    {
        var dto = _basic.Map(new SimpleDomainWithCollection { Hobbies = null! });

        Assert.That(dto.Hobbies, Is.Null);
    }

    [Test]
    public void Map_ArrayToArray_ShouldCopy()
    {
        var domain = new DomainWithArrays { Tags = ["a", "b"], Numbers = [1, 2, 3] };

        var dto = _collections.Map(domain);

        Assert.That(dto.Tags, Is.EqualTo(new[] { "a", "b" }));
        Assert.That(dto.Numbers, Is.EqualTo(new[] { 1, 2, 3 }));
        Assert.That(dto.Numbers, Is.Not.SameAs(domain.Numbers));
    }

    [Test]
    public void Map_ArrayToList_ShouldConvert()
    {
        var dto = _collections.MapToLists(new DomainWithArrays { Tags = ["a"], Numbers = [1, 2] });

        Assert.That(dto.Tags, Is.EqualTo(new List<string> { "a" }));
        Assert.That(dto.Numbers, Is.EqualTo(new List<int> { 1, 2 }));
    }

    [Test]
    public void Map_ArrayToSets_ShouldConvert()
    {
        var dto = _collections.MapToSets(new DomainWithArrays { Tags = ["a", "a", "b"], Numbers = [1, 1] });

        Assert.That(dto.Tags, Is.EquivalentTo(new[] { "a", "b" }));
        Assert.That(dto.Numbers, Is.EquivalentTo(new[] { 1 }));
    }

    [Test]
    public void Map_CollectionWithWideningElementConversion_ShouldConvertElements()
    {
        var dto = _collections.MapToWidened(new DomainWithArrays { Numbers = [int.MaxValue, -1] });

        Assert.That(dto.Numbers, Is.EqualTo(new List<long> { int.MaxValue, -1 }));
    }

    [Test]
    public void Map_InterfaceCollections_ShouldMap()
    {
        var domain = new DomainWithDifferentCollections
        {
            EnumerableItems = ["e"],
            CollectionItems = new List<int> { 1 },
            ListItems = new List<string> { "l" }
        };

        var dto = _collections.Map(domain);

        Assert.That(dto.EnumerableItems, Is.EqualTo(new[] { "e" }));
        Assert.That(dto.CollectionItems, Is.EqualTo(new[] { 1 }));
        Assert.That(dto.ListItems, Is.EqualTo(new[] { "l" }));
    }

    [Test]
    public void Map_Dictionary_ShouldCopyIntoNewDictionary()
    {
        var domain = new DomainWithDictionary
        {
            Metadata = new() { ["k"] = "v" },
            Codes = new() { [1] = "one" }
        };

        var dto = _collections.Map(domain);

        Assert.That(dto.Metadata, Is.EqualTo(domain.Metadata));
        Assert.That(dto.Metadata, Is.Not.SameAs(domain.Metadata));
        Assert.That(dto.Codes[1], Is.EqualTo("one"));
    }

    #endregion

    #region Configuration (MapProperty / MapperIgnoreTarget)

    [Test]
    public void Map_MapProperty_ShouldMapDifferentlyNamedMembers()
    {
        var dto = _configured.Map(new DomainWithContractId { ContractId = 123, ContractName = "Test", Amount = 9.5m });

        Assert.That(dto.Id, Is.EqualTo(123));
        Assert.That(dto.Name, Is.EqualTo("Test"));
        Assert.That(dto.Amount, Is.EqualTo(9.5m));
    }

    [Test]
    public void Map_MapProperty_ShouldWorkInReverse()
    {
        var domain = new DomainWithContractId { ContractId = 123, ContractName = "Original", Amount = 100m };

        var roundTripped = _configured.Map(_configured.Map(domain));

        Assert.That(roundTripped.ContractId, Is.EqualTo(123));
        Assert.That(roundTripped.ContractName, Is.EqualTo("Original"));
        Assert.That(roundTripped.Amount, Is.EqualTo(100m));
    }

    [Test]
    public void Map_IgnoredTarget_ShouldKeepDefault()
    {
        var dto = _configured.MapIgnoringAge(new SimpleDomain { Name = "Test", Age = 99 });

        Assert.That(dto.Name, Is.EqualTo("Test"));
        Assert.That(dto.Age, Is.EqualTo(0));
    }

    [Test]
    public void Map_MultipleIgnoredTargets_ShouldKeepDefaults()
    {
        var dto = _configured.MapIgnoringAll(new DomainWithContractId { ContractId = 123, ContractName = "Test", Amount = 999m });

        Assert.That(dto.Id, Is.EqualTo(0));
        Assert.That(dto.Name, Is.Null);
        Assert.That(dto.Amount, Is.EqualTo(0m));
    }

    #endregion

    #region Transforms (MapProperty Use / MapPropertyFromSource)

    private readonly TransformMapper _transforms = new();

    [Test]
    public void Map_UseMethod_EnumToInt()
    {
        var dto = _transforms.MapToInt(new DomainWithEnum { Name = "n", Status = Status.Completed });

        Assert.That(dto.Status, Is.EqualTo(2));
        Assert.That(dto.Name, Is.EqualTo("n"));
    }

    [TestCase("42", 42)]
    [TestCase("not a number", 0)]
    [TestCase(null, 0)]
    public void Map_UseMethod_ParsesString(string? input, int expected)
    {
        var dto = _transforms.Map(new DomainWithStringNumber { NumberAsString = input, Name = "n" });

        Assert.That(dto.NumberAsString, Is.EqualTo(expected));
    }

    [Test]
    public void Map_UseMethod_ExplicitNumericConversion_AlongsideImplicitWidening()
    {
        var dto = _transforms.Map(new DomainWithNumericTypes { IntValue = int.MaxValue, FloatValue = 1.5f, ShortValue = short.MinValue });

        Assert.That(dto.IntValue, Is.EqualTo((long)int.MaxValue));
        Assert.That(dto.FloatValue, Is.EqualTo(1.5m));
        Assert.That(dto.ShortValue, Is.EqualTo((int)short.MinValue));
    }

    [Test]
    public void Map_UseMethod_AppliesOnlyToItsMember()
    {
        var dto = _transforms.Map(new DomainWithStrings { Name = null, Description = null, Email = "a@b.c" });

        Assert.That(dto.Name, Is.EqualTo("Unknown"));
        Assert.That(dto.Description, Is.Null, "OrUnknown must not be applied as a type-wide string converter");
        Assert.That(dto.Email, Is.EqualTo("a@b.c"));
    }

    [Test]
    public void Map_MapPropertyFromSource_ComputesFromWholeSource()
    {
        var dto = _transforms.Map(new PersonDomain { Name = "Alice", Age = 30 });

        Assert.That(dto.Name, Is.EqualTo("Alice"));
        Assert.That(dto.Summary, Is.EqualTo("Alice (30)"));
        Assert.That(dto.NameLength, Is.EqualTo(5));
    }

    #endregion

    #region Flattening

    private readonly FlatteningMapper _flattening = new();

    [Test]
    public void Map_Flattening_ByNamingConvention()
    {
        var dto = _flattening.Map(new PersonWithAddress
        {
            Name = "John Doe",
            Address = new Address { Street = "123 Main St", City = "Springfield", ZipCode = "12345" }
        });

        Assert.That(dto.Name, Is.EqualTo("John Doe"));
        Assert.That(dto.AddressStreet, Is.EqualTo("123 Main St"));
        Assert.That(dto.AddressCity, Is.EqualTo("Springfield"));
        Assert.That(dto.AddressZipCode, Is.EqualTo("12345"));
    }

    [Test]
    public void Map_Flattening_WithNullIntermediate_ShouldMapDefaults()
    {
        var dto = _flattening.Map(new PersonWithAddress { Name = "Jane Doe", Address = null });

        Assert.That(dto.Name, Is.EqualTo("Jane Doe"));
        Assert.That(dto.AddressStreet, Is.Null);
        Assert.That(dto.AddressCity, Is.Null);
        Assert.That(dto.AddressZipCode, Is.Null);
    }

    [Test]
    public void Map_DottedSourcePath_ShouldMapNestedMember()
    {
        Assert.That(_flattening.MapToCity(new PersonWithAddress { Address = new Address { City = "Paris" } }).Town, Is.EqualTo("Paris"));
        Assert.That(_flattening.MapToCity(new PersonWithAddress { Address = null }).Town, Is.Null);
    }

    #endregion

    #region PreserveReferences

    private readonly GraphMapper _graph = new();

    [Test]
    public void Map_PreserveReferences_CyclicGraph_ShouldTerminateAndKeepCycle()
    {
        var root = new NodeDomain { Name = "root" };
        var child = new NodeDomain { Name = "child", Parent = root };
        root.Children.Add(child);

        var dto = _graph.Map(root);

        var childDto = dto.Children.Single();
        Assert.That(childDto.Name, Is.EqualTo("child"));
        Assert.That(childDto.Parent, Is.SameAs(dto));
    }

    [Test]
    public void Map_PreserveReferences_SharedObject_ShouldMapToSameInstance()
    {
        var alice = new PersonDomain { Name = "Alice", Age = 30 };
        var team = new TeamDomain { TeamName = "Dev", Members = [alice, alice] };

        var dto = _graph.Map(team);

        Assert.That(dto.Members, Has.Count.EqualTo(2));
        Assert.That(dto.Members[0], Is.SameAs(dto.Members[1]));
        Assert.That(dto.Members[0].Name, Is.EqualTo("Alice"));
    }

    [Test]
    public void Map_PreserveReferences_SeparateCalls_ShouldNotShareInstances()
    {
        var node = new NodeDomain { Name = "n" };

        var first = _graph.Map(node);
        var second = _graph.Map(node);

        Assert.That(first, Is.Not.SameAs(second));
    }

    #endregion
}
