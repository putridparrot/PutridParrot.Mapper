namespace PutridParrot.Mapper;

/// <summary>
/// Makes a method on a <c>[Mapper]</c> class supply a target member's value, computed from the whole source object.
/// It applies to every mapping in the class whose source fits the method's parameter and whose target has the
/// member, including nested objects. Attributes on a mapping method take priority for that mapping.
/// </summary>
/// <example>
/// <code>
/// [Mapper]
/// public static partial class OrderMaps
/// {
///     public static partial OrderDto ToDto(this Order order);
///
///     [MapTo(nameof(OrderDto.CustomerName))]
///     private static string CustomerName(Order order) => $"{order.Customer.FirstName} {order.Customer.LastName}";
/// }
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class MapToAttribute : Attribute
{
    /// <param name="target">The target member name.</param>
    public MapToAttribute(string target)
    {
        Target = target;
    }

    public string Target { get; }
}
