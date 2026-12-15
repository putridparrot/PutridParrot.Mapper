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
    public partial List<PersonDto> MapPeople(List<PersonDomain> source);
    public partial string MapStatus(Status status);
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
/// Per-member transforms: the generated equivalents of ForMemberWithTransform.
/// </summary>
[Mapper]
public partial class TransformMapper
{
    [MapProperty(nameof(DomainWithEnum.Status), nameof(DtoWithEnumAsInt.Status), Use = nameof(StatusToInt))]
    public partial DtoWithEnumAsInt MapToInt(DomainWithEnum source);

    [MapProperty(nameof(DomainWithStringNumber.NumberAsString), nameof(DtoWithParsedNumber.NumberAsString), Use = nameof(ParseOrZero))]
    public partial DtoWithParsedNumber Map(DomainWithStringNumber source);

    [MapProperty(nameof(DomainWithNumericTypes.FloatValue), nameof(DtoWithConvertedTypes.FloatValue), Use = nameof(ToDecimal))]
    public partial DtoWithConvertedTypes Map(DomainWithNumericTypes source);

    // Only Name is substituted; Description and Email must not pick up the string -> string Use method
    [MapProperty(nameof(DomainWithStrings.Name), nameof(DtoWithNonNullableStrings.Name), Use = nameof(OrUnknown))]
    public partial DtoWithNonNullableStrings Map(DomainWithStrings source);

    [MapPropertyFromSource(nameof(PersonSummaryDto.Summary), Use = nameof(Summarise))]
    [MapPropertyFromSource(nameof(PersonSummaryDto.NameLength), Use = nameof(NameLength))]
    public partial PersonSummaryDto Map(PersonDomain source);

    private int StatusToInt(Status status) => (int)status;
    private int ParseOrZero(string? value) => int.TryParse(value, out var number) ? number : 0;
    private decimal ToDecimal(float value) => (decimal)value;
    private string OrUnknown(string? value) => value ?? "Unknown";
    private string Summarise(PersonDomain person) => $"{person.Name} ({person.Age})";
    private int NameLength(PersonDomain person) => person.Name?.Length ?? 0;
}

[Mapper]
public partial class FlatteningMapper
{
    // AddressStreet/AddressCity/AddressZipCode resolve to Address.Street etc. automatically
    public partial FlattenedPersonDto Map(PersonWithAddress source);

    [MapProperty("Address.City", nameof(PersonCityDto.Town))]
    public partial PersonCityDto MapToCity(PersonWithAddress source);
}

[Mapper(PreserveReferences = true)]
public partial class GraphMapper
{
    public partial NodeDto Map(NodeDomain source);
    public partial TeamDto Map(TeamDomain source);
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
