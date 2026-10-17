using System.Linq.Expressions;

namespace PutridParrot.Mapper
{
    public class MappingConfiguration<TSource, TDestination>
    {
        internal Dictionary<string, string> PropertyMappings { get; } = new();
        internal Dictionary<string, Delegate> CustomMappers { get; } = new();
        internal HashSet<string> IgnoredProperties { get; } = new();
        internal Action? Changed { get; set; }

        public MappingConfiguration<TSource, TDestination> ForMember<TProperty>(
            Expression<Func<TDestination, TProperty>> destinationMember,
            Expression<Func<TSource, TProperty>> sourceMember)
        {
            var destName = GetMemberName(destinationMember);
            var sourceName = GetMemberName(sourceMember);
            PropertyMappings[destName] = sourceName;
            Changed?.Invoke();
            return this;
        }

        public MappingConfiguration<TSource, TDestination> ForMemberWithTransform<TDestProperty>(
            Expression<Func<TDestination, TDestProperty>> destinationMember,
            Func<TSource, TDestProperty> transformFunc)
        {
            var destName = GetMemberName(destinationMember);
            CustomMappers[destName] = transformFunc;
            Changed?.Invoke();
            return this;
        }

        public MappingConfiguration<TSource, TDestination> Ignore<TProperty>(
            Expression<Func<TDestination, TProperty>> destinationMember)
        {
            var destName = GetMemberName(destinationMember);
            IgnoredProperties.Add(destName);
            Changed?.Invoke();
            return this;
        }

        private static string GetMemberName<T, TProp>(Expression<Func<T, TProp>> expression)
        {
            if (expression.Body is MemberExpression memberExpression)
            {
                return memberExpression.Member.Name;
            }
            throw new ArgumentException("Expression must be a member expression");
        }
    }
}


