namespace PutridParrot.Mapper.Tests;

public class DomainWithStrings
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? Email { get; set; }
}

public class DtoWithStrings
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? Email { get; set; }
}

public class DtoWithNonNullableStrings
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}
