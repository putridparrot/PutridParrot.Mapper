using System.ComponentModel;
using System.Linq.Expressions;

namespace PutridParrot.Mapper
{
    /// <summary>
    /// Stands for "project with the configured map" inside generated projection expressions. Replaced by the
    /// nested map's projection when <c>ProjectTo</c> builds the final expression; never executed.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class ProjectionMarker
    {
        public static TDestination Map<TSource, TDestination>(TSource source) =>
            throw new InvalidOperationException("ProjectionMarker.Map is only meaningful inside a ProjectTo expression.");
    }

    /// <summary>
    /// Builds a map's final projection by inlining the projections of the nested maps it refers to.
    /// Uses only expression construction (no compilation), so it is Native AOT safe.
    /// </summary>
    internal sealed class ProjectionExpander : ExpressionVisitor
    {
        private readonly MapperConfiguration _configuration;
        private readonly Stack<(Type Source, Type Destination)> _expanding = new();

        private ProjectionExpander(MapperConfiguration configuration) => _configuration = configuration;

        public static Expression<Func<TSource, TDestination>> Expand<TSource, TDestination>(TypeMap typeMap, MapperConfiguration configuration)
        {
            var expander = new ProjectionExpander(configuration);
            expander._expanding.Push((typeof(TSource), typeof(TDestination)));
            return (Expression<Func<TSource, TDestination>>)expander.Visit(typeMap.GetGeneratedProjection());
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.DeclaringType != typeof(ProjectionMarker))
            {
                // A collection whose elements repeat a map being expanded (node.Children) can't be cut off
                // element by element, so that's an error
                if (node.Method.DeclaringType == typeof(Enumerable) && node.Method.Name == nameof(Enumerable.Select)
                    && node.Arguments[1] is LambdaExpression { Body: MethodCallExpression element }
                    && element.Method.DeclaringType == typeof(ProjectionMarker)
                    && _expanding.Contains(Key(element.Method)))
                {
                    var (source, destination) = Key(element.Method);
                    throw new MappingException(
                        $"ProjectTo can't project the recursive map from {source} to {destination} through a collection " +
                        "(a query projection can't recurse). Project to a DTO without the recursive collection.",
                        source, destination);
                }

                return base.VisitMethodCall(node);
            }

            var key = Key(node.Method);
            var argument = Visit(node.Arguments[0]);

            // A back-reference to a single object (order.Customer inside customer.Orders) is cut off: a query can't recurse
            if (_expanding.Contains(key))
                return Expression.Default(key.Destination);

            var typeMap = _configuration.FindTypeMap(key.Source, key.Destination)
                          ?? throw new MappingException(
                              $"Missing map from {key.Source} to {key.Destination}, needed by ProjectTo.",
                              key.Source, key.Destination);

            _expanding.Push(key);
            try
            {
                var projection = typeMap.GetGeneratedProjection();
                var body = Visit(new ParameterReplacer(projection.Parameters[0], argument).Visit(projection.Body));

                // x == null ? null : new Dto { ... }; query providers translate this to a null check
                var cannotBeNull = argument.Type.IsValueType && Nullable.GetUnderlyingType(argument.Type) is null;
                return cannotBeNull || key.Destination.IsValueType
                    ? body
                    : Expression.Condition(
                        Expression.Equal(argument, Expression.Constant(null, argument.Type)),
                        Expression.Constant(null, key.Destination),
                        body);
            }
            finally
            {
                _expanding.Pop();
            }
        }

        private static (Type Source, Type Destination) Key(System.Reflection.MethodInfo marker)
        {
            var types = marker.GetGenericArguments();
            return (types[0], types[1]);
        }

        private sealed class ParameterReplacer : ExpressionVisitor
        {
            private readonly ParameterExpression _parameter;
            private readonly Expression _replacement;

            public ParameterReplacer(ParameterExpression parameter, Expression replacement)
            {
                _parameter = parameter;
                _replacement = replacement;
            }

            protected override Expression VisitParameter(ParameterExpression node) =>
                node == _parameter ? _replacement : node;
        }
    }
}

namespace PutridParrot.Mapper.QueryableExtensions
{
    public static class Extensions
    {
        /// <summary>
        /// Projects a query to <typeparamref name="TDestination"/> using the configured maps, so the query provider
        /// (e.g. Entity Framework) selects only the columns the destination needs.
        /// </summary>
        public static IQueryable<TDestination> ProjectTo<TDestination>(this IQueryable source, IConfigurationProvider configuration) =>
            ((MapperConfiguration)configuration).Project<TDestination>(source);
    }
}
