namespace PutridParrot.Mapper.Tests;

public record PersonRecord
{
    public string? Name { get; set; }
    public int Age { get; set; }
}

public record PersonRecordDto
{
    public string? Name { get; set; }
    public int Age { get; set; }
}

public class DomainWithInitProperties
{
    public string? Name { get; init; }
    public int Age { get; init; }
}

public class DtoWithInitProperties
{
    public string? Name { get; init; }
    public int Age { get; init; }
}

