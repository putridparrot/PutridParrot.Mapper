using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using AM = AutoMapper;

namespace PutridParrot.Mapper.Benchmarks;

[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class MappingBenchmarks
{
    private readonly Address _address = TestData.Address();
    private readonly Customer _customer = TestData.Customer(1);
    private readonly List<Customer> _customers = TestData.Customers(100);

    private readonly IMapper _profileMapper =
        new MapperConfiguration(cfg => cfg.AddProfile<BenchmarkProfile>()).CreateMapper();

    private readonly AttributeMapper _attributeMapper = new();

    private readonly AM.IMapper _autoMapper =
        new AM.MapperConfiguration(cfg => cfg.AddProfile<AutoMapperProfile>()).CreateMapper();

    private readonly MapperlyMapper _mapperly = new();

    // ---- Flat object ----

    [Benchmark(Baseline = true), BenchmarkCategory("Flat")]
    public AddressDto Flat_HandWritten() => HandWritten.Map(_address);

    [Benchmark, BenchmarkCategory("Flat")]
    public AddressDto Flat_PutridParrot_Profile() => _profileMapper.Map<AddressDto>(_address);

    [Benchmark, BenchmarkCategory("Flat")]
    public AddressDto Flat_PutridParrot_Attribute() => _attributeMapper.Map(_address);

    [Benchmark, BenchmarkCategory("Flat")]
    public AddressDto Flat_AutoMapper() => _autoMapper.Map<AddressDto>(_address);

    [Benchmark, BenchmarkCategory("Flat")]
    public AddressDto Flat_Mapperly() => _mapperly.Map(_address);

    // ---- One customer with 10 orders, flattened address ----

    [Benchmark(Baseline = true), BenchmarkCategory("Nested")]
    public CustomerDto Nested_HandWritten() => HandWritten.Map(_customer);

    [Benchmark, BenchmarkCategory("Nested")]
    public CustomerDto Nested_PutridParrot_Profile() => _profileMapper.Map<CustomerDto>(_customer);

    [Benchmark, BenchmarkCategory("Nested")]
    public CustomerDto Nested_PutridParrot_Attribute() => _attributeMapper.Map(_customer);

    [Benchmark, BenchmarkCategory("Nested")]
    public CustomerDto Nested_AutoMapper() => _autoMapper.Map<CustomerDto>(_customer);

    [Benchmark, BenchmarkCategory("Nested")]
    public CustomerDto Nested_Mapperly() => _mapperly.Map(_customer);

    // ---- 100 customers ----

    [Benchmark(Baseline = true), BenchmarkCategory("Collection")]
    public List<CustomerDto> Collection_HandWritten() => HandWritten.Map(_customers);

    [Benchmark, BenchmarkCategory("Collection")]
    public List<CustomerDto> Collection_PutridParrot_Profile() => _profileMapper.Map<List<CustomerDto>>(_customers);

    [Benchmark, BenchmarkCategory("Collection")]
    public List<CustomerDto> Collection_PutridParrot_Attribute() => _attributeMapper.Map(_customers);

    [Benchmark, BenchmarkCategory("Collection")]
    public List<CustomerDto> Collection_AutoMapper() => _autoMapper.Map<List<CustomerDto>>(_customers);

    [Benchmark, BenchmarkCategory("Collection")]
    public List<CustomerDto> Collection_Mapperly() => _mapperly.Map(_customers);
}
