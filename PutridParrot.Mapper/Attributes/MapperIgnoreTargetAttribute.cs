namespace PutridParrot.Mapper
{
    /// <summary>
    /// Excludes a target member from mapping, leaving it at its default/initialised value.
    /// The compile-time equivalent of <c>Ignore(dest => dest.Target)</c>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
    public sealed class MapperIgnoreTargetAttribute : Attribute
    {
        public MapperIgnoreTargetAttribute(string target)
        {
            Target = target;
        }

        public string Target { get; }
    }
}
