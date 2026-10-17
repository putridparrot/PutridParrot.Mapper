namespace PutridParrot.Mapper
{
    /// <summary>
    /// Marks a partial class as a mapper. Every partial method in the class with a single
    /// parameter and a non-void return type has its implementation generated at compile time.
    /// </summary>
    /// <example>
    /// <code>
    /// [Mapper]
    /// public partial class OrderMapper
    /// {
    ///     public partial OrderDto Map(Order source);
    /// }
    /// </code>
    /// </example>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class MapperAttribute : Attribute
    {
    }
}
