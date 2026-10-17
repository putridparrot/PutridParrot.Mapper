namespace PutridParrot.Mapper.Tests;

public class DomainWithDictionary
{
    public string? Name { get; set; }
    public Dictionary<string, string> Metadata { get; set; } = new();
    public Dictionary<int, string> Codes { get; set; } = new();
}

public class DtoWithDictionary
{
    public string? Name { get; set; }
    public Dictionary<string, string> Metadata { get; set; } = new();
    public Dictionary<int, string> Codes { get; set; } = new();
}
