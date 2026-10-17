namespace PutridParrot.Mapper
{
    /// <summary>
    /// Maps a source member to a differently named target member.
    /// The compile-time equivalent of <c>ForMember(dest => dest.Target, src => src.Source)</c>.
    /// </summary>
    /// <example>
    /// <code>
    /// [MapProperty(nameof(Contract.ContractId), nameof(ContractDto.Id))]
    /// [MapProperty("Address.City", nameof(ContractDto.City))]
    /// [MapProperty(nameof(Contract.Name), nameof(ContractDto.Name), Use = nameof(ToUpper))]
    /// public partial ContractDto Map(Contract source);
    ///
    /// private string ToUpper(string value) => value.ToUpperInvariant();
    /// </code>
    /// </example>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
    public sealed class MapPropertyAttribute : Attribute
    {
        /// <param name="source">A source member name, or a dotted path such as <c>"Address.City"</c>
        /// (null-safe: a null along the path maps as the target's default).</param>
        /// <param name="target">The target member name.</param>
        public MapPropertyAttribute(string source, string target)
        {
            Source = source;
            Target = target;
        }

        public string Source { get; }
        public string Target { get; }

        /// <summary>
        /// Name of a method on the mapper that converts the source member's value for this
        /// member only. It must take a single argument of the source member's type.
        /// </summary>
        public string? Use { get; set; }
    }
}
