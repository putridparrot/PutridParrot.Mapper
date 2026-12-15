using AM = AutoMapper;

namespace PutridParrot.Mapper.Benchmarks;

// ---- PutridParrot.Mapper, Profile API (AutoMapper-compatible) ----

public class BenchmarkProfile : Profile
{
    public BenchmarkProfile()
    {
        CreateMap<Address, AddressDto>();
        CreateMap<Order, OrderDto>();
        CreateMap<Customer, CustomerDto>();
    }
}

// ---- PutridParrot.Mapper, [Mapper] attribute API ----

[Mapper]
public partial class AttributeMapper
{
    public partial AddressDto Map(Address source);
    public partial CustomerDto Map(Customer source);
    public partial List<CustomerDto> Map(List<Customer> source);
}

// ---- AutoMapper ----

public class AutoMapperProfile : AM.Profile
{
    public AutoMapperProfile()
    {
        CreateMap<Address, AddressDto>();
        CreateMap<Order, OrderDto>();
        CreateMap<Customer, CustomerDto>();
    }
}

// ---- Mapperly ----

[Riok.Mapperly.Abstractions.Mapper]
public partial class MapperlyMapper
{
    public partial AddressDto Map(Address source);
    public partial CustomerDto Map(Customer source);
    public partial List<CustomerDto> Map(List<Customer> source);
}

// ---- Hand-written baseline ----

public static class HandWritten
{
    public static AddressDto Map(Address source) => new()
    {
        Street = source.Street,
        City = source.City,
        ZipCode = source.ZipCode
    };

    public static CustomerDto Map(Customer source)
    {
        var orders = new List<OrderDto>(source.Orders.Count);
        foreach (var order in source.Orders)
            orders.Add(new OrderDto { Id = order.Id, Total = order.Total, Placed = order.Placed });

        return new CustomerDto
        {
            Id = source.Id,
            FirstName = source.FirstName,
            LastName = source.LastName,
            Email = source.Email,
            AddressCity = source.Address?.City,
            Orders = orders
        };
    }

    public static List<CustomerDto> Map(List<Customer> source)
    {
        var result = new List<CustomerDto>(source.Count);
        foreach (var customer in source)
            result.Add(Map(customer));
        return result;
    }
}
