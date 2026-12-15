using System.Linq;
using Microsoft.CodeAnalysis;

namespace PutridParrot.Mapper.Generators;

/// <summary>Implements the maps declared with CreateMap in the AutoMapper-style API.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class ProfileGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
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
