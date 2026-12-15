using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using PutridParrot.Mapper.Generators;

namespace PutridParrot.Mapper.Tests.Generated;

/// <summary>
/// Drives both generators over source snippets to check diagnostics and incremental caching.
/// </summary>
[TestFixture]
public class GeneratorTests
{
    // As build/PutridParrot.Mapper.Profiles.props sets for consumers
    private static readonly CSharpParseOptions ParseOptions = new CSharpParseOptions(LanguageVersion.Latest)
        .WithFeatures([new KeyValuePair<string, string>("InterceptorsNamespaces", "PutridParrot.Mapper.Generated")]);

    private static readonly ImmutableArray<MetadataReference> References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Append(typeof(MapperAttribute).Assembly.Location)
        .Append(typeof(Profile).Assembly.Location)
        .Distinct()
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
        .ToImmutableArray();

    private const string Types = """
        public class Source { public string? Name { get; set; } public int Age { get; set; } }
        public class Target { public string? Name { get; set; } public int Age { get; set; } }
        """;

    [Test]
    public void ValidMapper_ProducesNoDiagnostics_AndCompiles()
    {
        var result = Run($$"""
            using PutridParrot.Mapper;
            {{Types}}
            [Mapper] public partial class M { public partial Target Map(Source source); }
            """);

        Assert.That(result.GeneratorDiagnostics, Is.Empty);
        Assert.That(result.CompilationErrors, Is.Empty);
        Assert.That(result.GeneratedSources, Has.Length.EqualTo(1));
    }

