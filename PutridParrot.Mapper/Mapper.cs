using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace PutridParrot.Mapper
{
    [Obsolete("Mapper resolves mappings at runtime using reflection. Declare a [Mapper] partial class instead; " +
              "its mappings are generated at compile time. See README.md.")]
    public class Mapper
    {
        private readonly ConcurrentDictionary<(Type, Type), Delegate> _compiledMappers = new();
        private readonly ConcurrentDictionary<(Type, Type), object> _configurations = new();

        public TDestination Map<TSource, TDestination>(TSource source)
            where TDestination : new()
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            var key = (typeof(TSource), typeof(TDestination));
            var mapper = _compiledMappers.GetOrAdd(key, _ => CreateMapper<TSource, TDestination>());

            return ((Func<TSource, TDestination>)mapper)(source);
        }

        public MappingConfiguration<TSource, TDestination> CreateMap<TSource, TDestination>()
        {
            var key = (typeof(TSource), typeof(TDestination));
            var config = (MappingConfiguration<TSource, TDestination>)_configurations.GetOrAdd(key, k =>
                new MappingConfiguration<TSource, TDestination>
                {
                    // Recompile on the next Map, so configuration added after a mapping has run still applies
                    Changed = () => _compiledMappers.TryRemove(k, out _)
                });

            _compiledMappers.TryRemove(key, out _);
            return config;
        }

        private MappingConfiguration<TSource, TDestination>? GetConfiguration<TSource, TDestination>()
        {
            var key = (typeof(TSource), typeof(TDestination));
            return _configurations.TryGetValue(key, out var config) 
                ? (MappingConfiguration<TSource, TDestination>)config 
                : null;
        }

        private Func<TSource, TDestination> CreateMapper<TSource, TDestination>()
            where TDestination : new()
        {
            try
            {
                return GenerateMapper<TSource, TDestination>();
            }
            catch
            {
                return ReflectionMapper<TSource, TDestination>;
            }
        }

        private Func<TSource, TDestination> GenerateMapper<TSource, TDestination>()
            where TDestination : new()
        {
            var sourceParam = Expression.Parameter(typeof(TSource), "source");
            var destinationVar = Expression.Variable(typeof(TDestination), "destination");

            var sourceProperties = typeof(TSource).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
                .ToDictionary(p => p.Name);

            var destinationProperties = typeof(TDestination).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanWrite && p.GetIndexParameters().Length == 0);

            var configuration = GetConfiguration<TSource, TDestination>();

            var assignments = new List<Expression>
            {
                Expression.Assign(destinationVar, Expression.New(typeof(TDestination)))
            };

            foreach (var destProp in destinationProperties)
            {
                // Check if this property should be ignored
                if (configuration?.IgnoredProperties.Contains(destProp.Name) == true)
                {
                    continue;
                }

                // Check if there's a custom mapper for this property
                if (configuration?.CustomMappers.TryGetValue(destProp.Name, out var customMapper) == true)
                {
                    // Invoke the delegate as its own type; casting it to Func<TSource, object> fails for
                    // value-type results, which used to drop the whole map to ReflectionMapper
                    var customMapCall = Expression.Invoke(
                        Expression.Constant(customMapper, customMapper.GetType()),
                        sourceParam);

                    var convertedValue = customMapCall.Type == destProp.PropertyType
                        ? (Expression)customMapCall
                        : Expression.Convert(customMapCall, destProp.PropertyType);

                    assignments.Add(Expression.Assign(
                        Expression.Property(destinationVar, destProp),
                        convertedValue));
                    continue;
                }

                // Check if there's a custom property mapping
                var sourcePropName = destProp.Name;
                if (configuration?.PropertyMappings.TryGetValue(destProp.Name, out var mappedSourceName) == true)
                {
                    sourcePropName = mappedSourceName;
                }

                if (sourceProperties.TryGetValue(sourcePropName, out var sourceProp))
                {
                    var sourceValue = Expression.Property(sourceParam, sourceProp);
                    
                    if (sourceProp.PropertyType == destProp.PropertyType)
                    {
                        if (IsSimpleType(sourceProp.PropertyType) || IsDictionary(sourceProp.PropertyType))
                        {
                            assignments.Add(Expression.Assign(
                                Expression.Property(destinationVar, destProp),
                                sourceValue));
                        }
                        else if (IsCollection(sourceProp.PropertyType))
                        {
                            // For collections of complex objects, use MapCollectionNested
                            if (IsCollectionOfComplexObjects(sourceProp.PropertyType))
                            {
                                var sourceElementType = GetCollectionElementType(sourceProp.PropertyType)!;
                                var destElementType = GetCollectionElementType(destProp.PropertyType)!;
                                
                                var mapCollectionMethod = GetType().GetMethod(nameof(MapCollectionNested), BindingFlags.NonPublic | BindingFlags.Instance)!
                                    .MakeGenericMethod(sourceElementType, destElementType);
                                
                                var mapCollectionCall = Expression.Call(
                                    Expression.Constant(this),
                                    mapCollectionMethod,
                                    sourceValue);

                                assignments.Add(Expression.Assign(
                                    Expression.Property(destinationVar, destProp),
                                    Expression.Convert(mapCollectionCall, destProp.PropertyType)));
                            }
                            else
                            {
                                assignments.Add(Expression.Assign(
                                    Expression.Property(destinationVar, destProp),
                                    sourceValue));
                            }
                        }
                        else
                        {
                            var mapMethod = GetType().GetMethod(nameof(MapNested), BindingFlags.NonPublic | BindingFlags.Instance)!
                                .MakeGenericMethod(sourceProp.PropertyType, destProp.PropertyType);
                            
                            var mapCall = Expression.Call(
                                Expression.Constant(this),
                                mapMethod,
                                sourceValue);

                            assignments.Add(Expression.Assign(
                                Expression.Property(destinationVar, destProp),
                                mapCall));
                        }
                    }
                    else if (IsCollection(sourceProp.PropertyType) && IsCollection(destProp.PropertyType))
                    {
                        // Handle collections with different element types
                        var sourceElementType = GetCollectionElementType(sourceProp.PropertyType);
                        var destElementType = GetCollectionElementType(destProp.PropertyType);
                        
                        if (sourceElementType != null && destElementType != null)
                        {
                            var mapCollectionMethod = GetType().GetMethod(nameof(MapCollectionNested), BindingFlags.NonPublic | BindingFlags.Instance)!
                                .MakeGenericMethod(sourceElementType, destElementType);
                            
                            var mapCollectionCall = Expression.Call(
                                Expression.Constant(this),
                                mapCollectionMethod,
                                sourceValue);

                            assignments.Add(Expression.Assign(
                                Expression.Property(destinationVar, destProp),
                                Expression.Convert(mapCollectionCall, destProp.PropertyType)));
                        }
                    }
                    else if (!IsSimpleType(sourceProp.PropertyType) && !IsCollection(sourceProp.PropertyType) &&
                             !IsSimpleType(destProp.PropertyType) && !IsCollection(destProp.PropertyType))
                    {
                        var mapMethod = GetType().GetMethod(nameof(MapNested), BindingFlags.NonPublic | BindingFlags.Instance)!
                            .MakeGenericMethod(sourceProp.PropertyType, destProp.PropertyType);
                        
                        var mapCall = Expression.Call(
                            Expression.Constant(this),
                            mapMethod,
                            sourceValue);

                        assignments.Add(Expression.Assign(
                            Expression.Property(destinationVar, destProp),
                            mapCall));
                    }
                }
            }

            assignments.Add(destinationVar);

            var block = Expression.Block(
                new[] { destinationVar },
                assignments);

            return Expression.Lambda<Func<TSource, TDestination>>(block, sourceParam).Compile();
        }

        private TDestination? MapNested<TSource, TDestination>(TSource? source)
            where TDestination : new()
        {
            if (source == null)
                return default;

            return Map<TSource, TDestination>(source);
        }

        private List<TDest>? MapCollectionNested<TSource, TDest>(IEnumerable<TSource>? sourceCollection)
            where TDest : new()
        {
            if (sourceCollection == null)
                return null;

            var result = new List<TDest>();
            foreach (var item in sourceCollection)
            {
                if (item != null)
                {
                    result.Add(Map<TSource, TDest>(item));
                }
            }
            return result;
        }

        private TDestination ReflectionMapper<TSource, TDestination>(TSource source)
            where TDestination : new()
        {
            var destination = new TDestination();

            var sourceProperties = typeof(TSource).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
                .ToDictionary(p => p.Name);

            var destinationProperties = typeof(TDestination).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanWrite && p.GetIndexParameters().Length == 0);

            var configuration = GetConfiguration<TSource, TDestination>();

            foreach (var destProp in destinationProperties)
            {
                // Check if this property should be ignored
                if (configuration?.IgnoredProperties.Contains(destProp.Name) == true)
                {
                    continue;
                }

                // Check if there's a custom mapper for this property
                if (configuration?.CustomMappers.TryGetValue(destProp.Name, out var customMapper) == true)
                {
                    var customMapperTyped = customMapper as Delegate;
                    var value = customMapperTyped?.DynamicInvoke(source);
                    destProp.SetValue(destination, value);
                    continue;
                }

                // Check if there's a custom property mapping
                var sourcePropName = destProp.Name;
                if (configuration?.PropertyMappings.TryGetValue(destProp.Name, out var mappedSourceName) == true)
                {
                    sourcePropName = mappedSourceName;
                }

                if (sourceProperties.TryGetValue(sourcePropName, out var sourceProp))
                {
                    var value = sourceProp.GetValue(source);
                    
                    if (sourceProp.PropertyType == destProp.PropertyType)
                    {
                        if (IsSimpleType(sourceProp.PropertyType) || IsDictionary(sourceProp.PropertyType))
                        {
                            destProp.SetValue(destination, value);
                        }
                        else if (IsCollection(sourceProp.PropertyType))
                        {
                            if (value != null && IsCollectionOfComplexObjects(sourceProp.PropertyType))
                            {
                                var sourceElementType = GetCollectionElementType(sourceProp.PropertyType)!;
                                var destElementType = GetCollectionElementType(destProp.PropertyType)!;
                                
                                var mappedCollection = MapCollection(value, sourceElementType, destElementType);
                                destProp.SetValue(destination, mappedCollection);
                            }
                            else
                            {
                                destProp.SetValue(destination, value);
                            }
                        }
                        else if (value != null)
                        {
                            var nestedMapMethod = GetType().GetMethod(nameof(Map))!
                                .MakeGenericMethod(sourceProp.PropertyType, destProp.PropertyType);
                            var mappedValue = nestedMapMethod.Invoke(this, new[] { value });
                            destProp.SetValue(destination, mappedValue);
                        }
                    }
                    else if (IsCollection(sourceProp.PropertyType) && IsCollection(destProp.PropertyType) && value != null)
                    {
                        // Handle collections with different element types
                        var sourceElementType = GetCollectionElementType(sourceProp.PropertyType);
                        var destElementType = GetCollectionElementType(destProp.PropertyType);
                        
                        if (sourceElementType != null && destElementType != null)
                        {
                            var mappedCollection = MapCollection(value, sourceElementType, destElementType);
                            destProp.SetValue(destination, mappedCollection);
                        }
                    }
                    else if (!IsSimpleType(sourceProp.PropertyType) && !IsCollection(sourceProp.PropertyType) &&
                             !IsSimpleType(destProp.PropertyType) && !IsCollection(destProp.PropertyType) &&
                             value != null)
                    {
                        var nestedMapMethod = GetType().GetMethod(nameof(Map))!
                            .MakeGenericMethod(sourceProp.PropertyType, destProp.PropertyType);
                        var mappedValue = nestedMapMethod.Invoke(this, new[] { value });
                        destProp.SetValue(destination, mappedValue);
                    }
                }
            }

            return destination;
        }

        private static bool IsSimpleType(Type type)
        {
            return type.IsPrimitive || 
                   type.IsEnum || 
                   type == typeof(string) || 
                   type == typeof(decimal) || 
                   type == typeof(DateTime) || 
                   type == typeof(DateTimeOffset) || 
                   type == typeof(TimeSpan) || 
                   type == typeof(Guid) ||
                   (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Nullable<>) && IsSimpleType(Nullable.GetUnderlyingType(type)!));
        }

        private static bool IsCollection(Type type)
        {
            return type != typeof(string) && 
                   !IsDictionary(type) &&
                   (type.GetInterface(nameof(System.Collections.IEnumerable)) != null);
        }

        private static bool IsDictionary(Type type)
        {
            return type.IsGenericType && 
                   type.GetGenericTypeDefinition() == typeof(Dictionary<,>);
        }

        private static Type? GetCollectionElementType(Type type)
        {
            if (type.IsArray)
            {
                return type.GetElementType();
            }

            if (type.IsGenericType)
            {
                var genericArgs = type.GetGenericArguments();
                if (genericArgs.Length == 1)
                {
                    return genericArgs[0];
                }
            }

            return null;
        }

        private bool IsCollectionOfComplexObjects(Type type)
        {
            if (!IsCollection(type))
                return false;

            var elementType = GetCollectionElementType(type);
            return elementType != null && !IsSimpleType(elementType);
        }

        private object? MapCollection(object sourceCollection, Type sourceElementType, Type destElementType)
        {
            var sourceEnumerable = (System.Collections.IEnumerable)sourceCollection;
            var destListType = typeof(List<>).MakeGenericType(destElementType);
            var destList = Activator.CreateInstance(destListType);
            var addMethod = destListType.GetMethod("Add")!;

            var mapMethod = GetType().GetMethod(nameof(Map))!.MakeGenericMethod(sourceElementType, destElementType);

            foreach (var item in sourceEnumerable)
            {
                if (item != null)
                {
                    var mappedItem = mapMethod.Invoke(this, new[] { item });
                    addMethod.Invoke(destList, new[] { mappedItem });
                }
            }

            return destList;
        }
    }
}


