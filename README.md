# PutridParrot.Mapper

An object mapper whose mappings are generated at compile time by a Roslyn source generator:
no reflection, no runtime expression compilation, and safe for trimming and Native AOT.

## Usage

Declare a `partial` class marked `[Mapper]` with `partial` mapping methods; the generator writes the bodies.

```csharp
using PutridParrot.Mapper;

[Mapper]
public partial class ContractMapper
{
    // Members with matching names are mapped automatically
    public partial PersonDto Map(Person source);

    // Differently named members
    [MapProperty(nameof(Contract.ContractId), nameof(ContractDto.Id))]
    // Members to leave at their default value
    [MapperIgnoreTarget(nameof(ContractDto.AuditTrail))]
    public partial ContractDto Map(Contract source);

    // Any single-argument method on the mapper is used to convert members of those types
    private string FormatStatus(Status status) => status.ToString().ToUpperInvariant();
}
```

Static mapper classes with `static partial` methods work too.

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

Targets are created with an accessible parameterless constructor plus an object initializer
(so `init` properties work), or, failing that, the widest constructor whose parameters can all be
matched to source members by name (positional records).

A `null` nested object or collection maps to `null`. A `null` argument to a declared mapping method
throws `ArgumentNullException`, unless the parameter is declared nullable (`Source?`), in which case the method returns `null`.

## Diagnostics

| ID | Severity | Meaning |
| --- | --- | --- |
| PPM001 | Error | Mapping method must have one by-value parameter and a non-void return type |
| PPM002 | Warning | Target member has no matching source member |
| PPM003 | Error | No conversion between a source and target member's types |
| PPM004 | Error | `[MapProperty]` / `[MapperIgnoreTarget]` names an unknown member |
| PPM005 | Error | Target type has no usable constructor |
| PPM006 | Error | Mapper class (and any containing types) must be `partial` |
| PPM007 | Error | Mapper classes cannot be generic |
| PPM008 | Warning | Source enum member has no same-named member in the target enum |

Set `<EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>` in your project to see the
generated code under `obj/`.

## Limitations

- Object graphs containing cycles (e.g. a child that references its parent) recurse until the stack overflows.
- No flattening (`Address.Street` → `AddressStreet`) yet; use a hand-written method on the mapper.

## Legacy runtime mapper

`Mapper.Map<TSource, TDestination>()` with `CreateMap().ForMember(...)` is the original reflection
and expression-tree based mapper. It still works but is superseded by the generator.
