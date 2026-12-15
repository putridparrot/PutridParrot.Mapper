using Microsoft.CodeAnalysis;

namespace PutridParrot.Mapper.Generators;

internal static class Diagnostics
{
    private const string Category = "PutridParrot.Mapper";

    public static readonly DiagnosticDescriptor InvalidSignature = new(
        "PPM001",
        "Invalid mapping method signature",
        "Mapping method '{0}' must have exactly one by-value parameter and a non-void return type, or update an existing object by taking a source and a target class and returning void or the target",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnmappedTargetMember = new(
        "PPM002",
        "Unmapped target member",
        "Target member '{0}.{1}' has no matching source member on '{2}'; add [MapProperty], [MapTo] or [MapperIgnoreTarget]",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NoConversion = new(
        "PPM003",
        "No conversion between member types",
        "Cannot map '{0}' ({1}) to '{2}' ({3}); add a mapping method for these types to the mapper",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnknownMember = new(
        "PPM004",
        "Attribute refers to an unknown member",
        "'{0}' is not a mappable member of '{1}'",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NoUsableConstructor = new(
        "PPM005",
        "No usable constructor for target type",
        "'{0}' has no accessible constructor whose parameters can all be mapped from '{1}'",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor MapperMustBePartial = new(
        "PPM006",
        "Mapper class must be partial",
        "'{0}' must be declared partial (as must any containing types) to be used as a mapper",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor GenericMapperNotSupported = new(
        "PPM007",
        "Generic mapper classes are not supported",
        "Mapper '{0}' cannot be generic or nested in a generic type",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnmatchedEnumMember = new(
        "PPM008",
        "Enum member has no counterpart in target enum",
        "Enum member '{0}.{1}' has no member with the same name in '{2}'; mapping that value will throw",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InvalidUseMethod = new(
        "PPM009",
        "Use method not found or has the wrong signature",
        "Use = '{0}' must name a method on the mapper taking a single '{1}' argument (static if the mapping method is static)",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnsupportedConfiguration = new(
        "PPM010",
        "Mapping configuration can't be analyzed",
        "{0} can't be analyzed by the source generator; the generated map won't include it",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InaccessibleType = new(
        "PPM011",
        "Mapped type is not accessible to generated code",
        "'{0}' must be public or internal to be used in CreateMap (generated code can't reach private or protected types)",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InvalidMapTo = new(
        "PPM012",
        "MapTo method can't be used",
        "[MapTo(\"{0}\")] on '{1}' can't be used: {2}",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InitOnlyMemberNotUpdated = new(
        "PPM013",
        "Init-only member can't be updated",
        "'{0}.{1}' is init-only, so '{2}' can't update it; add [MapperIgnoreTarget] if that's intended",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor CannotProject = new(
        "PPM014",
        "Mapping can't be translated to a query",
        "'{0}' can't project '{1}': {2}",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor RecursiveProjection = new(
        "PPM015",
        "Projection leaves out a recursive member",
        "'{0}' projects '{1}' as null, because a query can't recurse; add [MapperIgnoreTarget] to the mapping from '{2}' to '{3}' if that's intended",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);
}
