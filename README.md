# PutridParrot.Mapper

An object mapper whose mappings are generated at compile time by a Roslyn source generator:
no reflection, no runtime expression compilation, and safe for trimming and Native AOT.

Targets .NET Standard 2.0 and later. Consuming projects need C# 9 or later (for partial methods with return values).

## Usage

Declare a `partial` class marked `[Mapper]` with `partial` mapping methods; the generator writes the bodies.

```csharp
using PutridParrot.Mapper;

[Mapper]
public partial class ContractMapper
{
    // Members with matching names are mapped automatically
    public partial PersonDto Map(Person source);

    // Differently named members, and nested paths
    [MapProperty(nameof(Contract.ContractId), nameof(ContractDto.Id))]
    [MapProperty("Customer.Address.City", nameof(ContractDto.City))]
    // A per-member transform
    [MapProperty(nameof(Contract.Name), nameof(ContractDto.Name), Use = nameof(OrUnknown))]
    // A member computed from the whole source
    [MapPropertyFromSource(nameof(ContractDto.Summary), Use = nameof(Summarise))]
    // Members to leave at their default value
    [MapperIgnoreTarget(nameof(ContractDto.AuditTrail))]
    public partial ContractDto Map(Contract source);

    private string OrUnknown(string? name) => name ?? "Unknown";
    private string Summarise(Contract contract) => $"{contract.ContractId}: {contract.Name}";

    // Any other single-argument method on the mapper converts every member of those types
    private string FormatStatus(Status status) => status.ToString().ToUpperInvariant();
}
```

Static mapper classes with `static partial` methods work too.

### Migrating from the runtime mapper

| Runtime `Mapper` | Generated mapper |
| --- | --- |
| `CreateMap<A, B>()` | `public partial B Map(A source);` |
| `.ForMember(d => d.Id, s => s.ContractId)` | `[MapProperty(nameof(A.ContractId), nameof(B.Id))]` |
| `.ForMemberWithTransform(d => d.Name, s => ...)` | `[MapPropertyFromSource(nameof(B.Name), Use = nameof(Method))]` |
| `.Ignore(d => d.Amount)` | `[MapperIgnoreTarget(nameof(B.Amount))]` |
| `mapper.Map<A, B>(a)` | `mapper.Map(a)` |

## What is mapped

| Source → target | Generated code |
| --- | --- |
| Same type | Direct assignment (reference types are not deep-cloned) |
| Implicit conversion (e.g. `int` → `long`, derived → base) | Direct assignment |
| `T?` → `T` | `GetValueOrDefault()` |
| Enum → enum | Matched by member name (`[Flags]` enums are cast by value) |
| Enum ↔ string | `ToString()` / `Enum.Parse` |
| Collections (`T[]`, `List<T>`, `IEnumerable<T>`, `IList<T>`, `ICollection<T>`, `IReadOnly*`, `HashSet<T>`, `ISet<T>`) | A new collection, converting elements as needed |
| Dictionaries (`Dictionary`, `IDictionary`, `IReadOnlyDictionary`) | A new dictionary, converting keys and values as needed |
| Nested object | Calls the mapper's method for that pair, or generates a private one |

A target member with no same-named source member is **flattened** when its name is a path through
the source: `AddressStreet` maps from `Address.Street`. Paths, whether flattened or given to
`[MapProperty]`, are null-safe: a `null` part way along maps as the target's default.

Targets are created with an accessible parameterless constructor plus an object initializer
(so `init` properties work), or, failing that, the widest constructor whose parameters can all be
matched to source members by name (positional records).

A `null` nested object or collection maps to `null`. A `null` argument to a declared mapping method
throws `ArgumentNullException`, unless the parameter is declared nullable (`Source?`), in which case the method returns `null`.

### Shared and cyclic references

By default each reference is mapped independently, so an object graph with a cycle (a child that
references its parent) recurses until the stack overflows. Opt in to reference tracking for such graphs:

```csharp
[Mapper(PreserveReferences = true)]
public partial class TreeMapper
{
    public partial NodeDto Map(Node source);
}
```

Within one call, each source object then maps to exactly one target instance, so cycles and shared
references are reproduced in the result. Each target is registered before its settable members are
mapped. A cycle that passes through a constructor parameter or an `init`-only member can't be
preserved, because those are assigned before the target exists.

## Diagnostics

| ID | Severity | Meaning |
| --- | --- | --- |
| PPM001 | Error | Mapping method must have one by-value parameter and a non-void return type |
| PPM002 | Warning | Target member has no matching source member |
| PPM003 | Error | No conversion between a source and target member's types |
| PPM004 | Error | `[MapProperty]` / `[MapPropertyFromSource]` / `[MapperIgnoreTarget]` names an unknown member or path |
| PPM005 | Error | Target type has no usable constructor |
| PPM006 | Error | Mapper class (and any containing types) must be `partial` |
| PPM007 | Error | Mapper classes cannot be generic |
| PPM008 | Warning | Source enum member has no same-named member in the target enum |
| PPM009 | Error | `Use` doesn't name a suitable single-argument method on the mapper |

Set `<EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>` in your project to see the
generated code under `obj/`.

## Legacy runtime mapper

`Mapper.Map<TSource, TDestination>()` with `CreateMap().ForMember(...)` is the original reflection
and expression-tree based mapper. It still works but is marked `[Obsolete]`; use the table above to migrate.