    [Test]
    public void UnmappedTargetMember_ReportsPPM002()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public class Source { public int Age { get; set; } }
            public class Target { public int Age { get; set; } public string? Extra { get; set; } }
            [Mapper] public partial class M { public partial Target Map(Source source); }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM002" }));
        Assert.That(result.GeneratorDiagnostics[0].GetMessage(), Does.Contain("Target.Extra"));
        Assert.That(result.CompilationErrors, Is.Empty);
    }

    [Test]
    public void IgnoredTargetMember_SuppressesPPM002()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public class Source { public int Age { get; set; } }
            public class Target { public int Age { get; set; } public string? Extra { get; set; } }
            [Mapper] public partial class M
            {
                [MapperIgnoreTarget(nameof(Target.Extra))]
                public partial Target Map(Source source);
            }
            """);

        Assert.That(result.GeneratorDiagnostics, Is.Empty);
    }

    [Test]
    public void IncompatibleMemberTypes_ReportsPPM003()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public class Source { public string? Age { get; set; } }
            public class Target { public int Age { get; set; } }
            [Mapper] public partial class M { public partial Target Map(Source source); }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM003" }));
    }

    [Test]
    public void IncompatibleMemberTypes_ResolvedByHandWrittenMethod()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public class Source { public string? Age { get; set; } }
            public class Target { public int Age { get; set; } }
            [Mapper] public partial class M
            {
                public partial Target Map(Source source);
                private int ParseAge(string? value) => int.TryParse(value, out var age) ? age : 0;
            }
            """);

        Assert.That(result.GeneratorDiagnostics, Is.Empty);
        Assert.That(result.CompilationErrors, Is.Empty);
        Assert.That(result.GeneratedSources[0], Does.Contain("Age = ParseAge(source.Age)"));
    }

    [Test]
    public void UnknownMemberInMapProperty_ReportsPPM004()
    {
        var result = Run($$"""
            using PutridParrot.Mapper;
            {{Types}}
            [Mapper] public partial class M
            {
                [MapProperty("Missing", "Name")]
                public partial Target Map(Source source);
            }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM004" }));
    }

    [Test]
    public void TargetWithoutUsableConstructor_ReportsPPM005()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public class Source { public int Age { get; set; } }
            public class Target { public Target(string unrelated) { } public int Age { get; set; } }
            [Mapper] public partial class M { public partial Target Map(Source source); }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM005" }));
    }

    [Test]
    public void NonPartialMapper_ReportsPPM006()
    {
        var result = Run($$"""
            using PutridParrot.Mapper;
            {{Types}}
            [Mapper] public class M { }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM006" }));
        Assert.That(result.GeneratedSources, Is.Empty);
    }

    [Test]
    public void InvalidSignature_ReportsPPM001()
    {
        var result = Run($$"""
            using PutridParrot.Mapper;
            {{Types}}
            [Mapper] public partial class M { public partial Target Map(Source source, int extra); }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM001" }));
    }

    [Test]
    public void EnumMemberWithoutCounterpart_ReportsPPM008()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public enum A { One, Two, Three }
            public enum B { One, Two }
            public class Source { public A Value { get; set; } }
            public class Target { public B Value { get; set; } }
            [Mapper] public partial class M { public partial Target Map(Source source); }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM008" }));
        Assert.That(result.GeneratorDiagnostics[0].GetMessage(), Does.Contain("A.Three"));
        Assert.That(result.CompilationErrors, Is.Empty);
    }

    [Test]
    public void NestedTypesAndKeywordNames_Compile()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            namespace Outer.Inner;
            public class Source { public int @class { get; set; } }
            public class Target { public int @class { get; set; } }
            public partial class Container
            {
                [Mapper] internal static partial class M
                {
                    internal static partial Target Map(Source @event);
                }
            }
            """);

        Assert.That(result.GeneratorDiagnostics, Is.Empty);
        Assert.That(result.CompilationErrors, Is.Empty);
    }

    [Test]
    public void MissingUseMethod_ReportsPPM009()
    {
        var result = Run($$"""
            using PutridParrot.Mapper;
            {{Types}}
            [Mapper] public partial class M
            {
                [MapProperty(nameof(Source.Name), nameof(Target.Name), Use = "DoesNotExist")]
                public partial Target Map(Source source);
            }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM009" }));
    }

    [Test]
    public void UseMethodWithWrongParameterType_ReportsPPM009()
    {
        var result = Run($$"""
            using PutridParrot.Mapper;
            {{Types}}
            [Mapper] public partial class M
            {
                [MapProperty(nameof(Source.Name), nameof(Target.Name), Use = nameof(Twice))]
                public partial Target Map(Source source);
                private string Twice(int value) => (value * 2).ToString();
            }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM009" }));
    }

    [Test]
    public void MapPropertyFromSourceWithoutUse_ReportsPPM009()
    {
        var result = Run($$"""
            using PutridParrot.Mapper;
            {{Types}}
            [Mapper] public partial class M
            {
                [MapPropertyFromSource(nameof(Target.Name))]
                public partial Target Map(Source source);
            }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM009" }));
    }

    [Test]
    public void UnknownDottedPath_ReportsPPM004()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public class Inner { public string? City { get; set; } }
            public class Source { public Inner? Address { get; set; } }
            public class Target { public string? Town { get; set; } }
            [Mapper] public partial class M
            {
                [MapProperty("Address.Town", nameof(Target.Town))]
                public partial Target Map(Source source);
            }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM004" }));
    }

    [Test]
    public void PreserveReferences_WithStaticMapperRecordsAndInitMembers_Compiles()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public class Node { public string? Name { get; set; } public Node? Next { get; set; } }
            public class NodeDto { public string? Name { get; init; } public NodeDto? Next { get; set; } }
            public record Pair(string? Name, int Count);
            public class PairSource { public string? Name { get; set; } public int Count { get; set; } }
            public struct Point { public int X { get; set; } }
            public struct PointDto { public int X { get; set; } }
            [Mapper(PreserveReferences = true)] public static partial class M
            {
                public static partial NodeDto Map(Node source);
                public static partial Pair Map(PairSource source);
                public static partial PointDto Map(Point source);
            }
            """);

        Assert.That(result.GeneratorDiagnostics, Is.Empty);
        Assert.That(result.CompilationErrors, Is.Empty);
        Assert.That(result.GeneratedSources[0], Does.Contain("Name = source.Name,"), "init-only members belong in the initializer");
        Assert.That(result.GeneratedSources[0], Does.Contain("target.Next = "), "settable members are assigned after registration");
    }

    #region MapTo

    private const string MapToTypes = """
        public interface INamed { string? Name { get; } }
        public class Source : INamed { public string? Name { get; set; } }
        public class Target { public string? Name { get; set; } }
        """;

    [TestCase("[MapTo(\"Nmae\")] static string A(Source s) => \"\";", "has a target member 'Nmae'", TestName = "MapTo_UnknownMember_ReportsPPM012")]
    [TestCase("[MapTo(\"Name\")] static string A(int s) => \"\";", "from 'int'", TestName = "MapTo_UnrelatedSource_ReportsPPM012")]
    [TestCase("[MapTo(\"Name\")] static string A(Source s, int x) => \"\";", "only parameter", TestName = "MapTo_ExtraParameter_ReportsPPM012")]
    [TestCase("[MapTo(\"Name\")] static void A(Source s) { }", "return a value", TestName = "MapTo_Void_ReportsPPM012")]
    [TestCase("[MapTo(\"Name\")] string A(Source s) => \"\";", "must be static", TestName = "MapTo_InstanceForStaticMapping_ReportsPPM012")]
    [TestCase("[MapTo(\"Name\")] static string A(Source s) => \"\"; [MapTo(\"Name\")] static string B(Source s) => \"\";", "'A' also maps", TestName = "MapTo_Duplicate_ReportsPPM012")]
    public void InvalidMapTo_ReportsPPM012(string method, string reason)
    {
        var result = Run($$"""
            using PutridParrot.Mapper;
            {{MapToTypes}}
            [Mapper] public partial class M { public static partial Target Map(Source source); {{method}} }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM012" }));
        Assert.That(result.GeneratorDiagnostics[0].GetMessage(), Does.Contain(reason));
        Assert.That(result.GeneratorDiagnostics[0].Location.IsInSource, Is.True);
    }

    [Test]
    public void MapTo_ClosestParameterTypeWins_AndIsNotAGeneralConverter()
    {
        var result = Run($$"""
            using PutridParrot.Mapper;
            {{MapToTypes}}
            [Mapper] public static partial class M
            {
                public static partial Target Map(this Source source);
                [MapTo("Name")] static string General(INamed s) => "general";
                [MapTo("Name")] static string Specific(Source s) => "specific";
            }
            """);

        Assert.That(result.GeneratorDiagnostics, Is.Empty);
        Assert.That(result.CompilationErrors, Is.Empty);
        Assert.That(result.GeneratedSources.Single(), Does.Contain("Map(this global::Source source)").And.Contain("Name = Specific(source),"));
    }

    #endregion

    #region Update methods

    [Test]
    public void Update_InitOnlyMember_ReportsPPM013_UnlessIgnored()
    {
        const string types = """
            public class S { public int A { get; set; } public int B { get; set; } }
            public class D { public int A { get; init; } public int B { get; set; } }
            """;

        var reported = Run($$"""
            using PutridParrot.Mapper;
            {{types}}
            [Mapper] public partial class M { public partial void Update(S source, D target); }
            """);
        var ignored = Run($$"""
            using PutridParrot.Mapper;
            {{types}}
            [Mapper] public partial class M { [MapperIgnoreTarget("A")] public partial void Update(S source, D target); }
            """);

        Assert.That(Ids(reported), Is.EqualTo(new[] { "PPM013" }));
        Assert.That(reported.CompilationErrors, Is.Empty);
        Assert.That(reported.GeneratedSources.Single(), Does.Contain("target.B = source.B;").And.Not.Contain("target.A"));
        Assert.That(ignored.GeneratorDiagnostics, Is.Empty);
    }

    [TestCase("public partial void Update(Source source, Value target);", TestName = "Update_StructTarget_ReportsPPM001")]
    [TestCase("public partial Source Update(Source source, Target target);", TestName = "Update_ReturningAnotherType_ReportsPPM001")]
    [TestCase("public partial void Update(Source source, ref Target target);", TestName = "Update_RefTarget_ReportsPPM001")]
    public void InvalidUpdate_ReportsPPM001(string method)
    {
        var result = Run($$"""
            using PutridParrot.Mapper;
            {{Types}}
            public struct Value { public int Age { get; set; } }
            [Mapper] public partial class M { {{method}} }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM001" }));
    }

    [Test]
    public void VoidPartialWithoutAccessibility_IsLeftAsAnOptionalHook()
    {
        var result = Run($$"""
            using PutridParrot.Mapper;
            {{Types}}
            [Mapper] public partial class M { public partial Target Map(Source source); partial void OnMapped(Source source, Target target); }
            """);

        Assert.That(result.GeneratorDiagnostics, Is.Empty);
        Assert.That(result.GeneratedSources.Single(), Does.Not.Contain("OnMapped"));
    }

    #endregion

    #region Mapper projections

    [TestCase("[MapTo(\"Name\")] static string? A(S s) { var x = s.Name; return x; }", "isn't a single expression", TestName = "Projection_MethodWithStatements_ReportsPPM014")]
    [TestCase("[MapTo(\"Name\")] string? A(S s) => s.Name + _suffix; private string _suffix = \"\";", "refers to '_suffix'", TestName = "Projection_MethodUsingInstanceState_ReportsPPM014")]
    [TestCase("[MapTo(\"Name\")] static string A(S s) => s.Name switch { null => \"\", var n => n };", "expression tree can't contain", TestName = "Projection_MethodWithSwitch_ReportsPPM014")]
    public void UntranslatableProjection_ReportsPPM014(string method, string reason)
    {
        var result = Run($$"""
            using System.Linq;
            using PutridParrot.Mapper;
            public class S { public string? Name { get; set; } }
            public class D { public string? Name { get; set; } }
            [Mapper] public partial class M { public partial IQueryable<D> Project(IQueryable<S> source); {{method}} }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM014" }));
        Assert.That(result.GeneratorDiagnostics[0].GetMessage(), Does.Contain("'D.Name'").And.Contain(reason));
        Assert.That(result.CompilationErrors, Is.Empty);
    }

    [Test]
    public void Projection_EnumMemberWithoutCounterpart_ReportsPPM014()
    {
        var result = Run("""
            using System.Linq;
            using PutridParrot.Mapper;
            public enum A { One, Two }
            public enum B { One }
            public class S { public A Value { get; set; } }
            public class D { public B Value { get; set; } }
            [Mapper] public partial class M { public partial IQueryable<D> Project(IQueryable<S> source); }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM014" }));
        Assert.That(result.GeneratorDiagnostics[0].GetMessage(), Does.Contain("A.Two"));
    }

    [Test]
    public void Projection_Recursion_ReportsPPM015ForOneObject_AndPPM014ForACollection()
    {
        const string types = """
            public class S { public int Id { get; set; } public S? Parent { get; set; } public List<S> Children { get; set; } = new(); }
            public class D { public int Id { get; set; } public D? Parent { get; set; } public List<D> Children { get; set; } = new(); }
            """;

        var reported = Run($$"""
            using System.Collections.Generic;
            using System.Linq;
            using PutridParrot.Mapper;
            {{types}}
            [Mapper] public partial class M { public partial IQueryable<D> Project(IQueryable<S> source); }
            """);
        var ignored = Run($$"""
            using System.Collections.Generic;
            using System.Linq;
            using PutridParrot.Mapper;
            {{types}}
            [Mapper] public partial class M
            {
                [MapperIgnoreTarget("Parent")] [MapperIgnoreTarget("Children")] public partial D Map(S source);
                public partial IQueryable<D> Project(IQueryable<S> source);
            }
            """);

        Assert.That(Ids(reported), Is.EquivalentTo(new[] { "PPM015", "PPM014" }));
        Assert.That(reported.CompilationErrors, Is.Empty);
        Assert.That(ignored.GeneratorDiagnostics, Is.Empty);
        Assert.That(ignored.CompilationErrors, Is.Empty);
    }

    [Test]
    public void Projection_ConditionalAccessAndNestedCollections_Compile()
    {
        var result = Run("""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using PutridParrot.Mapper;
            public class Leaf { public string Name { get; set; } = ""; public DateTime? When { get; set; } }
            public class Branch { public List<Leaf> Leaves { get; set; } = new(); public Leaf? Top { get; set; } }
            public class Tree { public List<Branch> Branches { get; set; } = new(); public Branch? Main { get; set; } }
            public class LeafDto { public required string Name { get; set; } public int? Year { get; set; } }
            public class BranchDto { public LeafDto[] Leaves { get; set; } = []; public string? TopName { get; set; } }
            public class TreeDto { public List<BranchDto> Branches { get; set; } = new(); public string? First { get; set; } public int? Length { get; set; } }
            [Mapper] public static partial class M
            {
                public static partial IQueryable<TreeDto> Project(this IQueryable<Tree> trees);
                [MapTo("Year")] static int? Year(Leaf leaf) => leaf.When?.Year;
                [MapTo("First")] static string? First(Tree tree) => tree.Main?.Leaves?.First().Name.Trim();
                [MapTo("Length")] static int? Length(Tree tree) => tree.Main?.Top?.Name.Length;
            }
            """);

        Assert.That(result.GeneratorDiagnostics, Is.Empty);
        Assert.That(result.CompilationErrors, Is.Empty);
    }

    #endregion

    #region Profile API

    [Test]
    public void Profile_ValidMaps_InterceptAndCompile()
    {
        var result = Run($$"""
            using System.Collections.Generic;
            using PutridParrot.Mapper;
            {{Types}}
            public class P : Profile
            {
                public P()
                {
                    CreateMap<Source, Target>()
                        .ForMember(d => d.Name, o => o.MapFrom(s => s.Name + "!"))
                        .ReverseMap();
                }
            }
            public static class Use
            {
                public static List<Target> All(IMapper mapper, List<Source> items) => mapper.Map<List<Target>>(items);
                public static MapperConfiguration Inline() => new(cfg => cfg.CreateMap<Target, Source>());
            }
            """);

        Assert.That(result.GeneratorDiagnostics, Is.Empty);
        Assert.That(result.CompilationErrors, Is.Empty);
        var generated = result.GeneratedSources.Single();
        Assert.That(generated, Does.Contain("CreateMap_0(this global::PutridParrot.Mapper.Profile profile)"));
        Assert.That(generated, Does.Contain("CreateMap_2(this global::PutridParrot.Mapper.IProfileExpression profile)"), "inline cfg.CreateMap");
        Assert.That(generated, Does.Contain("Map_1(this global::PutridParrot.Mapper.IMapper mapper"), "collection Map call");
    }

    [Test]
    public void Profile_UnmappedMember_ReportsPPM002_UnlessValidationDisabled()
    {
        const string types = """
            public class S { public int A { get; set; } }
            public class D { public int A { get; set; } public int B { get; set; } }
            """;

        var validated = Run($$"""
            using PutridParrot.Mapper;
            {{types}}
            public class P : Profile { public P() { CreateMap<S, D>(); } }
            """);
        var unvalidated = Run($$"""
            using PutridParrot.Mapper;
            {{types}}
            public class P : Profile { public P() { CreateMap<S, D>().ValidateMemberList(MemberList.None); } }
            """);

        Assert.That(Ids(validated), Is.EqualTo(new[] { "PPM002" }));
        Assert.That(validated.GeneratorDiagnostics[0].Location.IsInSource, Is.True, "needed for #pragma suppression");
        Assert.That(unvalidated.GeneratorDiagnostics, Is.Empty);
    }

    [Test]
    public void Profile_DiagnosticsHonourPragmaSuppression()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public class S { public int A { get; set; } }
            public class D { public int B { get; set; } }
            public class P : Profile
            {
                public P()
                {
            #pragma warning disable PPM002
                    CreateMap<S, D>();
            #pragma warning restore PPM002
                }
            }
            """);

        // The driver applies #pragma to diagnostics located in source: suppressed ones are dropped or marked
        Assert.That(result.GeneratorDiagnostics.Where(d => d.Id == "PPM002" && !d.IsSuppressed), Is.Empty);
    }

    [Test]
    public void Profile_NestedDestinationMember_ReportsPPM010()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public class Inner { public string? City { get; set; } }
            public class S { public string? City { get; set; } }
            public class D { public Inner Address { get; set; } = new(); }
            public class P : Profile
            {
                public P() { CreateMap<S, D>().ForMember(d => d.Address.City, o => o.MapFrom(s => s.City)).ValidateMemberList(MemberList.None); }
            }
            """);

        Assert.That(Ids(result), Does.Contain("PPM010"));
    }

    [Test]
    public void Profile_PrivateNestedType_ReportsPPM011()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public class P : Profile
            {
                private class S { public int A { get; set; } }
                private class D { public int A { get; set; } }
                public P() { CreateMap<S, D>(); }
            }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM011" }));
    }

    [Test]
    public void Profile_TargetWithoutConstructor_ReportsPPM005_UnlessConstructUsing()
    {
        const string types = """
            public class S { public int A { get; set; } }
            public class D { public D(string unrelated) { } public int A { get; set; } }
            """;

        var withoutConstructUsing = Run($$"""
            using PutridParrot.Mapper;
            {{types}}
            public class P : Profile { public P() { CreateMap<S, D>(); } }
            """);
        var withConstructUsing = Run($$"""
            using PutridParrot.Mapper;
            {{types}}
            public class P : Profile { public P() { CreateMap<S, D>().ConstructUsing(s => new D("x")); } }
            """);

        Assert.That(Ids(withoutConstructUsing), Is.EqualTo(new[] { "PPM005" }));
        Assert.That(withConstructUsing.GeneratorDiagnostics, Is.Empty);
        Assert.That(withConstructUsing.CompilationErrors, Is.Empty);
    }

    [Test]
    public void Profile_MapFromMemberPaths_AreGeneratedNullSafe()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public class Inner { public string? City { get; set; } }
            public class S { public Inner? Address { get; set; } }
            public class D { public string? A { get; set; } public string? B { get; set; } public string? C { get; set; } public int? D2 { get; set; } }
            public class P : Profile
            {
                public P()
                {
                    CreateMap<S, D>()
                        .ForMember(d => d.A, o => o.MapFrom(s => s.Address!.City))
                        .ForMember(d => d.B, o => o.MapFrom(s => s.Address?.City))
                        .ForMember(d => d.C, o => o.MapFrom(s => s.Address!.City!.ToUpper()))
                        .ForMember(d => d.D2, o => o.MapFrom(s => s.Address!.City!.Length));
                }
            }
            """);

        var generated = result.GeneratedSources.Single();
        Assert.That(generated, Does.Contain("target.A = (source.Address is null ? default : source.Address.City);"));
        Assert.That(generated, Does.Contain("target.B = (source.Address is null ? default : source.Address.City);"));
        Assert.That(generated, Does.Contain("C_MapFrom"), "method calls stay delegates");
        Assert.That(generated, Does.Not.Contain("D2_MapFrom"));
        Assert.That(result.CompilationErrors, Is.Empty);
    }

    [Test]
    public void Profile_DestinationDependentMapFromForConstructorParameter_ReportsPPM010()
    {
        var result = Run("""
            using PutridParrot.Mapper;
            public class S { public string? Name { get; set; } }
            public record D(string? Name);
            public class P : Profile
            {
                public P() { CreateMap<S, D>().ForMember(d => d.Name, o => o.MapFrom((s, d) => s.Name)); }
            }
            """);

        Assert.That(Ids(result), Is.EqualTo(new[] { "PPM010" }));
        Assert.That(result.GeneratorDiagnostics[0].GetMessage(), Does.Contain("set while constructing"));
    }

    [Test]
    public void Profile_MapFromLambda_InlinedIntoProjection_WithQualifiedNames()
    {
        var result = Run("""
            using System.Linq;
            using System.Collections.Generic;
            using PutridParrot.Mapper;
            public class Line { public decimal Amount { get; set; } }
            public class S { public List<Line> Lines { get; set; } = new(); public string? Name { get; set; } }
            public class D { public decimal Total { get; set; } public string? Name { get; set; } }
            public class P : Profile
            {
                public P()
                {
                    var captured = "x";
                    CreateMap<S, D>()
                        .ForMember(d => d.Total, o => o.MapFrom(s => s.Lines.Sum(l => l.Amount)))
                        .ForMember(d => d.Name, o => o.MapFrom(s => s.Name + captured));
                }
            }
            """);

        var generated = result.GeneratedSources.Single();
        Assert.That(result.CompilationErrors, Is.Empty);
        Assert.That(generated, Does.Contain("Total = (global::System.Linq.Enumerable.Sum(__source.Lines, l => l.Amount)),"));
        Assert.That(generated, Does.Contain("refers to 'captured'"), "recorded as unprojectable");
    }

    #endregion

    #region Snapshots of generated code

    [Test]
    public void Snapshot_AttributeMapper()
    {
        var result = Run("""
            using System.Collections.Generic;
            using PutridParrot.Mapper;
            namespace Sample;
            public enum Kind { A, B }
            public enum KindDto { B, A }
            public class Address { public string? City { get; set; } }
            public class Line { public int Qty { get; set; } }
            public class Order { public int Id { get; set; } public Address? Address { get; set; } public List<Line> Lines { get; set; } = new(); public Kind Kind { get; set; } public string? Code { get; set; } }
            public class LineDto { public long Qty { get; set; } }
            public class OrderDto { public int Number { get; set; } public string? AddressCity { get; set; } public LineDto[] Lines { get; set; } = []; public KindDto Kind { get; set; } public string? Code { get; set; } }
            [Mapper]
            public partial class OrderMapper
            {
                [MapProperty(nameof(Order.Id), nameof(OrderDto.Number))]
                [MapProperty(nameof(Order.Code), nameof(OrderDto.Code), Use = nameof(Upper))]
                public partial OrderDto Map(Order source);
                private string? Upper(string? value) => value?.ToUpperInvariant();
            }
            """);

        Assert.That(result.CompilationErrors, Is.Empty);
        Snapshot.Match(result.GeneratedSources.Single());
    }

    [Test]
    public void Snapshot_Profile()
    {
        var result = Run("""
            using System.Collections.Generic;
            using PutridParrot.Mapper;
            namespace Sample;
            public class Address { public string? City { get; set; } }
            public class Customer { public int Id { get; set; } public string First { get; set; } = ""; public string Last { get; set; } = ""; public Address? Address { get; set; } public List<Order> Orders { get; set; } = new(); public string? Phone { get; set; } }
            public class Order { public decimal Total { get; set; } }
            public class OrderDto { public decimal Total { get; set; } }
            public class CustomerDto
            {
                public CustomerDto(string id) => Id = id;
                public string Id { get; set; }
                public string? Name { get; set; }
                public string? AddressCity { get; set; }
                public List<OrderDto> Orders { get; set; } = new();
                public string? Phone { get; set; }
            }
            public class CustomerProfile : Profile
            {
                public CustomerProfile()
                {
                    CreateMap<Customer, CustomerDto>()
                        .ForMember(d => d.Name, o => o.MapFrom(s => s.First + " " + s.Last))
                        .ForMember(d => d.Phone, o => { o.Condition(s => s.Phone != null); o.NullSubstitute("none"); })
                        .ReverseMap()
                        .ForMember(d => d.First, o => o.Ignore());
                    CreateMap<Order, OrderDto>().PreserveReferences();
                }
            }
            public static class Usage
            {
                public static List<CustomerDto> All(IMapper mapper, IEnumerable<Customer> customers) => mapper.Map<List<CustomerDto>>(customers);
            }
            """);

        Assert.That(result.CompilationErrors, Is.Empty);
        Snapshot.Match(result.GeneratedSources.Single());
    }

    #endregion

    [Test]
    public void UnrelatedEdit_ReusesCachedOutput()
    {
        var compilation = CreateCompilation($$"""
            using PutridParrot.Mapper;
            {{Types}}
            [Mapper] public partial class M { public partial Target Map(Source source); }
            public class P : Profile { public P() { CreateMap<Source, Target>().ForMember(d => d.Age, o => o.Ignore()); } }
            """);

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new MapperGenerator().AsSourceGenerator(), new ProfileGenerator().AsSourceGenerator()],
            parseOptions: ParseOptions,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        driver = driver.RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("class Unrelated { }", ParseOptions)));

        var outputs = driver.GetRunResult().Results
            .SelectMany(result => result.TrackedOutputSteps)
            .SelectMany(step => step.Value)
            .SelectMany(step => step.Outputs)
            .Select(output => output.Reason)
            .ToArray();

        Assert.That(outputs, Is.Not.Empty);
        Assert.That(outputs, Has.All.Matches<IncrementalStepRunReason>(
            reason => reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged));
    }

    private static string[] Ids(GeneratorRun result) =>
        result.GeneratorDiagnostics.Select(d => d.Id).ToArray();

    private static CSharpCompilation CreateCompilation(string source) =>
        CSharpCompilation.Create(
            "GeneratorTestAssembly",
            [CSharpSyntaxTree.ParseText(source, ParseOptions)],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    private static GeneratorRun Run(string source)
    {
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new MapperGenerator().AsSourceGenerator(), new ProfileGenerator().AsSourceGenerator()], parseOptions: ParseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(CreateCompilation(source), out var output, out var diagnostics);

        var generated = driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()).ToArray();
        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();

        return new GeneratorRun(diagnostics, errors, generated);
    }

    private sealed record GeneratorRun(ImmutableArray<Diagnostic> GeneratorDiagnostics, Diagnostic[] CompilationErrors, string[] GeneratedSources);
}
