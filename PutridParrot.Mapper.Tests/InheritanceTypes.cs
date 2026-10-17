namespace PutridParrot.Mapper.Tests;

public class BaseDomain
{
    public int Id { get; set; }
    public string? Name { get; set; }
}

public class DerivedDomain : BaseDomain
{
    public string? Description { get; set; }
    public DateTime CreatedDate { get; set; }
}

public class BaseDto
{
    public int Id { get; set; }
    public string? Name { get; set; }
}

public class DerivedDto : BaseDto
{
    public string? Description { get; set; }
    public DateTime CreatedDate { get; set; }
}
