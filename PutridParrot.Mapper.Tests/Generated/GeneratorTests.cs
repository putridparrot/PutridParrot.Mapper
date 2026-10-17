using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using PutridParrot.Mapper.Generators;

namespace PutridParrot.Mapper.Tests.Generated;

/// <summary>
/// Drives the generator over source snippets to check diagnostics and incremental caching.
/// </summary>
[TestFixture]
public class GeneratorTests
{
    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Latest);

    private static readonly ImmutableArray<MetadataReference> References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Append(typeof(MapperAttribute).Assembly.Location)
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

    [Test]
    public void UnrelatedEdit_ReusesCachedOutput()
    {
        var compilation = CreateCompilation($$"""
            using PutridParrot.Mapper;
            {{Types}}
            [Mapper] public partial class M { public partial Target Map(Source source); }
            """);

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new MapperGenerator().AsSourceGenerator()],
            parseOptions: ParseOptions,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        driver = driver.RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("class Unrelated { }", ParseOptions)));

        var outputs = driver.GetRunResult().Results.Single()
            .TrackedOutputSteps.SelectMany(step => step.Value)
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
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new MapperGenerator().AsSourceGenerator()], parseOptions: ParseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(CreateCompilation(source), out var output, out var diagnostics);

        var generated = driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()).ToArray();
        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();

        return new GeneratorRun(diagnostics, errors, generated);
    }

    private sealed record GeneratorRun(ImmutableArray<Diagnostic> GeneratorDiagnostics, Diagnostic[] CompilationErrors, string[] GeneratedSources);
}
