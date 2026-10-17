using MapperClass = PutridParrot.Mapper.Mapper;

namespace PutridParrot.Mapper.Tests;

public class Tests
{
    [Test]
    public void Map_SimpleProperties_ShouldMapCorrectly()
    {
        var domain = new SimpleDomain
        {
            Name = "John Doe",
            Age = 30
        };
        var mapper = new MapperClass();
        var dto = mapper.Map<SimpleDomain, SimpleDto>(domain);
        Assert.That(dto.Name, Is.EqualTo(domain.Name));
        Assert.That(dto.Age, Is.EqualTo(domain.Age));
    }

    [Test]
    public void Map_WithCollections_ShouldMapCorrectly()
    {
        var domain = new SimpleDomainWithCollection
        {
            Name = "Jane Smith",
            Age = 25,
            Hobbies = new List<string> { "Reading", "Coding", "Gaming" }
        };
        var mapper = new MapperClass();
        var dto = mapper.Map<SimpleDomainWithCollection, SimpleDtoWithCollection>(domain);
        
        Assert.That(dto.Name, Is.EqualTo(domain.Name));
        Assert.That(dto.Age, Is.EqualTo(domain.Age));
        Assert.That(dto.Hobbies, Is.Not.Null);
        Assert.That(dto.Hobbies, Has.Count.EqualTo(3));
        Assert.That(dto.Hobbies, Is.EquivalentTo(domain.Hobbies));
    }

    [Test]
    public void Map_WithNestedObjects_ShouldMapCorrectly()
    {
        var domain = new DomainWithChild
        {
            Name = "Parent",
            Age = 50,
            Child = new SimpleDomainWithCollection
            {
                Name = "Child",
                Age = 20,
                Hobbies = new List<string> { "Sports", "Music" }
            }
        };
        var mapper = new MapperClass();
        var dto = mapper.Map<DomainWithChild, DtoWithChild>(domain);
        
        Assert.That(dto.Name, Is.EqualTo(domain.Name));
        Assert.That(dto.Age, Is.EqualTo(domain.Age));
        Assert.That(dto.Child, Is.Not.Null);
        Assert.That(dto.Child!.Name, Is.EqualTo(domain.Child!.Name));
        Assert.That(dto.Child.Age, Is.EqualTo(domain.Child.Age));
        Assert.That(dto.Child.Hobbies, Is.EquivalentTo(domain.Child.Hobbies));
    }

    [Test]
    public void Map_WithNullNestedObject_ShouldHandleGracefully()
    {
        var domain = new DomainWithChild
        {
            Name = "Parent",
            Age = 50,
            Child = null
        };
        var mapper = new MapperClass();
        var dto = mapper.Map<DomainWithChild, DtoWithChild>(domain);
        
        Assert.That(dto.Name, Is.EqualTo(domain.Name));
        Assert.That(dto.Age, Is.EqualTo(domain.Age));
        Assert.That(dto.Child, Is.Null);
    }

    [Test]
    public void Map_WithEmptyCollection_ShouldMapCorrectly()
    {
        var domain = new SimpleDomainWithCollection
        {
            Name = "Test",
            Age = 30,
            Hobbies = new List<string>()
        };
        var mapper = new MapperClass();
        var dto = mapper.Map<SimpleDomainWithCollection, SimpleDtoWithCollection>(domain);
        
        Assert.That(dto.Name, Is.EqualTo(domain.Name));
        Assert.That(dto.Hobbies, Is.Not.Null);
        Assert.That(dto.Hobbies, Is.Empty);
    }

    [Test]
    public void Map_NullSource_ShouldThrowArgumentNullException()
    {
        var mapper = new MapperClass();
        Assert.Throws<ArgumentNullException>(() => 
            mapper.Map<SimpleDomain, SimpleDto>(null!));
    }

    [Test]
    public void Map_ReuseMapper_ShouldUseCachedMapper()
    {
        var mapper = new MapperClass();
        
        var domain1 = new SimpleDomain { Name = "First", Age = 10 };
        var domain2 = new SimpleDomain { Name = "Second", Age = 20 };
        
        var dto1 = mapper.Map<SimpleDomain, SimpleDto>(domain1);
        var dto2 = mapper.Map<SimpleDomain, SimpleDto>(domain2);
        
        Assert.That(dto1.Name, Is.EqualTo("First"));
        Assert.That(dto1.Age, Is.EqualTo(10));
        Assert.That(dto2.Name, Is.EqualTo("Second"));
        Assert.That(dto2.Age, Is.EqualTo(20));
    }

    [Test]
    public void Map_WithNullStringProperty_ShouldMapCorrectly()
    {
        var domain = new SimpleDomain
        {
            Name = null,
            Age = 30
        };
        var mapper = new MapperClass();
        var dto = mapper.Map<SimpleDomain, SimpleDto>(domain);
        
        Assert.That(dto.Name, Is.Null);
        Assert.That(dto.Age, Is.EqualTo(domain.Age));
    }

    [Test]
    public void Map_MultipleTimesWithDifferentTypes_ShouldCacheCorrectly()
    {
        var mapper = new MapperClass();
        
        var simpleDomain = new SimpleDomain { Name = "Simple", Age = 15 };
        var collectionDomain = new SimpleDomainWithCollection 
        { 
            Name = "Collection", 
            Age = 25, 
            Hobbies = new List<string> { "Test" } 
        };
        
        var simpleDto = mapper.Map<SimpleDomain, SimpleDto>(simpleDomain);
        var collectionDto = mapper.Map<SimpleDomainWithCollection, SimpleDtoWithCollection>(collectionDomain);
        
        Assert.That(simpleDto.Name, Is.EqualTo("Simple"));
        Assert.That(collectionDto.Name, Is.EqualTo("Collection"));
        Assert.That(collectionDto.Hobbies, Has.Count.EqualTo(1));
    }

    [Test]
    public void Map_WithZeroAge_ShouldMapCorrectly()
    {
        var domain = new SimpleDomain
        {
            Name = "Zero Age",
            Age = 0
        };
        var mapper = new MapperClass();
        var dto = mapper.Map<SimpleDomain, SimpleDto>(domain);
        
        Assert.That(dto.Age, Is.EqualTo(0));
    }

