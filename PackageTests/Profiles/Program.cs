using Microsoft.Extensions.DependencyInjection;
using PackageTests;
using PutridParrot.Mapper;
using PutridParrot.Mapper.QueryableExtensions;

using var services = new ServiceCollection()
    .AddMapper(cfg => cfg.AddProfile<OrderProfile>())
    .BuildServiceProvider();
var mapper = services.GetRequiredService<IMapper>();
var order = Checks.CreateOrder();

Checks.Check("Profile map", mapper.Map<OrderDto>(order).CustomerName, "Ada Lovelace");
Checks.Check("Profile collection", mapper.Map<List<OrderDto>>(new List<Order> { order }).Count, 1);
Checks.Check("Profile projection", Query.Of(order).ProjectTo<OrderDto>(mapper.ConfigurationProvider).ToList()[0].Lines[0].Total, 6);
Checks.CheckThrowsForCycle("Profile cyclic graph", node => mapper.Map<NodeDto>(node));
Checks.CheckMapperClasses();

return Checks.Finish();

public class OrderProfile : Profile
{
    public OrderProfile()
    {
        CreateMap<Order, OrderDto>()
            .ForMember(d => d.CustomerName, o => o.MapFrom(s => s.Customer.First + " " + s.Customer.Last));
        CreateMap<Line, LineDto>()
            .ForMember(d => d.Total, o => o.MapFrom(s => s.Quantity * s.Price));
        CreateMap<Node, NodeDto>();
    }
}
