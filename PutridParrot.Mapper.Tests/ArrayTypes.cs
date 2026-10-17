namespace PutridParrot.Mapper.Tests;

public class DomainWithArrays
{
    public string? Name { get; set; }
    public string[] Tags { get; set; } = Array.Empty<string>();
    public int[] Numbers { get; set; } = Array.Empty<int>();
}

public class DtoWithArrays
{
    public string? Name { get; set; }
    public string[] Tags { get; set; } = Array.Empty<string>();
    public int[] Numbers { get; set; } = Array.Empty<int>();
}

public class DtoWithLists
{
    public string? Name { get; set; }
    public List<string> Tags { get; set; } = new();
    public List<int> Numbers { get; set; } = new();
}
