namespace PutridParrot.Mapper.Tests;

public class DomainWithChild
{
    public string? Name { get; set; }
    public int Age { get; set; }
    public SimpleDomainWithCollection? Child { get; set; }
}