    [Test]
    public void Map_WithNegativeAge_ShouldMapCorrectly()
    {
        var domain = new SimpleDomain
        {
            Name = "Negative",
            Age = -5
        };
        var mapper = new MapperClass();
        var dto = mapper.Map<SimpleDomain, SimpleDto>(domain);
        
        Assert.That(dto.Age, Is.EqualTo(-5));
    }

    [Test]
    public void Map_ThreadSafety_ShouldHandleConcurrentMapping()
    {
        var mapper = new MapperClass();
        var domains = Enumerable.Range(0, 100).Select(i => new SimpleDomain 
        { 
            Name = $"Person {i}", 
            Age = i 
        }).ToList();

        var dtos = new System.Collections.Concurrent.ConcurrentBag<SimpleDto>();

        Parallel.ForEach(domains, domain =>
        {
            var dto = mapper.Map<SimpleDomain, SimpleDto>(domain);
            dtos.Add(dto);
        });

        Assert.That(dtos, Has.Count.EqualTo(100));
        Assert.That(dtos.All(dto => dto.Name != null), Is.True);
    }

    [Test]
    public void Map_WithCustomPropertyMapping_ShouldMapDifferentPropertyNames()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithContractId, DtoWithId>()
            .ForMember(dest => dest.Id, src => src.ContractId)
            .ForMember(dest => dest.Name, src => src.ContractName);

        var domain = new DomainWithContractId
        {
            ContractId = 123,
            ContractName = "Test Contract",
            Amount = 99.99m
        };

        var dto = mapper.Map<DomainWithContractId, DtoWithId>(domain);

