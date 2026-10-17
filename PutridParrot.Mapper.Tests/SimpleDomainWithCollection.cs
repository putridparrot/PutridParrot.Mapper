namespace PutridParrot.Mapper.Tests;

public class SimpleDomainWithCollection
{
    public string? Name { get; set; }
    public int Age { get; set; }
    public List<string> Hobbies { get; set; } = new();
}