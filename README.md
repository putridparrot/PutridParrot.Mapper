# PutridParrot.Mapper

Object mapping for .NET, generated at compile time by Roslyn source generators: no reflection, no expression
compilation, trimming and Native AOT safe. Mapping mistakes (unmapped members, impossible conversions) are compiler
warnings and errors instead of runtime failures.

There are two packages:

| Package | Use it for |
| --- | --- |
| `PutridParrot.Mapper` | [`[Mapper]` classes](#mapper-classes): you declare methods and call them directly. The fastest option, with no dependencies. Recommended for new code. |
| `PutridParrot.Mapper.Profiles` | An [AutoMapper-style API](#automapper-style-api): `Profile`, `CreateMap`, `IMapper`, dependency injection. For migrating from AutoMapper, or when you need one `IMapper` that maps anything. Includes `PutridParrot.Mapper`, so you can use both. |

Both use the `PutridParrot.Mapper` namespace.

## Requirements

| | `PutridParrot.Mapper` | `PutridParrot.Mapper.Profiles` |
| --- | --- | --- |
| **SDK** | .NET 8 SDK, or Visual Studio 2022 17.8 | .NET 9.0.200 SDK, or Visual Studio 2022 17.12 (it uses C# interceptors) |
| **Language** | C# 9 | C# 11 |
| **Runs on** | Anything that supports .NET Standard 2.0, including .NET Framework | The same |

These are minimum versions. Projects targeting .NET Framework or .NET Standard default to C# 7.3, so set
`<LangVersion>latest</LangVersion>`. The Profiles package enables interceptors itself (it adds
`PutridParrot.Mapper.Generated` to `InterceptorsNamespaces`).

## `[Mapper]` classes

Declare a partial class with a partial method for each mapping. Members that match by name are mapped for you;
write an ordinary method for each one that doesn't:

```csharp
[Mapper]
public static partial class OrderMaps
{
    public static partial OrderDto ToDto(this Order order);

    [MapTo(nameof(OrderDto.CustomerName))]
    private static string CustomerName(Order order) => $"{order.Customer.FirstName} {order.Customer.LastName}";
}

var dto = order.ToDto();
```

A `[MapTo]` method takes the whole source object and supplies one target member. It applies to every mapping in
the class whose source fits its parameter and whose target has that member, including nested objects. If several
fit, the one with the closest parameter type is used. Its result is converted like any other member. A `[MapTo]`
that matches nothing is a compile error (PPM012), so renames and typos can't go unnoticed.

Mappers can also be instance classes, for example to use injected services, and each mapping method can carry its
own configuration, which takes priority over `[MapTo]`:

```csharp
[Mapper]
public partial class ContractMapper
{
    [MapProperty(nameof(Contract.ContractId), nameof(ContractDto.Id))]
    [MapProperty(nameof(Contract.Name), nameof(ContractDto.Name), Use = nameof(OrUnknown))]
    [MapPropertyFromSource(nameof(ContractDto.Summary), Use = nameof(Summarise))]
    [MapperIgnoreTarget(nameof(ContractDto.AuditTrail))]
    public partial ContractDto Map(Contract source);

    private string OrUnknown(string? name) => name ?? "Unknown";
    private string Summarise(Contract contract) => $"{contract.ContractId}: {contract.Name}";

    // Any other single-argument method converts every member of those types
    private string FormatStatus(Status status) => status.ToString().ToUpperInvariant();
}
```

### Updating an existing object

A method that takes a source and a target assigns to the target's members instead of creating an object. It
returns `void`, or the target:

```csharp
[Mapper]
public static partial class OrderMaps
{
    [MapperIgnoreTarget(nameof(Order.Id))]
    public static partial void ApplyTo(this OrderEdit edit, Order order);

    // With this, order.Address is updated in place; without it, it's replaced with a new Address
    [MapperIgnoreTarget(nameof(Address.Id))]
    private static partial void Update(AddressEdit edit, Address address);

    // Used when order.Address is null. Optional: only needed here to ignore Id
    [MapperIgnoreTarget(nameof(Address.Id))]
    private static partial Address Create(AddressEdit edit);
}

edit.ApplyTo(order);
```

- **Order of parameters:** the source is always first.
- **Nested objects** are replaced, unless the class declares an update method for exactly those types. Declare one for nested Entity Framework entities, so that the same row is updated.
- **Collections** are replaced, not merged.
- **Null source values** are copied, so a null clears the target member.
- **Init-only members** can't be updated (PPM013). Get-only members are left alone.
- **Targets** must be classes. `void` methods need an accessibility modifier (`private` is fine): without one, C# treats them as optional hooks.

### Query projections

A method from `IQueryable<S>` to `IQueryable<D>` becomes a `Select` that query providers such as Entity Framework
Core can translate, so only the columns the DTO needs are read:

```csharp
[Mapper]
public static partial class OrderMaps
{
    [MapperIgnoreTarget(nameof(OrderDto.Notes))]
    public static partial OrderDto ToDto(this Order order);

    public static partial IQueryable<OrderDto> ProjectToDto(this IQueryable<Order> orders);

    [MapTo(nameof(OrderDto.Total))]
    private static decimal Total(Order order) => order.Lines.Sum(l => l.Quantity * l.Price);
}

var dtos = await db.Orders.Where(o => o.IsOpen).ProjectToDto().ToListAsync();
```

- **One set of rules:** a projection without mapping attributes of its own uses those of the mapping method declared for the same types (here `ToDto`), as do nested objects. If it has any, only its own apply.
- **Your methods** (`[MapTo]`, `Use` and conversions) are copied into the query, so each must be a single expression built from its argument and static members. `?.` is allowed; statements, `switch` and instance members aren't (PPM014). Whether a call inside one can run in the database is up to the provider.
- **Recursion:** a query can't recurse. A single object that leads back to one already being projected is `null` (PPM015); through a collection it's an error. Ignore the member on the mapping method to resolve either.

### How it behaves

Every mapping is a direct method call with no lookup. Nested objects use the mapper's method for that type
pair, or a generated private one. `[Mapper(PreserveReferences = true)]` handles cyclic graphs. This style is
stricter than the Profile API: enum members must match by name, a null collection maps to `null`, and there
is no automatic conversion to `string` or between numeric types beyond what C# allows implicitly.

## AutoMapper-style API

This needs the `PutridParrot.Mapper.Profiles` package.

```csharp
using PutridParrot.Mapper;

public class OrderProfile : Profile
{
    public OrderProfile()
    {
        CreateMap<Order, OrderDto>()
            .ForMember(d => d.CustomerName, o => o.MapFrom(s => s.Customer.FirstName + " " + s.Customer.LastName))
            .ForMember(d => d.City, o => o.MapFrom(s => s.Customer.Address.City))   // null-safe member path
            .ForMember(d => d.Notes, o => o.Ignore())
            .ReverseMap();

        CreateMap<OrderLine, OrderLineDto>();
    }
}

// Startup
services.AddMapper(cfg => cfg.AddProfile<OrderProfile>());    // or services.AddMapper(typeof(OrderProfile)) to scan

// Use
var dto = mapper.Map<OrderDto>(order);
var dtos = mapper.Map<List<OrderDto>>(orders);
mapper.Map(order, existingDto);
```

`AddMapper` can be called several times, for example once per module: the maps are combined, and a profile
added by several calls is used once. Two different maps for the same pair of types still throw.

Without DI: `var mapper = new MapperConfiguration(cfg => cfg.AddProfile<OrderProfile>()).CreateMapper();`.
Maps can also be declared inline: `new MapperConfiguration(cfg => cfg.CreateMap<A, B>())`.

### How it works

Each `CreateMap<S, D>()` call, together with the fluent chain after it, is read at compile time and turned
into a plain C# mapping method. The `CreateMap` call is then intercepted so that, when the profile runs, the
map is registered with that generated method. Lambdas in the chain (`MapFrom`, `Condition`, `BeforeMap`, ...)
still run as ordinary delegates; they are never compiled from expression trees.

`mapper.Map<List<OrderDto>>(orders)` calls are intercepted too, so collections are built by generated code
(this needs the source's static type to be a collection, not `object`). Other `Map` calls look the map up by
the source's runtime type, as AutoMapper does.

Set `<EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>` to see the generated code under `obj/`.

### Migrating from AutoMapper

1. Replace the AutoMapper package with PutridParrot.Mapper.Profiles.
2. Replace `using AutoMapper;` with `using PutridParrot.Mapper;`.
3. Replace `services.AddAutoMapper(...)` with `services.AddMapper(...)`.
4. Build, and work through any warnings: they are the problems `AssertConfigurationIsValid` would have found at runtime.

Configure each map in one fluent chain on `CreateMap`. Configuration applied through a stored variable or a
helper method can't be seen by the generator: it's reported as PPM010, and building the `MapperConfiguration`
throws.

### Supported configuration

| Map | |
| --- | --- |
| `ForMember(d => d.X, o => ...)`, `ForMember("X", o => ...)` | Member options below |
| `ReverseMap()` | Matches by name and reverses simple `MapFrom(s => s.Y)` renames |
| `ConstructUsing(...)`, `ConvertUsing(...)` | Delegate overloads |
| `BeforeMap(...)`, `AfterMap(...)` | |
| `PreserveReferences()` | Shared references map to one instance, and cycles terminate |
| `ValidateMemberList(MemberList.None)` | Turns off unmapped-member warnings for the map |

| Member | |
| --- | --- |
| `MapFrom(s => ...)`, `MapFrom((s, d) => ...)`, `MapFrom((s, d, m, ctx) => ...)` | A plain member path (`s => s.A.B`, with `!` or `?.` allowed) becomes null-safe member access; anything else runs as a delegate |
| `MapFrom("A.B")` | |
| `Ignore()`, `Condition(...)`, `PreCondition(...)`, `NullSubstitute(...)` | |

These behave as they do in AutoMapper:

- **Members:** matched by name, and flattened (`AddressCity` comes from `Address.City`).
- **Nested objects and collection elements:** mapped through the map configured for their types, looked up at runtime, so the map can live in another profile or another assembly.
- **Null values:** a `null` collection maps to an empty one, and a `null` source object maps to `null`.
- **Conversions:**
  - Enums are matched by name, falling back to the value. Strings convert to enum members ignoring case.
  - Anything converts to `string`, and `IConvertible` types convert with `System.Convert` (for example `"42"` becomes `42`).
  - Any implicit conversion the language allows is used.
- **Derived types and interfaces:** a source without its own map uses the map for its nearest base class, then for the most specific interface it implements. If several unrelated interfaces match, `Map` throws.
- **Records and immutable types:** constructors (including positional records) and `init`/`required` members are supported.

**Cyclic graphs** need `PreserveReferences()`. Without it, mapping one throws a `MappingException` before the stack
overflows (as does a graph nested too deeply for the stack).

#### Query projection (`ProjectTo`)

```csharp
using PutridParrot.Mapper.QueryableExtensions;

var authors = await db.Authors.ProjectTo<AuthorDto>(mapper.ConfigurationProvider).ToListAsync();
// or: mapper.ProjectTo<AuthorDto>(db.Authors)
```

Each map also gets a generated projection expression, so the query provider (for example Entity Framework
Core) selects only the columns the DTO needs. The projection is built from ordinary C# at compile time and
assembled without compiling anything at runtime.

- **What translates:**
  - Conventions, flattening, nested maps and collections.
  - Enums, numeric and `string` conversions.
  - `MapFrom` member paths, and `MapFrom` lambdas built from members, operators and static or extension method calls (`s => s.Lines.Sum(l => l.Amount)`). The lambda is copied into the projection.
- **What can't be projected:** a map that uses `Condition`, `PreCondition`, `NullSubstitute` or `ConvertUsing`, or a `MapFrom` that captures a local variable or uses the destination. `ProjectTo` throws, listing each reason. Such maps still work with `Map`.
- **Cycles:** a back-reference to a single object (`order.Customer` inside `customer.Orders`) is projected as `null`. A collection that repeats a map already being projected (`node.Children`) throws, because a query can't recurse.

#### Not supported (yet)

`Include`/`IncludeBase` (polymorphic map inheritance); `ForPath`, `ForCtorParam`, `ForAllMembers`; resolver
and converter classes (`IValueResolver`, `ITypeConverter`, `MapFrom<TResolver>()`); naming conventions; value
transformers; `MaxDepth`; open generic maps; per-call `Items`; `ProjectTo` parameters and explicit expansion;
merging into existing destination collections; unflattening in `ReverseMap`; flattening from `GetX()` methods.

## Performance

Mean time per call, compared with hand-written mapping code (.NET 10, BenchmarkDotNet short job).
Lower is better.

| Scenario | Hand-written | Profile API | `[Mapper]` API | AutoMapper 14 | Mapperly 4.3 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Flat object | 7 ns | 39 ns | 7 ns | 48 ns | 7 ns |
| Customer with 10 orders | 84 ns | 206 ns | 109 ns | 207 ns | 90 ns |
| 100 customers | 9.9 µs | 18.3 µs | 11.7 µs | 18.4 µs | 12.5 µs |

- **The Profile API** is as fast as AutoMapper, without reflection or runtime compilation. It pays for a map lookup by type at the top-level call, so that maps can live in any profile.
- **The `[Mapper]` API** compiles to direct method calls, and runs close to hand-written code.

Run the benchmarks with `dotnet run -c Release --project PutridParrot.Mapper.Benchmarks -- --filter *`.

## Diagnostics

| ID | Severity | Meaning |
| --- | --- | --- |
| PPM001 | Error | Mapping method must have one by-value parameter and a non-void return type, or be a valid update method |
| PPM002 | Warning | Target member has no matching source member |
| PPM003 | Error | No conversion between a source and target member's types |
| PPM004 | Error | Configuration names an unknown member or path |
| PPM005 | Error | Target type has no usable constructor (Profile maps: add `ConstructUsing`) |
| PPM006 | Error | `[Mapper]` class (and any containing types) must be `partial` |
| PPM007 | Error | `[Mapper]` classes cannot be generic |
| PPM008 | Warning | Source enum member has no same-named member in the target enum (`[Mapper]` only) |
| PPM009 | Error | `Use` doesn't name a suitable single-argument method on the mapper |
| PPM010 | Warning | Configuration the generator can't analyze (it won't be applied) |
| PPM011 | Error | A type in `CreateMap` is private or protected, so generated code can't reach it |
| PPM012 | Error | `[MapTo]` method has the wrong signature, matches no mapping, or duplicates another |
| PPM013 | Warning | An update method can't set an init-only member |
| PPM014 | Error | A `[Mapper]` projection contains something a query can't (the message says what) |
| PPM015 | Warning | A `[Mapper]` projection leaves a recursive member null |

All of them can be suppressed with `#pragma warning disable` or configured in `.editorconfig`.

## Building and releasing

```shell
dotnet test PutridParrot.Mapper.slnx
```

**Package tests:** the projects in `PackageTests` install the built packages as a user would: `Core` uses only
`PutridParrot.Mapper`, and `Profiles` only `PutridParrot.Mapper.Profiles`. Use a new version each
time, as NuGet caches packages by version:

```shell
dotnet pack PutridParrot.Mapper -c Release -o artifacts -p:Version=0.0.0-local.1
dotnet pack PutridParrot.Mapper.Profiles -c Release -o artifacts -p:Version=0.0.0-local.1
cd PackageTests/Profiles
dotnet run -p:MapperVersion=0.0.0-local.1                              # -p:TestFramework=net48 for .NET Framework
```

**Releasing:** push a version tag (`git tag v1.2.3`, then `git push origin v1.2.3`). CI tests both packages, publishes them
to nuget.org using the `NUGET_API_KEY` repository secret, and creates a GitHub release. A suffix such as
`v1.2.3-preview.1` makes it a prerelease.

## Licence

[MIT](https://github.com/putridparrot/PutridParrot.Mapper/blob/main/LICENSE)
