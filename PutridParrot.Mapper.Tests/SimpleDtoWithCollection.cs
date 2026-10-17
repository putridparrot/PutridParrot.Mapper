namespace PutridParrot.Mapper.Tests;

public class SimpleDtoWithCollection
{
    public string? Name { get; set; }
    public int Age { get; set; }
    public List<string> Hobbies { get; set; } = new();
}