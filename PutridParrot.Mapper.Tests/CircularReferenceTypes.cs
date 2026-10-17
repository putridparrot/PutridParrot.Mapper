namespace PutridParrot.Mapper.Tests;

public class NodeDomain
{
    public string? Name { get; set; }
    public NodeDomain? Parent { get; set; }
    public List<NodeDomain> Children { get; set; } = new();
}

public class NodeDto
{
    public string? Name { get; set; }
    public NodeDto? Parent { get; set; }
    public List<NodeDto> Children { get; set; } = new();
}
