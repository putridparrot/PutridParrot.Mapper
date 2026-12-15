using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PutridParrot.Mapper.QueryableExtensions;

namespace PutridParrot.Mapper.Tests.Profiles;

public enum Genre
{
    Fiction,
    Science
}

public class Country
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public class Author
{
    public int Id { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Biography { get; set; } = "";
    public Country? Country { get; set; }
    public List<Book> Books { get; set; } = new();
}

public class Book
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public decimal? Price { get; set; }
    public Genre Genre { get; set; }
}

public class AuthorDto
{
    public int Id { get; set; }
    public string? FullName { get; set; }
    public string? CountryName { get; set; }
    public int BookCount { get; set; }
    public decimal TotalValue { get; set; }
    public List<BookDto> Books { get; set; } = new();
}

public class BookDto
{
    public string? Title { get; set; }
    public decimal Price { get; set; }
    public string? Genre { get; set; }
}

public record AuthorSummary(string FullName, int BooksCount);

public class LibraryProfile : Profile
{
    public LibraryProfile()
    {
        CreateMap<Author, AuthorDto>()
            .ForMember(d => d.FullName, o => o.MapFrom(s => s.FirstName + " " + s.LastName))
            .ForMember(d => d.BookCount, o => o.MapFrom(s => s.Books.Count))
            // extension method: inlined into the projection as a static Enumerable.Sum call
            .ForMember(d => d.TotalValue, o => o.MapFrom(s => s.Books.Sum(b => b.Price ?? 0)));

        CreateMap<Book, BookDto>();

        CreateMap<Author, AuthorSummary>()
            .ForMember(d => d.FullName, o => o.MapFrom(s => s.LastName.ToUpper()));
    }
}

/// <summary>A MapFrom that captures a local can map in memory but not be translated into a query.</summary>
public class CapturedLocalProfile : Profile
{
    public CapturedLocalProfile()
    {
        var suffix = "!";
        CreateMap<SimpleDomain, SimpleDto>()
            .ForMember(d => d.Name, o => o.MapFrom(s => s.Name + suffix));
    }
}

[TestFixture]
public class ProjectionTests
{
    private SqliteConnection _connection = null!;
    private LibraryContext _db = null!;
    private MapperConfiguration _configuration = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new LibraryContext(new DbContextOptionsBuilder<LibraryContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var uk = new Country { Name = "UK" };
        _db.Authors.AddRange(
            new Author
            {
                FirstName = "Ada", LastName = "Lovelace", Biography = "long text", Country = uk,
                Books = [new Book { Title = "Notes", Price = 10m, Genre = Genre.Science }, new Book { Title = "Poems", Price = null, Genre = Genre.Fiction }]
            },
            new Author { FirstName = "Anon", LastName = "Ymous", Country = null });
        _db.SaveChanges();
        _db.ChangeTracker.Clear();

        _configuration = new MapperConfiguration(cfg =>
        {
            cfg.AddProfile<LibraryProfile>();
            cfg.AddProfile<GraphProfile>();
            cfg.AddProfile<ContactProfile>();
            cfg.AddProfile<CapturedLocalProfile>();
        });
    }

