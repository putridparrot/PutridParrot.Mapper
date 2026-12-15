using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace PutridParrot.Mapper.Generators;

/// <summary>
/// Turns a user's <c>MapFrom(s => ...)</c> lambda body into text that is valid inside a generated expression tree:
/// type and static member names fully qualified, extension methods called statically, the lambda parameter renamed.
/// Fails (with a reason) for anything an expression tree can't contain or that depends on the profile's scope.
/// </summary>
internal static class ExpressionInliner
{
    public static string? TryInline(SemanticModel model, ExpressionSyntax argument, string parameterName,
        CancellationToken cancellationToken, out string? failure)
    {
        failure = null;

        if (argument is not LambdaExpressionSyntax lambda)
        {
            failure = "the MapFrom argument isn't a lambda";
            return null;
        }

        var parameterSyntax = lambda switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter,
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1 } parenthesized => parenthesized.ParameterList.Parameters[0],
            _ => null,
        };

        if (lambda.ExpressionBody is not { } body || parameterSyntax is null
            || model.GetDeclaredSymbol(parameterSyntax, cancellationToken) is not { } parameter)
        {
            failure = "the MapFrom lambda has a statement body";
            return null;
        }

        var unsupported = body.DescendantNodesAndSelf().FirstOrDefault(n => !IsAllowed(n));
        if (unsupported is not null)
        {
            failure = $"the MapFrom lambda uses '{unsupported}', which an expression tree can't contain";
            return null;
        }

        var rewriter = new Rewriter(model, parameter, parameterName, lambda, cancellationToken);
        var rewritten = (ExpressionSyntax)rewriter.Visit(body);
        if (rewriter.Failure is not null)
        {
            failure = rewriter.Failure;
            return null;
        }

        return $"({rewritten.NormalizeWhitespace().ToFullString()})";
    }

    /// <summary>The syntax an expression tree lambda may contain (and this rewriter understands).</summary>
    private static bool IsAllowed(SyntaxNode node) => node switch
    {
        ArgumentSyntax argument => argument.NameColon is null && argument.RefKindKeyword.IsKind(SyntaxKind.None),
        LambdaExpressionSyntax lambda => lambda.ExpressionBody is not null,
        AssignmentExpressionSyntax assignment => assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
                                                 && assignment.Parent.IsKind(SyntaxKind.ObjectInitializerExpression),
        InitializerExpressionSyntax initializer => !initializer.IsKind(SyntaxKind.WithInitializerExpression),
        MemberAccessExpressionSyntax access => access.IsKind(SyntaxKind.SimpleMemberAccessExpression),
        PostfixUnaryExpressionSyntax postfix => postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression),
        PrefixUnaryExpressionSyntax prefix => prefix.Kind() is SyntaxKind.UnaryPlusExpression or SyntaxKind.UnaryMinusExpression
            or SyntaxKind.LogicalNotExpression or SyntaxKind.BitwiseNotExpression,
        BinaryExpressionSyntax => true,
        IdentifierNameSyntax or GenericNameSyntax or QualifiedNameSyntax or AliasQualifiedNameSyntax or PredefinedTypeSyntax
            or NullableTypeSyntax or ArrayTypeSyntax or ArrayRankSpecifierSyntax or OmittedArraySizeExpressionSyntax
            or TypeArgumentListSyntax => true,
        InvocationExpressionSyntax or ArgumentListSyntax or BracketedArgumentListSyntax or ElementAccessExpressionSyntax => true,
        LiteralExpressionSyntax or DefaultExpressionSyntax or TypeOfExpressionSyntax => true,
        ParenthesizedExpressionSyntax or CastExpressionSyntax or ConditionalExpressionSyntax => true,
        ParameterSyntax or ParameterListSyntax => true,
        ObjectCreationExpressionSyntax or ArrayCreationExpressionSyntax or ImplicitArrayCreationExpressionSyntax => true,
        InterpolatedStringExpressionSyntax or InterpolationSyntax or InterpolatedStringTextSyntax
            or InterpolationAlignmentClauseSyntax or InterpolationFormatClauseSyntax => true,
        _ => false,
    };

    private sealed class Rewriter : CSharpSyntaxRewriter
    {
        private readonly SemanticModel _model;
        private readonly IParameterSymbol _parameter;
        private readonly string _parameterName;
        private readonly LambdaExpressionSyntax _lambda;
        private readonly CancellationToken _cancellationToken;

        public Rewriter(SemanticModel model, IParameterSymbol parameter, string parameterName, LambdaExpressionSyntax lambda,
            CancellationToken cancellationToken)
        {
            _model = model;
            _parameter = parameter;
            _parameterName = parameterName;
            _lambda = lambda;
            _cancellationToken = cancellationToken;
        }

        public string? Failure { get; private set; }

        public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node) =>
            IsMemberName(node) ? node : Resolve(node) ?? node;

        public override SyntaxNode? VisitGenericName(GenericNameSyntax node) =>
            IsMemberName(node) ? base.VisitGenericName(node) : Resolve(node) ?? base.VisitGenericName(node);

        public override SyntaxNode? VisitQualifiedName(QualifiedNameSyntax node) =>
            Symbol(node) is INamespaceOrTypeSymbol symbol ? Qualify(symbol, node) : base.VisitQualifiedName(node);

        public override SyntaxNode? VisitInvocationExpression(InvocationExpressionSyntax node)
        {
            // receiver.Extension(args) -> global::Declaring.Type.Extension(receiver, args)
            if (Symbol(node) is IMethodSymbol { ReducedFrom: { } extension } && node.Expression is MemberAccessExpressionSyntax access)
            {
                if (!IsAccessible(extension))
                {
                    Failure ??= $"the MapFrom lambda calls '{extension.Name}', which generated code can't reach";
                    return node;
                }

                var receiver = (ExpressionSyntax)Visit(access.Expression);
                var arguments = (ArgumentListSyntax)Visit(node.ArgumentList);
                var method = (SimpleNameSyntax)Visit(access.Name);

                return InvocationExpression(
                    MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                        ParseExpression(extension.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)),
                        method),
                    arguments.WithArguments(arguments.Arguments.Insert(0, Argument(receiver))));
            }

            return base.VisitInvocationExpression(node);
        }

        /// <summary>Replacement for a name that isn't the right-hand side of a member access, or null to keep it.</summary>
        private SyntaxNode? Resolve(SimpleNameSyntax node)
        {
            switch (Symbol(node))
            {
                case IParameterSymbol parameter when SymbolEqualityComparer.Default.Equals(parameter, _parameter):
                    return IdentifierName(_parameterName).WithTriviaFrom(node);

                case IParameterSymbol parameter when parameter.DeclaringSyntaxReferences.Any(r => _lambda.Span.Contains(r.Span)):
                    return null; // a nested lambda's own parameter

                case INamespaceOrTypeSymbol symbol:
                    return Qualify(symbol, node);

                case { IsStatic: true } member and (IFieldSymbol or IPropertySymbol or IMethodSymbol) when IsAccessible(member):
                    var containing = member.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    return MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, ParseExpression(containing), node.WithoutTrivia());

                default:
                    Failure ??= $"the MapFrom lambda refers to '{node.Identifier.Text}', which isn't available outside the profile";
                    return null;
            }
        }

        private SyntaxNode Qualify(INamespaceOrTypeSymbol symbol, SyntaxNode node)
        {
            if (symbol is ITypeSymbol type && !IsAccessible(type))
                Failure ??= $"the MapFrom lambda uses '{type.Name}', which generated code can't reach";

            var name = symbol is INamespaceSymbol { IsGlobalNamespace: false } ns
                ? "global::" + ns.ToDisplayString()
                : symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

            return ParseTypeName(name).WithTriviaFrom(node);
        }

        private static bool IsMemberName(SyntaxNode node) => node.Parent switch
        {
            MemberAccessExpressionSyntax access => access.Name == node,
            QualifiedNameSyntax qualified => qualified.Right == node,
            AliasQualifiedNameSyntax alias => alias.Name == node,
            // Name = ... inside an object initializer
            AssignmentExpressionSyntax assignment => assignment.Left == node && assignment.Parent.IsKind(SyntaxKind.ObjectInitializerExpression),
            _ => false,
        };

        private ISymbol? Symbol(SyntaxNode node) => _model.GetSymbolInfo(node, _cancellationToken).Symbol;

        private bool IsAccessible(ISymbol symbol) => _model.Compilation.IsSymbolAccessibleWithin(symbol, _model.Compilation.Assembly);
    }
}
