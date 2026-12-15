using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PutridParrot.Mapper.Generators;

/// <summary>Implements the partial methods of [Mapper] classes.</summary>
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
    }
}
