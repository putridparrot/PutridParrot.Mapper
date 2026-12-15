using PutridParrot.Mapper.Tests.Generated;

namespace PutridParrot.Mapper.Tests.Profiles;

public class CustomerProfile : Profile
{
    public CustomerProfile()
    {
        CreateMap<Customer, CustomerDto>()
            // delegate
            .ForMember(d => d.FullName, o => o.MapFrom(s => s.FirstName + " " + s.LastName))
            // member path: generated as null-safe access, so a null Address doesn't throw
            .ForMember(d => d.Town, o => o.MapFrom(s => s.Address!.City))
            // string path
            .ForMember(d => d.Postcode, o => o.MapFrom("Address.ZipCode"))
            .ForMember(d => d.OrderCount, o => o.MapFrom(s => s.Orders!.Count))
            .ForMember(d => d.Internal, o => o.Ignore());
        // Id (int -> string), AddressCity (flattened), Orders (nested map), Status (enum), LoyaltyPoints (string -> int) by convention

        CreateMap<Order, OrderDto>();
    }
}

public class ContactProfile : Profile
{
    public ContactProfile()
    {
        CreateMap<Contact, ContactDto>()
            .ForMember(d => d.Phone, o =>
            {
                o.PreCondition(s => s.Priority > 0);
                o.NullSubstitute("n/a");
            })
            .ForMember(d => d.Name, o => o.Condition((s, d) => d.Name is null))
            .ReverseMap();
    }
}

public class RenameProfile : Profile
{
    public RenameProfile()
    {
        CreateMap<DomainWithContractId, DtoWithId>()
            .ForMember(d => d.Id, o => o.MapFrom(s => s.ContractId))
            .ForMember(d => d.Name, o => o.MapFrom(s => s.ContractName))
            .ReverseMap();
    }
}

public class AccountProfile : Profile
{
    public AccountProfile()
    {
        CreateMap<Account, AccountDto>()
            .ConstructUsing(s => new AccountDto(s.Owner ?? "unknown"))
            .ForMember(d => d.Owner, o => o.Ignore())
            .ForMember(d => d.Log, o => o.Ignore())
            .BeforeMap((s, d) => d.Log.Add("before"))
            .AfterMap((s, d) => d.Log.Add("after"));

        CreateMap<Money, string>()
            .ConvertUsing(m => $"{m.Amount:0.00} {m.Currency}");
    }
}

public class WidgetSource
{
    public string? Name { get; set; }
}

public class Widget
{
    public Widget(string? name) => Name = name;

    public string? Name { get; set; }
}

/// <summary>Counts MapFrom calls for a member that is both a constructor parameter and settable.</summary>
public class WidgetProfile : Profile
{
    public static int NameCalls;

    public WidgetProfile()
    {
        CreateMap<WidgetSource, Widget>()
            .ForMember(d => d.Name, o => o.MapFrom(s => Count(s.Name)));
    }

    private static string? Count(string? name)
    {
        Interlocked.Increment(ref NameCalls);
        return name?.ToUpperInvariant();
    }
}

public class GraphProfile : Profile
{
    public GraphProfile()
    {
        CreateMap<Node, NodeModel>().PreserveReferences();
    }
}

public class RecordProfile : Profile
{
    public RecordProfile()
    {
        CreateMap<PersonDomain, PositionalPersonDto>();
        CreateMap<BaseDomain, BaseDto>();
        CreateMap<DerivedDomain, DerivedDto>();
    }
}
