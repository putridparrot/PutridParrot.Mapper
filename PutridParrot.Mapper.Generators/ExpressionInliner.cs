using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace PutridParrot.Mapper.Generators;

/// <summary>
/// Turns the body of a user's <c>MapFrom(s => ...)</c> lambda or [Mapper] method into text that is valid inside a generated expression tree:
/// type and static member names fully qualified, extension methods called statically, the parameter replaced, and <c>a?.B</c> as a conditional.
/// Fails (with a reason) for anything an expression tree can't contain or that depends on the profile's scope.
/// </summary>
internal static class ExpressionInliner
{
    public static string? TryInlineLambda(SemanticModel model, ExpressionSyntax argument, string replacement,
        CancellationToken cancellationToken, out string? failure)
    {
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

        return TryInline(new Rewriter(model, parameter, replacement, lambda, model.Compilation.Assembly, "the MapFrom lambda",
            "isn't available outside the profile", cancellationToken), body, out failure);
    }

    /// <summary>Inlines a call to a single-argument method whose body is one expression.</summary>
    /// <param name="within">The type the generated code is in, so its private static members can be used.</param>
    public static string? TryInlineMethod(Compilation compilation, IMethodSymbol method, string replacement, INamedTypeSymbol within,
        CancellationToken cancellationToken, out string? failure)
    {
        var declaration = method.DeclaringSyntaxReferences.Select(r => r.GetSyntax(cancellationToken)).OfType<MethodDeclarationSyntax>().FirstOrDefault();
        var body = declaration?.ExpressionBody?.Expression
                   ?? (declaration?.Body is { Statements: { Count: 1 } statements } && statements[0] is ReturnStatementSyntax returned ? returned.Expression : null);

        if (declaration is null || body is null)
        {
            failure = $"'{method.Name}' isn't a single expression";
            return null;
        }

        return TryInline(new Rewriter(compilation.GetSemanticModel(declaration.SyntaxTree), method.Parameters[0], replacement, declaration, within,
            $"'{method.Name}'", "isn't static or part of its argument", cancellationToken), body, out failure);
    }

