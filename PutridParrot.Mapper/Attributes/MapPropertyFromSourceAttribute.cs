namespace PutridParrot.Mapper
{
    /// <summary>
    /// Computes a target member from the whole source object.
    /// The compile-time equivalent of <c>ForMemberWithTransform(dest => dest.Target, src => ...)</c>.
    /// </summary>
    /// <example>
    /// <code>
    /// [MapPropertyFromSource(nameof(PersonDto.FullName), Use = nameof(GetFullName))]
    /// public partial PersonDto Map(Person source);
    ///
    /// private string GetFullName(Person person) => $"{person.First} {person.Last}";
    /// </code>
    /// </example>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
    public sealed class MapPropertyFromSourceAttribute : Attribute
    {
        public MapPropertyFromSourceAttribute(string target)
        {
            Target = target;
        }

        public string Target { get; }

        /// <summary>
        /// Name of a method on the mapper taking the source object and returning the member's value.
        /// </summary>
        public string? Use { get; set; }
    }
}
