namespace PutridParrot.Mapper.Tests;

public class PersonDomain
{
    public string? Name { get; set; }
    public int Age { get; set; }
}

public class PersonDto
{
    public string? Name { get; set; }
    public int Age { get; set; }
}

public class TeamDomain
{
    public string? TeamName { get; set; }
    public List<PersonDomain> Members { get; set; } = new();
}

public class TeamDto
{
    public string? TeamName { get; set; }
    public List<PersonDto> Members { get; set; } = new();
}
