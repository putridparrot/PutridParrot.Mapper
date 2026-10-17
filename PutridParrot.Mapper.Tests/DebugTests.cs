using MapperClass = PutridParrot.Mapper.Mapper;

namespace PutridParrot.Mapper.Tests;

[TestFixture]
public class DebugTests
{
    [Test]
    public void Debug_CollectionMapping()
    {
        var mapper = new MapperClass();
        var domain = new TeamDomain
        {
            TeamName = "Test",
            Members = new List<PersonDomain>
            {
                new() { Name = "Alice", Age = 30 }
            }
        };

        try
        {
            var dto = mapper.Map<TeamDomain, TeamDto>(domain);
            Console.WriteLine($"TeamName: {dto.TeamName}");
            Console.WriteLine($"Members Count: {dto.Members?.Count ?? -1}");
            if (dto.Members != null)
            {
                foreach (var member in dto.Members)
                {
                    Console.WriteLine($"  Member: {member.Name}, {member.Age}");
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Exception: {ex.Message}");
            Console.WriteLine($"Stack: {ex.StackTrace}");
        }
    }
}
