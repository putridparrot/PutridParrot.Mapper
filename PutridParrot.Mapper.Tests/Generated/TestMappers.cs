namespace PutridParrot.Mapper.Tests.Generated;

[Mapper]
public partial class BasicMapper
{
    public partial SimpleDto Map(SimpleDomain source);
    public partial SimpleDomain Map(SimpleDto source);
    public partial SimpleDtoWithCollection Map(SimpleDomainWithCollection source);
    public partial DtoWithChild Map(DomainWithChild source);
    public partial TeamDto Map(TeamDomain source);
    public partial Level1Dto Map(Level1Domain source);
    public partial NodeDto Map(NodeDomain source);
    public partial DerivedDto Map(DerivedDomain source);
    public partial DtoWithEdgeCases Map(DomainWithEdgeCases source);
    public partial PersonRecordDto Map(PersonRecord source);
    public partial DtoWithInitProperties Map(DomainWithInitProperties source);
    public partial PositionalPersonDto MapToRecord(PersonDomain source);
}

[Mapper]
public partial class TypeHandlingMapper
{
    public partial DtoWithEnum Map(DomainWithEnum source);
    public partial DtoWithEnumAsString MapToString(DomainWithEnum source);
    public partial DtoWithStatusDto MapToStatusDto(DomainWithEnum source);
    public partial DtoWithNullables Map(DomainWithNullables source);
    public partial DtoWithNonNullables MapToNonNullable(DomainWithNullables source);
}

[Mapper]
public partial class CollectionMapper
{
    public partial DtoWithArrays Map(DomainWithArrays source);
    public partial DtoWithLists MapToLists(DomainWithArrays source);
    public partial DtoWithSets MapToSets(DomainWithArrays source);
    public partial DtoWithWidenedNumbers MapToWidened(DomainWithArrays source);
    public partial DtoWithDifferentCollections Map(DomainWithDifferentCollections source);
    public partial DtoWithDictionary Map(DomainWithDictionary source);
}

[Mapper]
public partial class ConfiguredMapper
{
    [MapProperty(nameof(DomainWithContractId.ContractId), nameof(DtoWithId.Id))]
    [MapProperty(nameof(DomainWithContractId.ContractName), nameof(DtoWithId.Name))]
    public partial DtoWithId Map(DomainWithContractId source);

    [MapProperty(nameof(DtoWithId.Id), nameof(DomainWithContractId.ContractId))]
    [MapProperty(nameof(DtoWithId.Name), nameof(DomainWithContractId.ContractName))]
    public partial DomainWithContractId Map(DtoWithId source);

    [MapperIgnoreTarget(nameof(SimpleDto.Age))]
    public partial SimpleDto MapIgnoringAge(SimpleDomain source);

    [MapperIgnoreTarget(nameof(DtoWithId.Id))]
    [MapperIgnoreTarget(nameof(DtoWithId.Name))]
    [MapperIgnoreTarget(nameof(DtoWithId.Amount))]
    public partial DtoWithId MapIgnoringAll(DomainWithContractId source);
}

/// <summary>
/// Static mapper with a hand-written conversion, used for every Status -> string member.
/// </summary>
[Mapper]
public static partial class UpperCaseStatusMapper
{
    public static partial DtoWithEnumAsString Map(DomainWithEnum source);

    private static string MapStatus(Status status) => status.ToString().ToUpperInvariant();
}
