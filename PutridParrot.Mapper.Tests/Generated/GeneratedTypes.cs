namespace PutridParrot.Mapper.Tests.Generated;

// Types only the source generator supports (the runtime mapper requires new())

public record PositionalPersonDto(string? Name, int Age);

public class DtoWithSets
{
    public string? Name { get; set; }
    public HashSet<string> Tags { get; set; } = new();
    public ISet<int> Numbers { get; set; } = new HashSet<int>();
}

public class DtoWithWidenedNumbers
{
    public string? Name { get; set; }
    public List<long> Numbers { get; set; } = new();
}

public enum StatusDto
{
    Cancelled,
    Completed,
    Active,
    Pending
}

public class DtoWithStatusDto
{
    public string? Name { get; set; }
    public StatusDto Status { get; set; }
}
