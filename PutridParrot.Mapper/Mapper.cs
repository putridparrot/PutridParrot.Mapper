using System.Linq.Expressions;
using System.Reflection;

namespace PutridParrot.Mapper
{
    public class Mapper
    {
        private readonly Dictionary<(Type, Type), Delegate> _compiledMappers = new();
        private readonly Dictionary<(Type, Type), object> _configurations = new();
        private readonly object _lock = new();

        public TDestination Map<TSource, TDestination>(TSource source)
            where TDestination : new()
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            var key = (typeof(TSource), typeof(TDestination));
            
            if (!_compiledMappers.TryGetValue(key, out var mapper))
            {
                lock (_lock)
                {
                    if (!_compiledMappers.TryGetValue(key, out mapper))
                    {
                        mapper = CreateMapper<TSource, TDestination>();
                        _compiledMappers[key] = mapper;
                    }
                }
            }

            return ((Func<TSource, TDestination>)mapper)(source);
        }

        public MappingConfiguration<TSource, TDestination> CreateMap<TSource, TDestination>()
        {
            var key = (typeof(TSource), typeof(TDestination));
            lock (_lock)
            {
                if (!_configurations.TryGetValue(key, out var config))
                {
                    config = new MappingConfiguration<TSource, TDestination>();
                    _configurations[key] = config;
                }
                return (MappingConfiguration<TSource, TDestination>)config;
            }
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
                    var customMapperTyped = (Func<TSource, object>)(object)customMapper;
                    var customMapCall = Expression.Call(
                        Expression.Constant(customMapperTyped.Target),
                        customMapperTyped.Method,
                        sourceParam);

                    var convertedValue = destProp.PropertyType.IsValueType && Nullable.GetUnderlyingType(destProp.PropertyType) == null
                        ? Expression.Convert(customMapCall, destProp.PropertyType)
                        : Expression.TypeAs(customMapCall, destProp.PropertyType);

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


