namespace PutridParrot.Mapper.Tests;

public class DtoWithChild
{
    public string? Name { get; set; }
    public int Age { get; set; }
    public SimpleDtoWithCollection? Child { get; set; }
}