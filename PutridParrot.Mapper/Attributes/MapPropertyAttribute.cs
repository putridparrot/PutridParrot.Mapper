namespace PutridParrot.Mapper
{
    /// <summary>
    /// Maps a source member to a differently named target member.
    /// The compile-time equivalent of <c>ForMember(dest => dest.Target, src => src.Source)</c>.
    /// </summary>
    /// <example>
    /// <code>
    /// [MapProperty(nameof(Contract.ContractId), nameof(ContractDto.Id))]
    /// public partial ContractDto Map(Contract source);
    /// </code>
    /// </example>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
    public sealed class MapPropertyAttribute : Attribute
    {
        public MapPropertyAttribute(string source, string target)
        {
            Source = source;
            Target = target;
        }

        public string Source { get; }
        public string Target { get; }
    }
}
