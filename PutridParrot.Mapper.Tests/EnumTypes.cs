namespace PutridParrot.Mapper.Tests;

public enum Status
{
    Pending = 0,
    Active = 1,
    Completed = 2,
    Cancelled = 3
}

public enum Priority
{
    Low = 0,
    Medium = 1,
    High = 2
}

public class DomainWithEnum
{
    public string? Name { get; set; }
    public Status Status { get; set; }
    public Priority? OptionalPriority { get; set; }
}

public class DtoWithEnum
{
    public string? Name { get; set; }
    public Status Status { get; set; }
    public Priority? OptionalPriority { get; set; }
}

public class DtoWithEnumAsString
{
    public string? Name { get; set; }
    public string? Status { get; set; }
}

public class DtoWithEnumAsInt
{
    public string? Name { get; set; }
    public int Status { get; set; }
}
