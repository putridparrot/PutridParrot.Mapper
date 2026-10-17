using MapperClass = PutridParrot.Mapper.Mapper;

namespace PutridParrot.Mapper.Tests;

/// <summary>
/// Regression tests for fixes to the (obsolete) runtime Mapper.
/// </summary>
[TestFixture]
public class RuntimeMapperFixTests
{
    [Test]
    public void CreateMap_AfterFirstMap_ShouldApplyToLaterMaps()
    {
        var mapper = new MapperClass();
        var domain = new DomainWithContractId { ContractId = 7, ContractName = "Name" };

        var before = mapper.Map<DomainWithContractId, DtoWithId>(domain);
        mapper.CreateMap<DomainWithContractId, DtoWithId>()
            .ForMember(dest => dest.Id, src => src.ContractId);
        var after = mapper.Map<DomainWithContractId, DtoWithId>(domain);

        Assert.That(before.Id, Is.EqualTo(0));
        Assert.That(after.Id, Is.EqualTo(7));
    }

    [Test]
    public void ConfigurationAddedAfterMap_ShouldApplyToLaterMaps()
    {
        var mapper = new MapperClass();
        var config = mapper.CreateMap<SimpleDomain, SimpleDto>();
        var domain = new SimpleDomain { Name = "n", Age = 5 };

        var before = mapper.Map<SimpleDomain, SimpleDto>(domain);
        config.Ignore(dest => dest.Age);
        var after = mapper.Map<SimpleDomain, SimpleDto>(domain);

        Assert.That(before.Age, Is.EqualTo(5));
        Assert.That(after.Age, Is.EqualTo(0));
    }

    [Test]
    public void ConcurrentFirstUse_OfManyTypePairs_ShouldNotThrow()
    {
        // Each iteration uses a fresh mapper so every call races to populate an empty cache
        Assert.DoesNotThrow(() => Parallel.For(0, 200, _ =>
        {
            var mapper = new MapperClass();
            Parallel.Invoke(
                () => mapper.Map<SimpleDomain, SimpleDto>(new SimpleDomain()),
                () => mapper.Map<SimpleDto, SimpleDomain>(new SimpleDto()),
                () => mapper.Map<PersonDomain, PersonDto>(new PersonDomain()),
                () => mapper.Map<TeamDomain, TeamDto>(new TeamDomain()));
        }));
    }
}
