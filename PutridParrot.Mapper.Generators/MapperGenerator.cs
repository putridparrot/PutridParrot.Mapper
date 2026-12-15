using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PutridParrot.Mapper.Generators;

[Generator(LanguageNames.CSharp)]
public sealed class MapperGenerator : IIncrementalGenerator
{
    private const string MapperAttributeName = "PutridParrot.Mapper.MapperAttribute";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // [Mapper] partial classes
        var mappers = context.SyntaxProvider.ForAttributeWithMetadataName(
            MapperAttributeName,
            static (node, _) => node is ClassDeclarationSyntax,
            static (ctx, ct) => MapperEmitter.Emit((INamedTypeSymbol)ctx.TargetSymbol, ctx.SemanticModel.Compilation, ct));

        context.RegisterSourceOutput(mappers, static (spc, result) =>
        {
            foreach (var diagnostic in result.Diagnostics)
                spc.ReportDiagnostic(diagnostic.ToDiagnostic());

            if (result.Source is not null)
                spc.AddSource(result.HintName, result.Source);
        });

        // AutoMapper-style CreateMap / Map call sites, intercepted into one generated file
        var sites = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => ProfileMapEmitter.IsCandidate(node),
                static (ctx, ct) => ProfileMapEmitter.Transform(ctx, ct))
            .Where(static site => site is not null)
            .Select(static (site, _) => site!)
            .Collect();

        context.RegisterSourceOutput(sites, static (spc, results) =>
        {
            foreach (var diagnostic in results.SelectMany(r => r.Diagnostics))
                spc.ReportDiagnostic(diagnostic.ToDiagnostic());

            if (ProfileMapEmitter.Combine(results) is { } source)
                spc.AddSource("PutridParrot.Mapper.Interceptors.g.cs", source);
        });
    }
}