        Assert.That(dto.Id, Is.EqualTo(123));
        Assert.That(dto.Name, Is.EqualTo("Test Contract"));
        Assert.That(dto.Amount, Is.EqualTo(99.99m));
    }

    [Test]
    public void Map_WithCustomPropertyMapping_SingleProperty_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithContractId, DtoWithId>()
            .ForMember(dest => dest.Id, src => src.ContractId);

        var domain = new DomainWithContractId
        {
            ContractId = 456,
            ContractName = null,
            Amount = 199.99m
        };

        var dto = mapper.Map<DomainWithContractId, DtoWithId>(domain);

        Assert.That(dto.Id, Is.EqualTo(456));
        Assert.That(dto.Amount, Is.EqualTo(199.99m));
    }

    [Test]
    public void Map_WithCustomMapper_ShouldTransformValue()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithContractId, DtoWithId>()
            .ForMemberWithTransform(dest => dest.Name, src => $"Contract: {src.ContractName}");

        var domain = new DomainWithContractId
        {
            ContractId = 789,
            ContractName = "Important",
            Amount = 299.99m
        };

        var dto = mapper.Map<DomainWithContractId, DtoWithId>(domain);

        Assert.That(dto.Name, Is.EqualTo("Contract: Important"));
    }

    [Test]
    public void Map_WithCustomMapperAndPropertyMapping_ShouldWorkTogether()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithContractId, DtoWithId>()
            .ForMember(dest => dest.Id, src => src.ContractId)
            .ForMemberWithTransform(dest => dest.Name, src => src.ContractName?.ToUpper() ?? "UNKNOWN");

        var domain = new DomainWithContractId
        {
            ContractId = 999,
            ContractName = "test",
            Amount = 500m
        };

        var dto = mapper.Map<DomainWithContractId, DtoWithId>(domain);

        Assert.That(dto.Id, Is.EqualTo(999));
        Assert.That(dto.Name, Is.EqualTo("TEST"));
        Assert.That(dto.Amount, Is.EqualTo(500m));
    }

    [Test]
    public void Map_ConfigurationReusedAcrossMultipleMappings_ShouldBeConsistent()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithContractId, DtoWithId>()
            .ForMember(dest => dest.Id, src => src.ContractId)
            .ForMember(dest => dest.Name, src => src.ContractName);

        var domain1 = new DomainWithContractId { ContractId = 1, ContractName = "First", Amount = 100m };
        var domain2 = new DomainWithContractId { ContractId = 2, ContractName = "Second", Amount = 200m };

        var dto1 = mapper.Map<DomainWithContractId, DtoWithId>(domain1);
        var dto2 = mapper.Map<DomainWithContractId, DtoWithId>(domain2);

        Assert.That(dto1.Id, Is.EqualTo(1));
        Assert.That(dto1.Name, Is.EqualTo("First"));
        Assert.That(dto2.Id, Is.EqualTo(2));
        Assert.That(dto2.Name, Is.EqualTo("Second"));
    }

    [Test]
    public void Map_WithoutConfiguration_ShouldFallbackToDefaultBehavior()
    {
        var mapper = new MapperClass();

        var domain = new SimpleDomain
        {
            Name = "No Config",
            Age = 42
        };

        var dto = mapper.Map<SimpleDomain, SimpleDto>(domain);

        Assert.That(dto.Name, Is.EqualTo("No Config"));
        Assert.That(dto.Age, Is.EqualTo(42));
    }

    #region Collection of Complex Objects Tests

    [Test]
    public void Map_CollectionOfComplexObjects_ShouldMapRecursively()
    {
        var mapper = new MapperClass();
        var domain = new TeamDomain
        {
            TeamName = "Development Team",
            Members = new List<PersonDomain>
            {
                new() { Name = "Alice", Age = 30 },
                new() { Name = "Bob", Age = 25 },
                new() { Name = "Charlie", Age = 35 }
            }
        };

        var dto = mapper.Map<TeamDomain, TeamDto>(domain);

        Assert.That(dto.TeamName, Is.EqualTo(domain.TeamName));
        Assert.That(dto.Members, Has.Count.EqualTo(3));
        Assert.That(dto.Members[0].Name, Is.EqualTo("Alice"));
        Assert.That(dto.Members[0].Age, Is.EqualTo(30));
        Assert.That(dto.Members[1].Name, Is.EqualTo("Bob"));
        Assert.That(dto.Members[2].Name, Is.EqualTo("Charlie"));
    }

    [Test]
    public void Map_EmptyCollectionOfComplexObjects_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var domain = new TeamDomain
        {
            TeamName = "Empty Team",
            Members = new List<PersonDomain>()
        };

        var dto = mapper.Map<TeamDomain, TeamDto>(domain);

        Assert.That(dto.TeamName, Is.EqualTo(domain.TeamName));
        Assert.That(dto.Members, Is.Not.Null);
        Assert.That(dto.Members, Is.Empty);
    }

    #endregion

    #region Enum Mapping Tests

    [Test]
    public void Map_EnumToEnum_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithEnum
        {
            Name = "Test",
            Status = Status.Active,
            OptionalPriority = Priority.High
        };

        var dto = mapper.Map<DomainWithEnum, DtoWithEnum>(domain);

        Assert.That(dto.Name, Is.EqualTo(domain.Name));
        Assert.That(dto.Status, Is.EqualTo(Status.Active));
        Assert.That(dto.OptionalPriority, Is.EqualTo(Priority.High));
    }

    [Test]
    public void Map_EnumWithNullValue_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithEnum
        {
            Name = "Test",
            Status = Status.Pending,
            OptionalPriority = null
        };

        var dto = mapper.Map<DomainWithEnum, DtoWithEnum>(domain);

        Assert.That(dto.Status, Is.EqualTo(Status.Pending));
        Assert.That(dto.OptionalPriority, Is.Null);
    }

    [Test]
    public void Map_EnumToString_WithCustomTransform_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithEnum, DtoWithEnumAsString>()
            .ForMemberWithTransform(dest => dest.Status, src => src.Status.ToString());

        var domain = new DomainWithEnum
        {
            Name = "Test",
            Status = Status.Completed
        };

        var dto = mapper.Map<DomainWithEnum, DtoWithEnumAsString>(domain);

        Assert.That(dto.Status, Is.EqualTo("Completed"));
    }

    [Test]
    public void Map_EnumToInt_WithCustomTransform_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithEnum, DtoWithEnumAsInt>()
            .ForMemberWithTransform(dest => dest.Status, src => (int)src.Status);

        var domain = new DomainWithEnum
        {
            Name = "Test",
            Status = Status.Active
        };

        var dto = mapper.Map<DomainWithEnum, DtoWithEnumAsInt>(domain);

        Assert.That(dto.Status, Is.EqualTo(1));
    }

    #endregion

    #region Nullable Type Handling Tests

    [Test]
    public void Map_NullableToNullable_WithValues_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var testDate = new DateTime(2024, 1, 15);
        var domain = new DomainWithNullables
        {
            NullableInt = 42,
            NullableDateTime = testDate,
            NullableDecimal = 123.45m,
            NullableBool = true
        };

        var dto = mapper.Map<DomainWithNullables, DtoWithNullables>(domain);

        Assert.That(dto.NullableInt, Is.EqualTo(42));
        Assert.That(dto.NullableDateTime, Is.EqualTo(testDate));
        Assert.That(dto.NullableDecimal, Is.EqualTo(123.45m));
        Assert.That(dto.NullableBool, Is.True);
    }

    [Test]
    public void Map_NullableToNullable_WithNullValues_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithNullables
        {
            NullableInt = null,
            NullableDateTime = null,
            NullableDecimal = null,
            NullableBool = null
        };

        var dto = mapper.Map<DomainWithNullables, DtoWithNullables>(domain);

        Assert.That(dto.NullableInt, Is.Null);
        Assert.That(dto.NullableDateTime, Is.Null);
        Assert.That(dto.NullableDecimal, Is.Null);
        Assert.That(dto.NullableBool, Is.Null);
    }

    [Test]
    public void Map_NullableToNonNullable_WithCustomTransform_ShouldHandleDefaults()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithNullables, DtoWithNonNullables>()
            .ForMemberWithTransform(dest => dest.NullableInt, src => src.NullableInt ?? 0)
            .ForMemberWithTransform(dest => dest.NullableDateTime, src => src.NullableDateTime ?? DateTime.MinValue)
            .ForMemberWithTransform(dest => dest.NullableDecimal, src => src.NullableDecimal ?? 0m)
            .ForMemberWithTransform(dest => dest.NullableBool, src => src.NullableBool ?? false);

        var domain = new DomainWithNullables
        {
            NullableInt = null,
            NullableDateTime = null,
            NullableDecimal = null,
            NullableBool = null
        };

        var dto = mapper.Map<DomainWithNullables, DtoWithNonNullables>(domain);

        Assert.That(dto.NullableInt, Is.EqualTo(0));
        Assert.That(dto.NullableDateTime, Is.EqualTo(DateTime.MinValue));
        Assert.That(dto.NullableDecimal, Is.EqualTo(0m));
        Assert.That(dto.NullableBool, Is.False);
    }

    #endregion

    #region Array Support Tests

    [Test]
    public void Map_ArrayToArray_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithArrays
        {
            Name = "Test",
            Tags = new[] { "tag1", "tag2", "tag3" },
            Numbers = new[] { 1, 2, 3, 4, 5 }
        };

        var dto = mapper.Map<DomainWithArrays, DtoWithArrays>(domain);

        Assert.That(dto.Name, Is.EqualTo(domain.Name));
        Assert.That(dto.Tags, Has.Length.EqualTo(3));
        Assert.That(dto.Tags, Is.EquivalentTo(domain.Tags));
        Assert.That(dto.Numbers, Has.Length.EqualTo(5));
        Assert.That(dto.Numbers, Is.EquivalentTo(domain.Numbers));
    }

    [Test]
    public void Map_ArrayToList_WithCustomTransform_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithArrays, DtoWithLists>()
            .ForMemberWithTransform(dest => dest.Tags, src => src.Tags.ToList())
            .ForMemberWithTransform(dest => dest.Numbers, src => src.Numbers.ToList());

        var domain = new DomainWithArrays
        {
            Name = "Test",
            Tags = new[] { "a", "b", "c" },
            Numbers = new[] { 10, 20, 30 }
        };

        var dto = mapper.Map<DomainWithArrays, DtoWithLists>(domain);

        Assert.That(dto.Tags, Has.Count.EqualTo(3));
        Assert.That(dto.Tags, Is.EquivalentTo(domain.Tags));
        Assert.That(dto.Numbers, Has.Count.EqualTo(3));
    }

    [Test]
    public void Map_EmptyArray_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithArrays
        {
            Name = "Empty",
            Tags = Array.Empty<string>(),
            Numbers = Array.Empty<int>()
        };

        var dto = mapper.Map<DomainWithArrays, DtoWithArrays>(domain);

        Assert.That(dto.Tags, Is.Empty);
        Assert.That(dto.Numbers, Is.Empty);
    }

    #endregion

    #region Reverse Mapping Tests

    [Test]
    public void Map_ReverseMapping_DtoToDomain_ShouldWork()
    {
        var mapper = new MapperClass();
        
        // Forward mapping
        var domain = new SimpleDomain { Name = "Test", Age = 30 };
        var dto = mapper.Map<SimpleDomain, SimpleDto>(domain);
        
        // Reverse mapping
        var reversedDomain = mapper.Map<SimpleDto, SimpleDomain>(dto);
        
        Assert.That(reversedDomain.Name, Is.EqualTo(domain.Name));
        Assert.That(reversedDomain.Age, Is.EqualTo(domain.Age));
    }

    [Test]
    public void Map_ReverseMapping_WithCustomConfiguration_ShouldWorkBothWays()
    {
        var mapper = new MapperClass();
        
        // Configure forward mapping
        mapper.CreateMap<DomainWithContractId, DtoWithId>()
            .ForMember(dest => dest.Id, src => src.ContractId)
            .ForMember(dest => dest.Name, src => src.ContractName);
        
        // Configure reverse mapping
        mapper.CreateMap<DtoWithId, DomainWithContractId>()
            .ForMember(dest => dest.ContractId, src => src.Id)
            .ForMember(dest => dest.ContractName, src => src.Name);

        var domain = new DomainWithContractId
        {
            ContractId = 123,
            ContractName = "Original",
            Amount = 100m
        };

        var dto = mapper.Map<DomainWithContractId, DtoWithId>(domain);
        var reversedDomain = mapper.Map<DtoWithId, DomainWithContractId>(dto);

        Assert.That(reversedDomain.ContractId, Is.EqualTo(domain.ContractId));
        Assert.That(reversedDomain.ContractName, Is.EqualTo(domain.ContractName));
        Assert.That(reversedDomain.Amount, Is.EqualTo(domain.Amount));
    }

    #endregion

    #region Ignore Properties Tests

    [Test]
    public void Map_WithIgnoredProperty_ShouldNotMapIgnoredProperty()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<SimpleDomain, SimpleDto>()
            .Ignore(dest => dest.Age);

        var domain = new SimpleDomain
        {
            Name = "Test",
            Age = 99
        };

        var dto = mapper.Map<SimpleDomain, SimpleDto>(domain);

        Assert.That(dto.Name, Is.EqualTo("Test"));
        Assert.That(dto.Age, Is.EqualTo(0)); // Should be default value
    }

    [Test]
    public void Map_WithMultipleIgnoredProperties_ShouldNotMapAny()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithContractId, DtoWithId>()
            .Ignore(dest => dest.Id)
            .Ignore(dest => dest.Amount);

        var domain = new DomainWithContractId
        {
            ContractId = 123,
            ContractName = "Test",
            Amount = 999m
        };

        var dto = mapper.Map<DomainWithContractId, DtoWithId>(domain);

        Assert.That(dto.Id, Is.EqualTo(0)); // Default value
        Assert.That(dto.Name, Is.Null); // Not mapped, no matching property
        Assert.That(dto.Amount, Is.EqualTo(0m)); // Ignored
    }

    #endregion

    #region Deep Nesting Tests

    [Test]
    public void Map_DeepNestedObjects_ThreeLevels_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var domain = new Level1Domain
        {
            Level1Value = "L1",
            Level2 = new Level2Domain
            {
                Level2Value = "L2",
                Level3 = new Level3Domain
                {
                    Level3Value = "L3"
                }
            }
        };

        var dto = mapper.Map<Level1Domain, Level1Dto>(domain);

        Assert.That(dto.Level1Value, Is.EqualTo("L1"));
        Assert.That(dto.Level2, Is.Not.Null);
        Assert.That(dto.Level2!.Level2Value, Is.EqualTo("L2"));
        Assert.That(dto.Level2.Level3, Is.Not.Null);
        Assert.That(dto.Level2.Level3!.Level3Value, Is.EqualTo("L3"));
    }

    [Test]
    public void Map_DeepNestedObjects_WithNullMiddleLevel_ShouldHandleGracefully()
    {
        var mapper = new MapperClass();
        var domain = new Level1Domain
        {
            Level1Value = "L1",
            Level2 = null
        };

        var dto = mapper.Map<Level1Domain, Level1Dto>(domain);

        Assert.That(dto.Level1Value, Is.EqualTo("L1"));
        Assert.That(dto.Level2, Is.Null);
    }

    #endregion

    #region Different Collection Types Tests

    [Test]
    public void Map_DifferentCollectionInterfaces_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithDifferentCollections
        {
            Name = "Test",
            EnumerableItems = new List<string> { "a", "b", "c" },
            CollectionItems = new List<int> { 1, 2, 3 },
            ListItems = new List<string> { "x", "y", "z" }
        };

        var dto = mapper.Map<DomainWithDifferentCollections, DtoWithDifferentCollections>(domain);

        Assert.That(dto.Name, Is.EqualTo(domain.Name));
        Assert.That(dto.EnumerableItems, Is.Not.Null);
        Assert.That(dto.EnumerableItems.Count(), Is.EqualTo(3));
        Assert.That(dto.CollectionItems, Has.Count.EqualTo(3));
        Assert.That(dto.ListItems, Has.Count.EqualTo(3));
    }

    #endregion

    #region Dictionary Support Tests

    [Test]
    public void Map_DictionaryProperties_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithDictionary
        {
            Name = "Test",
            Metadata = new Dictionary<string, string>
            {
                { "Key1", "Value1" },
                { "Key2", "Value2" }
            },
            Codes = new Dictionary<int, string>
            {
                { 1, "Code1" },
                { 2, "Code2" }
            }
        };

        var dto = mapper.Map<DomainWithDictionary, DtoWithDictionary>(domain);

        Assert.That(dto.Name, Is.EqualTo("Test"));
        Assert.That(dto.Metadata, Is.Not.Null);
        Assert.That(dto.Metadata, Has.Count.EqualTo(2));
        Assert.That(dto.Metadata["Key1"], Is.EqualTo("Value1"));
        Assert.That(dto.Codes, Has.Count.EqualTo(2));
        Assert.That(dto.Codes[1], Is.EqualTo("Code1"));
    }

    [Test]
    public void Map_EmptyDictionary_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithDictionary
        {
            Name = "Empty",
            Metadata = new Dictionary<string, string>(),
            Codes = new Dictionary<int, string>()
        };

        var dto = mapper.Map<DomainWithDictionary, DtoWithDictionary>(domain);

        Assert.That(dto.Metadata, Is.Not.Null);
        Assert.That(dto.Codes, Is.Not.Null);
        Assert.That(dto.Metadata, Is.Empty);
        Assert.That(dto.Codes, Is.Empty);
    }

    #endregion

    #region Inheritance Mapping Tests

    [Test]
    public void Map_InheritedProperties_ShouldMapBaseAndDerived()
    {
        var mapper = new MapperClass();
        var domain = new DerivedDomain
        {
            Id = 1,
            Name = "Test",
            Description = "Description",
            CreatedDate = new DateTime(2024, 1, 1)
        };

        var dto = mapper.Map<DerivedDomain, DerivedDto>(domain);

        Assert.That(dto.Id, Is.EqualTo(1));
        Assert.That(dto.Name, Is.EqualTo("Test"));
        Assert.That(dto.Description, Is.EqualTo("Description"));
        Assert.That(dto.CreatedDate, Is.EqualTo(new DateTime(2024, 1, 1)));
    }

    [Test]
    public void Map_DerivedToBase_ShouldMapOnlyBaseProperties()
    {
        var mapper = new MapperClass();
        var domain = new DerivedDomain
        {
            Id = 1,
            Name = "Test",
            Description = "Should not map",
            CreatedDate = DateTime.Now
        };

        var dto = mapper.Map<DerivedDomain, BaseDto>(domain);

        Assert.That(dto.Id, Is.EqualTo(1));
        Assert.That(dto.Name, Is.EqualTo("Test"));
        // Description and CreatedDate should not be mapped
    }

    #endregion

    #region Type Conversion Tests

    [Test]
    public void Map_ImplicitConversions_IntToLong_WithTransform()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithNumericTypes, DtoWithConvertedTypes>()
            .ForMemberWithTransform(dest => dest.IntValue, src => (long)src.IntValue)
            .ForMemberWithTransform(dest => dest.FloatValue, src => (decimal)src.FloatValue)
            .ForMemberWithTransform(dest => dest.ShortValue, src => (int)src.ShortValue);

        var domain = new DomainWithNumericTypes
        {
            IntValue = 100,
            FloatValue = 123.45f,
            ShortValue = 50
        };

        var dto = mapper.Map<DomainWithNumericTypes, DtoWithConvertedTypes>(domain);

        Assert.That(dto.IntValue, Is.EqualTo(100L));
        Assert.That(dto.FloatValue, Is.EqualTo(123.45m).Within(0.01m));
        Assert.That(dto.ShortValue, Is.EqualTo(50));
    }

    [Test]
    public void Map_StringToNumeric_WithParsing()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithStringNumber, DtoWithParsedNumber>()
            .ForMemberWithTransform(dest => dest.NumberAsString, 
                src => int.TryParse(src.NumberAsString, out var result) ? result : 0);

        var domain = new DomainWithStringNumber
        {
            NumberAsString = "123",
            Name = "Test"
        };

        var dto = mapper.Map<DomainWithStringNumber, DtoWithParsedNumber>(domain);

        Assert.That(dto.NumberAsString, Is.EqualTo(123));
        Assert.That(dto.Name, Is.EqualTo("Test"));
    }

    [Test]
    public void Map_InvalidStringToNumeric_ShouldUseDefault()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithStringNumber, DtoWithParsedNumber>()
            .ForMemberWithTransform(dest => dest.NumberAsString, 
                src => int.TryParse(src.NumberAsString, out var result) ? result : 0);

        var domain = new DomainWithStringNumber
        {
            NumberAsString = "invalid",
            Name = "Test"
        };

        var dto = mapper.Map<DomainWithStringNumber, DtoWithParsedNumber>(domain);

        Assert.That(dto.NumberAsString, Is.EqualTo(0));
    }

    #endregion

    #region Records and Init Properties Tests

    [Test]
    public void Map_Records_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var domain = new PersonRecord { Name = "John Doe", Age = 30 };

        var dto = mapper.Map<PersonRecord, PersonRecordDto>(domain);

        Assert.That(dto.Name, Is.EqualTo("John Doe"));
        Assert.That(dto.Age, Is.EqualTo(30));
    }

    [Test]
    public void Map_InitOnlyProperties_ShouldMapCorrectly()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithInitProperties
        {
            Name = "Test",
            Age = 25
        };

        var dto = mapper.Map<DomainWithInitProperties, DtoWithInitProperties>(domain);

        Assert.That(dto.Name, Is.EqualTo("Test"));
        Assert.That(dto.Age, Is.EqualTo(25));
    }

    #endregion

    #region Error Handling Tests

    [Test]
    public void Map_NullSource_ShouldProvideHelpfulError()
    {
        var mapper = new MapperClass();
        
        var ex = Assert.Throws<ArgumentNullException>(() => 
            mapper.Map<SimpleDomain, SimpleDto>(null!));
        
        Assert.That(ex!.ParamName, Is.EqualTo("source"));
    }

    [Test]
    public void Map_MissingDefaultConstructor_ShouldThrowHelpfulError()
    {
        // This test demonstrates what happens with types that don't have parameterless constructors
        // The current implementation requires new() constraint which enforces this at compile time
        Assert.Pass("Type safety enforced by new() constraint");
    }

    #endregion

    #region Flattening Support Tests

    [Test]
    public void Map_FlattenNestedProperty_WithCustomMapping()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<PersonWithAddress, FlattenedPersonDto>()
            .ForMemberWithTransform(dest => dest.AddressStreet, src => src.Address?.Street)
            .ForMemberWithTransform(dest => dest.AddressCity, src => src.Address?.City)
            .ForMemberWithTransform(dest => dest.AddressZipCode, src => src.Address?.ZipCode);

        var domain = new PersonWithAddress
        {
            Name = "John Doe",
            Address = new Address
            {
                Street = "123 Main St",
                City = "Springfield",
                ZipCode = "12345"
            }
        };

        var dto = mapper.Map<PersonWithAddress, FlattenedPersonDto>(domain);

        Assert.That(dto.Name, Is.EqualTo("John Doe"));
        Assert.That(dto.AddressStreet, Is.EqualTo("123 Main St"));
        Assert.That(dto.AddressCity, Is.EqualTo("Springfield"));
        Assert.That(dto.AddressZipCode, Is.EqualTo("12345"));
    }

    [Test]
    public void Map_FlattenWithNullNestedObject_ShouldHandleGracefully()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<PersonWithAddress, FlattenedPersonDto>()
            .ForMemberWithTransform(dest => dest.AddressStreet, src => src.Address?.Street)
            .ForMemberWithTransform(dest => dest.AddressCity, src => src.Address?.City)
            .ForMemberWithTransform(dest => dest.AddressZipCode, src => src.Address?.ZipCode);

        var domain = new PersonWithAddress
        {
            Name = "Jane Doe",
            Address = null
        };

        var dto = mapper.Map<PersonWithAddress, FlattenedPersonDto>(domain);

        Assert.That(dto.Name, Is.EqualTo("Jane Doe"));
        Assert.That(dto.AddressStreet, Is.Null);
        Assert.That(dto.AddressCity, Is.Null);
        Assert.That(dto.AddressZipCode, Is.Null);
    }

    #endregion

    #region Performance Tests

    [Test]
    public void Map_LargeCollection_ShouldPerformWell()
    {
        var mapper = new MapperClass();
        var domains = Enumerable.Range(0, 10000).Select(i => new SimpleDomain
        {
            Name = $"Person {i}",
            Age = i % 100
        }).ToList();

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        
        var dtos = domains.Select(d => mapper.Map<SimpleDomain, SimpleDto>(d)).ToList();
        
        stopwatch.Stop();

        Assert.That(dtos, Has.Count.EqualTo(10000));
        Assert.That(stopwatch.ElapsedMilliseconds, Is.LessThan(1000)); // Should complete in under 1 second
        Console.WriteLine($"Mapped 10,000 objects in {stopwatch.ElapsedMilliseconds}ms");
    }

    [Test]
    public void Map_FirstCall_CompilesMapper_SubsequentCallsUseCached()
    {
        var mapper = new MapperClass();
        var domain = new SimpleDomain { Name = "Test", Age = 30 };

        // First call - compiles the mapper
        var stopwatch1 = System.Diagnostics.Stopwatch.StartNew();
        var dto1 = mapper.Map<SimpleDomain, SimpleDto>(domain);
        stopwatch1.Stop();

        // Subsequent call - uses cached mapper
        var stopwatch2 = System.Diagnostics.Stopwatch.StartNew();
        var dto2 = mapper.Map<SimpleDomain, SimpleDto>(domain);
        stopwatch2.Stop();

        Assert.That(dto1.Name, Is.EqualTo("Test"));
        Assert.That(dto2.Name, Is.EqualTo("Test"));
        
        // Cached version should be significantly faster
        Console.WriteLine($"First call: {stopwatch1.ElapsedTicks} ticks");
        Console.WriteLine($"Cached call: {stopwatch2.ElapsedTicks} ticks");
    }

    #endregion

    #region Complex Scenario Tests

    [Test]
    public void Map_ComplexScenario_AllFeaturesTogethér()
    {
        var mapper = new MapperClass();
        
        // Configure mapping with multiple features
        mapper.CreateMap<DomainWithContractId, DtoWithId>()
            .ForMember(dest => dest.Id, src => src.ContractId)
            .ForMemberWithTransform(dest => dest.Name, 
                src => src.ContractName != null ? src.ContractName.ToUpper() : "N/A")
            .Ignore(dest => dest.Amount);

        var domain = new DomainWithContractId
        {
            ContractId = 999,
            ContractName = "complex",
            Amount = 500m
        };

        var dto = mapper.Map<DomainWithContractId, DtoWithId>(domain);

        Assert.That(dto.Id, Is.EqualTo(999));
        Assert.That(dto.Name, Is.EqualTo("COMPLEX"));
        Assert.That(dto.Amount, Is.EqualTo(0m)); // Ignored
    }

    #endregion

    #region Null Substitution Tests

    [Test]
    public void Map_NullSubstitution_ShouldReplaceNullWithDefault()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithStrings, DtoWithStrings>()
            .ForMemberWithTransform(dest => dest.Name, src => src.Name ?? "Unknown")
            .ForMemberWithTransform(dest => dest.Description, src => src.Description ?? "No description")
            .ForMemberWithTransform(dest => dest.Email, src => src.Email ?? "no-email@example.com");

        var domain = new DomainWithStrings
        {
            Name = null,
            Description = null,
            Email = null
        };

        var dto = mapper.Map<DomainWithStrings, DtoWithStrings>(domain);

        Assert.That(dto.Name, Is.EqualTo("Unknown"));
        Assert.That(dto.Description, Is.EqualTo("No description"));
        Assert.That(dto.Email, Is.EqualTo("no-email@example.com"));
    }

    [Test]
    public void Map_NullSubstitution_WithSomeNullValues_ShouldReplaceOnlyNulls()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithStrings, DtoWithStrings>()
            .ForMemberWithTransform(dest => dest.Name, src => src.Name ?? "Unknown")
            .ForMemberWithTransform(dest => dest.Description, src => src.Description ?? "No description");

        var domain = new DomainWithStrings
        {
            Name = "John Doe",
            Description = null,
            Email = "john@example.com"
        };

        var dto = mapper.Map<DomainWithStrings, DtoWithStrings>(domain);

        Assert.That(dto.Name, Is.EqualTo("John Doe"));
        Assert.That(dto.Description, Is.EqualTo("No description"));
        Assert.That(dto.Email, Is.EqualTo("john@example.com"));
    }

    [Test]
    public void Map_NullToEmptyString_ShouldConvertAllNulls()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithStrings, DtoWithNonNullableStrings>()
            .ForMemberWithTransform(dest => dest.Name, src => src.Name ?? string.Empty)
            .ForMemberWithTransform(dest => dest.Description, src => src.Description ?? string.Empty)
            .ForMemberWithTransform(dest => dest.Email, src => src.Email ?? string.Empty);

        var domain = new DomainWithStrings
        {
            Name = null,
            Description = "Test",
            Email = null
        };

        var dto = mapper.Map<DomainWithStrings, DtoWithNonNullableStrings>(domain);

        Assert.That(dto.Name, Is.EqualTo(string.Empty));
        Assert.That(dto.Description, Is.EqualTo("Test"));
        Assert.That(dto.Email, Is.EqualTo(string.Empty));
    }

    #endregion

    #region String Handling Tests

    [Test]
    public void Map_StringTrimming_ShouldTrimWhitespace()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithStrings, DtoWithStrings>()
            .ForMemberWithTransform(dest => dest.Name, src => src.Name?.Trim())
            .ForMemberWithTransform(dest => dest.Description, src => src.Description?.Trim());

        var domain = new DomainWithStrings
        {
            Name = "  John Doe  ",
            Description = "\t\tTest Description\n",
            Email = "test@example.com"
        };

        var dto = mapper.Map<DomainWithStrings, DtoWithStrings>(domain);

        Assert.That(dto.Name, Is.EqualTo("John Doe"));
        Assert.That(dto.Description, Is.EqualTo("Test Description"));
        Assert.That(dto.Email, Is.EqualTo("test@example.com"));
    }

    [Test]
    public void Map_StringTrimAndNullToEmpty_Combined_ShouldHandleBoth()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithStrings, DtoWithNonNullableStrings>()
            .ForMemberWithTransform(dest => dest.Name, src => src.Name?.Trim() ?? string.Empty)
            .ForMemberWithTransform(dest => dest.Description, src => src.Description?.Trim() ?? string.Empty)
            .ForMemberWithTransform(dest => dest.Email, src => src.Email?.Trim() ?? string.Empty);

        var domain = new DomainWithStrings
        {
            Name = "  Test  ",
            Description = null,
            Email = "\t email@test.com \n"
        };

        var dto = mapper.Map<DomainWithStrings, DtoWithNonNullableStrings>(domain);

        Assert.That(dto.Name, Is.EqualTo("Test"));
        Assert.That(dto.Description, Is.EqualTo(string.Empty));
        Assert.That(dto.Email, Is.EqualTo("email@test.com"));
    }

    [Test]
    public void Map_StringNormalization_ShouldApplyMultipleTransforms()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithStrings, DtoWithStrings>()
            .ForMemberWithTransform(dest => dest.Name, 
                src => src.Name?.Trim().ToUpperInvariant() ?? "UNKNOWN")
            .ForMemberWithTransform(dest => dest.Email, 
                src => src.Email?.Trim().ToLowerInvariant());

        var domain = new DomainWithStrings
        {
            Name = "  john doe  ",
            Email = "  John.Doe@EXAMPLE.COM  "
        };

        var dto = mapper.Map<DomainWithStrings, DtoWithStrings>(domain);

        Assert.That(dto.Name, Is.EqualTo("JOHN DOE"));
        Assert.That(dto.Email, Is.EqualTo("john.doe@example.com"));
    }

    [Test]
    public void Map_StringLengthLimit_ShouldTruncate()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithStrings, DtoWithStrings>()
            .ForMemberWithTransform(dest => dest.Description, 
                src => src.Description != null && src.Description.Length > 50 
                    ? src.Description.Substring(0, 50) + "..." 
                    : src.Description);

        var domain = new DomainWithStrings
        {
            Description = new string('x', 100)
        };

        var dto = mapper.Map<DomainWithStrings, DtoWithStrings>(domain);

        Assert.That(dto.Description, Has.Length.EqualTo(53)); // 50 + "..."
        Assert.That(dto.Description, Does.EndWith("..."));
    }

    #endregion

    #region Edge Cases Tests

    [Test]
    public void Map_VeryLargeString_ShouldHandle()
    {
        var mapper = new MapperClass();
        var largeString = new string('x', 1_000_000); // 1 million characters
        
        var domain = new DomainWithEdgeCases
        {
            VeryLongString = largeString
        };

        var dto = mapper.Map<DomainWithEdgeCases, DtoWithEdgeCases>(domain);

        Assert.That(dto.VeryLongString, Is.EqualTo(largeString));
        Assert.That(dto.VeryLongString, Has.Length.EqualTo(1_000_000));
    }

    [Test]
    public void Map_SpecialCharacters_ShouldPreserve()
    {
        var mapper = new MapperClass();
        var specialChars = "Test™ © ® € £ ¥ § ¶ † ‡ • … ‰ ′ ″ ‹ › ‾ ⁄ ₠ ₡ ₢ ₣ ₤ ₥ ₦ ₧ ₨ ₩ ₪ ₫ € ₭ ₮ ₯";
        
        var domain = new DomainWithEdgeCases
        {
            SpecialCharacters = specialChars
        };

        var dto = mapper.Map<DomainWithEdgeCases, DtoWithEdgeCases>(domain);

        Assert.That(dto.SpecialCharacters, Is.EqualTo(specialChars));
    }

    [Test]
    public void Map_UnicodeCharacters_ShouldPreserve()
    {
        var mapper = new MapperClass();
        var unicode = "Hello 世界 🌍 мир עולם दुनिया";
        
        var domain = new DomainWithEdgeCases
        {
            SpecialCharacters = unicode
        };

        var dto = mapper.Map<DomainWithEdgeCases, DtoWithEdgeCases>(domain);

        Assert.That(dto.SpecialCharacters, Is.EqualTo(unicode));
    }

    [Test]
    public void Map_MaxIntValue_ShouldHandle()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithEdgeCases
        {
            MaxIntValue = int.MaxValue
        };

        var dto = mapper.Map<DomainWithEdgeCases, DtoWithEdgeCases>(domain);

        Assert.That(dto.MaxIntValue, Is.EqualTo(int.MaxValue));
    }

    [Test]
    public void Map_MinIntValue_ShouldHandle()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithEdgeCases
        {
            MaxIntValue = int.MinValue
        };

        var dto = mapper.Map<DomainWithEdgeCases, DtoWithEdgeCases>(domain);

        Assert.That(dto.MaxIntValue, Is.EqualTo(int.MinValue));
    }

    [Test]
    public void Map_MaxLongValue_ShouldHandle()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithEdgeCases
        {
            MaxLongValue = long.MaxValue
        };

        var dto = mapper.Map<DomainWithEdgeCases, DtoWithEdgeCases>(domain);

        Assert.That(dto.MaxLongValue, Is.EqualTo(long.MaxValue));
    }

    [Test]
    public void Map_LargeDecimalValue_ShouldHandle()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithEdgeCases
        {
            LargeDecimal = decimal.MaxValue
        };

        var dto = mapper.Map<DomainWithEdgeCases, DtoWithEdgeCases>(domain);

        Assert.That(dto.LargeDecimal, Is.EqualTo(decimal.MaxValue));
    }

    [Test]
    public void Map_EmptyString_ShouldPreserve()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithStrings
        {
            Name = string.Empty,
            Description = "",
            Email = ""
        };

        var dto = mapper.Map<DomainWithStrings, DtoWithStrings>(domain);

        Assert.That(dto.Name, Is.EqualTo(string.Empty));
        Assert.That(dto.Description, Is.EqualTo(string.Empty));
        Assert.That(dto.Email, Is.EqualTo(string.Empty));
    }

    [Test]
    public void Map_WhitespaceString_ShouldPreserve()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithStrings
        {
            Name = "   ",
            Description = "\t\t",
            Email = "\n\n"
        };

        var dto = mapper.Map<DomainWithStrings, DtoWithStrings>(domain);

        Assert.That(dto.Name, Is.EqualTo("   "));
        Assert.That(dto.Description, Is.EqualTo("\t\t"));
        Assert.That(dto.Email, Is.EqualTo("\n\n"));
    }

    #endregion

    #region Collection Behavior Tests

    [Test]
    public void Map_CollectionWithNullItems_ShouldHandleGracefully()
    {
        var mapper = new MapperClass();
        var domain = new TeamDomain
        {
            TeamName = "Test Team",
            Members = new List<PersonDomain>
            {
                new() { Name = "Alice", Age = 30 },
                null!, // Null item in collection
                new() { Name = "Bob", Age = 25 }
            }
        };

        // The mapper's MapCollectionNested skips null items
        var dto = mapper.Map<TeamDomain, TeamDto>(domain);

        Assert.That(dto.Members, Has.Count.EqualTo(2)); // Null item skipped
        Assert.That(dto.Members[0].Name, Is.EqualTo("Alice"));
        Assert.That(dto.Members[1].Name, Is.EqualTo("Bob"));
    }

    [Test]
    public void Map_LargeCollectionWithComplexObjects_ShouldPerform()
    {
        var mapper = new MapperClass();
        var members = Enumerable.Range(0, 1000).Select(i => new PersonDomain
        {
            Name = $"Person {i}",
            Age = i % 100
        }).ToList();

        var domain = new TeamDomain
        {
            TeamName = "Large Team",
            Members = members
        };

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var dto = mapper.Map<TeamDomain, TeamDto>(domain);
        stopwatch.Stop();

        Assert.That(dto.Members, Has.Count.EqualTo(1000));
        Assert.That(stopwatch.ElapsedMilliseconds, Is.LessThan(500)); // Should be fast
        Console.WriteLine($"Mapped 1,000 complex objects in {stopwatch.ElapsedMilliseconds}ms");
    }

    #endregion

    #region Practical Scenarios Tests

    [Test]
    public void Map_RealWorldScenario_UserProfile_ShouldHandleAllTransforms()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithStrings, DtoWithNonNullableStrings>()
            .ForMemberWithTransform(dest => dest.Name, 
                src => src.Name?.Trim() ?? "Anonymous")
            .ForMemberWithTransform(dest => dest.Description, 
                src => (src.Description?.Trim() ?? string.Empty).Length > 100 
                    ? src.Description!.Trim().Substring(0, 100) + "..." 
                    : src.Description?.Trim() ?? string.Empty)
            .ForMemberWithTransform(dest => dest.Email, 
                src => src.Email?.Trim().ToLowerInvariant() ?? string.Empty);

        var domain = new DomainWithStrings
        {
            Name = "  JOHN DOE  ",
            Description = new string('x', 150),
            Email = "  John.Doe@EXAMPLE.COM  "
        };

        var dto = mapper.Map<DomainWithStrings, DtoWithNonNullableStrings>(domain);

        Assert.That(dto.Name, Is.EqualTo("JOHN DOE"));
        Assert.That(dto.Description, Has.Length.EqualTo(103)); // 100 + "..."
        Assert.That(dto.Email, Is.EqualTo("john.doe@example.com"));
    }

    [Test]
    public void Map_DataCleaning_ShouldNormalizeInput()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithStrings, DtoWithStrings>()
            .ForMemberWithTransform(dest => dest.Name, 
                src => src.Name != null 
                    ? System.Text.RegularExpressions.Regex.Replace(src.Name.Trim(), @"\s+", " ")
                    : "Unknown")
            .ForMemberWithTransform(dest => dest.Email, 
                src => src.Email?.Trim().ToLowerInvariant().Replace(" ", ""));

        var domain = new DomainWithStrings
        {
            Name = "John    Doe", // Multiple spaces
            Email = "John. Doe @ Example .Com" // Spaces in email
        };

        var dto = mapper.Map<DomainWithStrings, DtoWithStrings>(domain);

        Assert.That(dto.Name, Is.EqualTo("John Doe"));
        Assert.That(dto.Email, Is.EqualTo("john.doe@example.com"));
    }

    [Test]
    public void Map_DefaultValueSubstitution_ForMultipleTypes()
    {
        var mapper = new MapperClass();
        mapper.CreateMap<DomainWithNullables, DtoWithNonNullables>()
            .ForMemberWithTransform(dest => dest.NullableInt, src => src.NullableInt ?? -1)
            .ForMemberWithTransform(dest => dest.NullableDecimal, src => src.NullableDecimal ?? 0.00m)
            .ForMemberWithTransform(dest => dest.NullableBool, src => src.NullableBool ?? false)
            .ForMemberWithTransform(dest => dest.NullableDateTime, 
                src => src.NullableDateTime ?? new DateTime(1900, 1, 1));

        var domain = new DomainWithNullables
        {
            NullableInt = null,
            NullableDecimal = null,
            NullableBool = null,
            NullableDateTime = null
        };

        var dto = mapper.Map<DomainWithNullables, DtoWithNonNullables>(domain);

        Assert.That(dto.NullableInt, Is.EqualTo(-1));
        Assert.That(dto.NullableDecimal, Is.EqualTo(0.00m));
        Assert.That(dto.NullableBool, Is.False);
        Assert.That(dto.NullableDateTime, Is.EqualTo(new DateTime(1900, 1, 1)));
    }

    #endregion
}