    [TearDown]
    public void TearDown()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Test]
    public void ProjectTo_TranslatesToSqlAndMaps()
    {
        var authors = _db.Authors.OrderBy(a => a.LastName).ProjectTo<AuthorDto>(_configuration).ToList();

        var ada = authors[0];
        Assert.That(ada.FullName, Is.EqualTo("Ada Lovelace"));
        Assert.That(ada.CountryName, Is.EqualTo("UK"), "flattened through a navigation");
        Assert.That(ada.BookCount, Is.EqualTo(2));
        Assert.That(ada.TotalValue, Is.EqualTo(10m));
        Assert.That(ada.Books.Select(b => (b.Title, b.Price, b.Genre)),
            Is.EquivalentTo(new[] { ("Notes", 10m, "Science"), ("Poems", 0m, "Fiction") }), "nested collection map");

        Assert.That(authors[1].CountryName, Is.Null, "null navigation handled by the query");
        Assert.That(authors[1].Books, Is.Empty);
    }

    [Test]
    public void ProjectTo_SelectsOnlyNeededColumns()
    {
        var sql = _db.Authors.ProjectTo<AuthorDto>(_configuration).ToQueryString();

        Assert.That(sql, Does.Contain("FirstName"));
        Assert.That(sql, Does.Not.Contain("Biography"));
    }

    [Test]
    public void ProjectTo_PositionalRecord()
    {
        var summaries = _db.Authors.OrderBy(a => a.LastName).ProjectTo<AuthorSummary>(_configuration).ToList();

        Assert.That(summaries[0], Is.EqualTo(new AuthorSummary("LOVELACE", 2)));
    }

    [Test]
    public void IMapper_ProjectTo_MatchesExtension()
    {
        var mapper = _configuration.CreateMapper();

        Assert.That(mapper.ProjectTo<AuthorDto>(_db.Authors).Count(), Is.EqualTo(2));
    }

    [Test]
    public void ProjectTo_LinqToObjects_MatchesMap()
    {
        var mapper = new MapperConfiguration(cfg => cfg.AddProfile<CustomerProfile>()).CreateMapper();
        var customer = new Customer
        {
            Id = 7, FirstName = "Ada", LastName = "L", Email = "e", Address = new Address { City = "London", ZipCode = "N1" },
            Orders = [new Order { Id = 1, Total = 2m }], Status = CustomerStatus.Suspended, LoyaltyPoints = "5"
        };

        var projected = mapper.ProjectTo<CustomerDto>(new[] { customer }.AsQueryable()).Single();
        var mapped = mapper.Map<CustomerDto>(customer);

        Assert.That(projected.Id, Is.EqualTo(mapped.Id));
        Assert.That(projected.FullName, Is.EqualTo(mapped.FullName));
        Assert.That(projected.AddressCity, Is.EqualTo(mapped.AddressCity));
        Assert.That(projected.Town, Is.EqualTo(mapped.Town));
        Assert.That(projected.Postcode, Is.EqualTo(mapped.Postcode));
        Assert.That(projected.OrderCount, Is.EqualTo(mapped.OrderCount));
        Assert.That(projected.Status, Is.EqualTo(mapped.Status));
        Assert.That(projected.LoyaltyPoints, Is.EqualTo(mapped.LoyaltyPoints));
        Assert.That(projected.Orders.Single().Total, Is.EqualTo(2m));
        Assert.That(projected.Orders.Single().Customer, Is.Null, "back-reference to the customer is cut off");
    }

    [Test]
    public void ProjectTo_MapWithCondition_ThrowsWithReason()
    {
        var ex = Assert.Throws<MappingException>(() => new[] { new Contact() }.AsQueryable().ProjectTo<ContactDto>(_configuration));

        Assert.That(ex!.Message, Does.Contain("Condition"));
    }

    [Test]
    public void ProjectTo_CapturedLocalInMapFrom_ThrowsWithReason()
    {
        var ex = Assert.Throws<MappingException>(() => new[] { new SimpleDomain() }.AsQueryable().ProjectTo<SimpleDto>(_configuration));

        Assert.That(ex!.Message, Does.Contain("suffix"));
    }

    [Test]
    public void ProjectTo_RecursiveMap_Throws()
    {
        var ex = Assert.Throws<MappingException>(() => new[] { new Node() }.AsQueryable().ProjectTo<NodeModel>(_configuration));

        Assert.That(ex!.Message, Does.Contain("recursive"));
    }

    [Test]
    public void CapturedLocalInMapFrom_StillMapsInMemory()
    {
        var dto = _configuration.CreateMapper().Map<SimpleDto>(new SimpleDomain { Name = "hi" });

        Assert.That(dto.Name, Is.EqualTo("hi!"));
    }

    private sealed class LibraryContext(DbContextOptions<LibraryContext> options) : DbContext(options)
    {
        public DbSet<Author> Authors => Set<Author>();
    }
}
