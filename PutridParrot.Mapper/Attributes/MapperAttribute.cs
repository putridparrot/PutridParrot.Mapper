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
        /// <summary>
        /// When true, each top-level call tracks the objects it has already mapped, so an object
        /// referenced twice maps to one target instance and cyclic graphs (child -> parent) terminate.
        /// Costs a dictionary lookup per mapped object, so only enable it for graphs that need it.
        /// </summary>
        public bool PreserveReferences { get; set; }
    }
}
