namespace PutridParrot.Mapper.Tests;

public class DomainWithDifferentCollections
{
    public string? Name { get; set; }
    public IEnumerable<string> EnumerableItems { get; set; } = Enumerable.Empty<string>();
    public ICollection<int> CollectionItems { get; set; } = new List<int>();
    public IList<string> ListItems { get; set; } = new List<string>();
}

public class DtoWithDifferentCollections
{
    public string? Name { get; set; }
    public IEnumerable<string> EnumerableItems { get; set; } = Enumerable.Empty<string>();
    public ICollection<int> CollectionItems { get; set; } = new List<int>();
    public IList<string> ListItems { get; set; } = new List<string>();
}
