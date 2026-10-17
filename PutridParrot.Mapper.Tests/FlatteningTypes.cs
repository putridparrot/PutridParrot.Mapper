namespace PutridParrot.Mapper.Tests;

public class Address
{
    public string? Street { get; set; }
    public string? City { get; set; }
    public string? ZipCode { get; set; }
}

public class PersonWithAddress
{
    public string? Name { get; set; }
    public Address? Address { get; set; }
}

public class FlattenedPersonDto
{
    public string? Name { get; set; }
    public string? AddressStreet { get; set; }
    public string? AddressCity { get; set; }
    public string? AddressZipCode { get; set; }
}
