namespace PutridParrot.Mapper;

/// <summary>Thrown when an object can't be mapped, for example because its graph is cyclic or a map is missing.</summary>
public sealed class MappingException : Exception
{
    public MappingException(string message, Type sourceType, Type destinationType)
        : base(message)
    {
        SourceType = sourceType;
        DestinationType = destinationType;
    }

    public Type SourceType { get; }
    public Type DestinationType { get; }
}