    private static string? TryInline(Rewriter rewriter, ExpressionSyntax body, out string? failure)
    {
        var unsupported = body.DescendantNodesAndSelf().FirstOrDefault(n => !IsAllowed(n));
        if (unsupported is not null)
        {
            failure = $"{rewriter.Subject} uses '{unsupported}', which an expression tree can't contain";
            return null;
        }

        var rewritten = (ExpressionSyntax)rewriter.Visit(body);
        failure = rewriter.Failure;
        return failure is null ? $"({rewritten.NormalizeWhitespace().ToFullString()})" : null;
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
        ConditionalAccessExpressionSyntax or MemberBindingExpressionSyntax => true,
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
        private readonly string _replacement;
        private readonly SyntaxNode _container;
        private readonly ISymbol _within;
        private readonly string _unavailable;
        private readonly CancellationToken _cancellationToken;

        /// <summary>Inside <c>x?.…</c>, the rewritten <c>x</c> that a leading <c>.Member</c> binds to.</summary>
        private ExpressionSyntax? _conditionalReceiver;

        /// <param name="replacement">The expression to use in place of the parameter.</param>
        /// <param name="container">The lambda or method being inlined.</param>
        /// <param name="within">Where the generated code lives, for accessibility checks.</param>
        /// <param name="subject">What's being inlined, for failure messages.</param>
        /// <param name="unavailable">Why other names can't be used, for failure messages.</param>
        public Rewriter(SemanticModel model, IParameterSymbol parameter, string replacement, SyntaxNode container, ISymbol within,
            string subject, string unavailable, CancellationToken cancellationToken)
        {
            _model = model;
            _parameter = parameter;
            _replacement = replacement;
            _container = container;
            _within = within;
            Subject = subject;
            _unavailable = unavailable;
            _cancellationToken = cancellationToken;
        }

        public string Subject { get; }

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
            var name = (node.Expression as MemberAccessExpressionSyntax)?.Name ?? (node.Expression as MemberBindingExpressionSyntax)?.Name;
            if (Symbol(node) is IMethodSymbol { ReducedFrom: { } extension } && name is not null)
            {
                if (!IsAccessible(extension))
                {
                    Failure ??= $"{Subject} calls '{extension.Name}', which generated code can't reach";
                    return node;
                }

                var receiver = node.Expression is MemberAccessExpressionSyntax access
                    ? (ExpressionSyntax)Visit(access.Expression)
                    : _conditionalReceiver!;
                var arguments = (ArgumentListSyntax)Visit(node.ArgumentList);
                var method = (SimpleNameSyntax)Visit(name);

                return InvocationExpression(
                    MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                        ParseExpression(extension.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)),
                        method),
                    arguments.WithArguments(arguments.Arguments.Insert(0, Argument(receiver))));
            }

            return base.VisitInvocationExpression(node);
        }

        /// <summary>Expression trees can't contain <c>x?.Y</c>, so it becomes <c>(x == null ? default(T) : (T)(x.Y))</c>.</summary>
        public override SyntaxNode? VisitConditionalAccessExpression(ConditionalAccessExpressionSyntax node)
        {
            if (_model.GetTypeInfo(node, _cancellationToken).Type is not { TypeKind: not TypeKind.Error, SpecialType: not SpecialType.System_Void } type)
            {
                Failure ??= $"{Subject} uses '{node}', which an expression tree can't contain";
                return node;
            }

            var receiver = ParenthesizedExpression((ExpressionSyntax)Visit(node.Expression));
            var isNullable = _model.GetTypeInfo(node.Expression, _cancellationToken).Type?.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

            var outer = _conditionalReceiver;
            _conditionalReceiver = isNullable
                ? MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, receiver, IdentifierName("Value"))
                : receiver;
            var value = (ExpressionSyntax)Visit(node.WhenNotNull);
            _conditionalReceiver = outer;

            var typeName = ParseTypeName(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
            return ParenthesizedExpression(ConditionalExpression(
                BinaryExpression(SyntaxKind.EqualsExpression, receiver, LiteralExpression(SyntaxKind.NullLiteralExpression)),
                DefaultExpression(typeName),
                CastExpression(typeName, ParenthesizedExpression(value))));
        }

        public override SyntaxNode? VisitMemberBindingExpression(MemberBindingExpressionSyntax node) =>
            MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, _conditionalReceiver!, (SimpleNameSyntax)Visit(node.Name));

        /// <summary>Replacement for a name that isn't the right-hand side of a member access, or null to keep it.</summary>
        private SyntaxNode? Resolve(SimpleNameSyntax node)
        {
            switch (Symbol(node))
            {
                case IParameterSymbol parameter when SymbolEqualityComparer.Default.Equals(parameter, _parameter):
                    return ParseExpression(_replacement).WithTriviaFrom(node);

                case IParameterSymbol parameter when parameter.DeclaringSyntaxReferences.Any(r => _container.Span.Contains(r.Span)):
                    return null; // a nested lambda's own parameter

                case INamespaceOrTypeSymbol symbol:
                    return Qualify(symbol, node);

                case { IsStatic: true } member and (IFieldSymbol or IPropertySymbol or IMethodSymbol) when IsAccessible(member):
                    var containing = member.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                    return MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, ParseExpression(containing), node.WithoutTrivia());

                default:
                    Failure ??= $"{Subject} refers to '{node.Identifier.Text}', which {_unavailable}";
                    return null;
            }
        }

        private SyntaxNode Qualify(INamespaceOrTypeSymbol symbol, SyntaxNode node)
        {
            if (symbol is ITypeSymbol type && !IsAccessible(type))
                Failure ??= $"{Subject} uses '{type.Name}', which generated code can't reach";

            var name = symbol is INamespaceSymbol { IsGlobalNamespace: false } ns
                ? "global::" + ns.ToDisplayString()
                : symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

            return ParseTypeName(name).WithTriviaFrom(node);
        }

        private static bool IsMemberName(SyntaxNode node) => node.Parent switch
        {
            MemberAccessExpressionSyntax access => access.Name == node,
            MemberBindingExpressionSyntax => true,
            QualifiedNameSyntax qualified => qualified.Right == node,
            AliasQualifiedNameSyntax alias => alias.Name == node,
            // Name = ... inside an object initializer
            AssignmentExpressionSyntax assignment => assignment.Left == node && assignment.Parent.IsKind(SyntaxKind.ObjectInitializerExpression),
            _ => false,
        };

        private ISymbol? Symbol(SyntaxNode node) => _model.GetSymbolInfo(node, _cancellationToken).Symbol;

        private bool IsAccessible(ISymbol symbol) => _model.Compilation.IsSymbolAccessibleWithin(symbol, _within);
    }
}
