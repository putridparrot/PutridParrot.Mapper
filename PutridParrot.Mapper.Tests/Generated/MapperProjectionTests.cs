using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace PutridParrot.Mapper.Tests.Generated;

/// <summary>[Mapper] methods from IQueryable to IQueryable, run by Entity Framework Core.</summary>
[TestFixture]
public class MapperProjectionTests
{
    private SqliteConnection _connection = null!;
    private ShopContext _db = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new ShopContext(new DbContextOptionsBuilder<ShopContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _db.AddRange(
            new Sale
            {
                Id = 1, Reference = "r1", Secret = "s", State = SaleState.Paid,
                Buyer = new Buyer { First = "Ada", Last = "Lovelace", Town = new Town { Name = "London" } },
                Items = [new SaleItem { Product = "pen", Quantity = 2, Price = 1.5 }, new SaleItem { Product = "ink", Quantity = 1, Price = 4 }]
            },
            new Sale { Id = 2, Reference = "r2", Secret = "s", State = SaleState.Open });
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    [TearDown]
    public void TearDown()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Test]
    public void Projection_TranslatesMembersNestedObjectsAndMethods()
    {
        var dto = _db.Sales.Where(s => s.Id == 1).ProjectToDto().Single();

        Assert.That(dto.Code, Is.EqualTo("r1"), "[MapProperty] of the declared mapping");
        Assert.That(dto.Secret, Is.Null, "[MapperIgnoreTarget] of the declared mapping");
        Assert.That(dto.BuyerName, Is.EqualTo("Ada Lovelace"), "[MapTo]");
        Assert.That(dto.Total, Is.EqualTo(7), "[MapTo] with a LINQ call");
        Assert.That(dto.BuyerTownName, Is.EqualTo("London"), "flattened");
        Assert.That(dto.State, Is.EqualTo(SaleStateDto.Paid), "enum by name");
        Assert.That(dto.Buyer!.Last, Is.EqualTo("LOVELACE"), "hand-written Use method on the nested mapping");
        Assert.That(dto.Items.Select(i => (i.Product, i.Cost)), Is.EquivalentTo(new[] { ("pen", 3d), ("ink", 4d) }));
    }

    [Test]
    public void Projection_GivesTheSameResultAsMapping()
    {
        var mapped = _db.Sales.Include(s => s.Buyer!.Town).Include(s => s.Items).OrderBy(s => s.Id).AsEnumerable().Select(s => s.ToDto()).ToList();
        var projected = _db.Sales.OrderBy(s => s.Id).ProjectToDto().ToList();

        Assert.That(System.Text.Json.JsonSerializer.Serialize(projected), Is.EqualTo(System.Text.Json.JsonSerializer.Serialize(mapped)));
    }

    [Test]
    public void Projection_NullNavigation_GivesNulls()
    {
        var dto = _db.Sales.Where(s => s.Id == 2).ProjectToDto().Single();

        Assert.That(dto.Buyer, Is.Null);
        Assert.That(dto.BuyerName, Is.Null);
        Assert.That(dto.Items, Is.Empty);
    }

    [Test]
    public void Projection_SelectsOnlyTheColumnsItNeeds_AndCanBeFilteredAfterwards()
    {
        var query = _db.Sales.ProjectToDto().Where(d => d.Total > 5);

        Assert.That(query.ToQueryString(), Does.Contain("Reference").And.Not.Contain("Secret"));
        Assert.That(query.Single().Code, Is.EqualTo("r1"));
    }

    [Test]
    public void Projection_ToRecord_WithItsOwnAttributes()
    {
        Assert.That(_db.Sales.OrderBy(s => s.Id).ProjectToLine().ToList(), Is.EqualTo(new[] { new SaleLine(1, "r1"), new SaleLine(2, "r2") }));
    }

    [Test]
    public void Projection_NullQuery_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ((IQueryable<Sale>)null!).ProjectToDto());
    }

    private sealed class ShopContext(DbContextOptions options) : DbContext(options)
    {
        public DbSet<Sale> Sales => Set<Sale>();
    }
}

[Mapper]
public static partial class SaleMaps
{
    [MapProperty(nameof(Sale.Reference), nameof(SaleDto.Code))]
    [MapperIgnoreTarget(nameof(SaleDto.Secret))]
    public static partial SaleDto ToDto(this Sale sale);

    // Follows the attributes on ToDto
    public static partial IQueryable<SaleDto> ProjectToDto(this IQueryable<Sale> sales);

    [MapProperty(nameof(Sale.Reference), nameof(SaleLine.Text))]
    public static partial IQueryable<SaleLine> ProjectToLine(this IQueryable<Sale> sales);

    [MapProperty(nameof(Buyer.Last), nameof(BuyerDto.Last), Use = nameof(Upper))]
    private static partial BuyerDto ToDto(Buyer buyer);

    [MapTo(nameof(SaleDto.BuyerName))]
    private static string? BuyerName(Sale sale) => sale.Buyer == null ? null : sale.Buyer.First + " " + sale.Buyer.Last;

    [MapTo(nameof(SaleDto.Total))]
    private static double Total(Sale sale) => sale.Items.Sum(i => i.Quantity * i.Price);

    [MapTo(nameof(SaleDto.TownLength))]
    private static int? TownLength(Sale sale) => sale.Buyer?.Town?.Name.Length;

    [MapTo(nameof(SaleItemDto.Cost))]
    private static double Cost(SaleItem item)
    {
        return item.Quantity * item.Price;
    }

    private static string Upper(string value) => value.ToUpper();
}

public enum SaleState { Open, Paid }

public enum SaleStateDto { Paid = 5, Open = 6 }

public class Sale
{
    public int Id { get; set; }
    public string Reference { get; set; } = "";
    public string? Secret { get; set; }
    public SaleState State { get; set; }
    public Buyer? Buyer { get; set; }
    public List<SaleItem> Items { get; set; } = [];
}

public class Buyer
{
    public int Id { get; set; }
    public string First { get; set; } = "";
    public string Last { get; set; } = "";
    public Town? Town { get; set; }
}

public class Town
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public class SaleItem
{
    public int Id { get; set; }
    public string Product { get; set; } = "";
    public int Quantity { get; set; }
    public double Price { get; set; }
}

public class SaleDto
{
    public string Code { get; set; } = "";
    public string? Secret { get; set; }
    public SaleStateDto State { get; set; }
    public string? BuyerName { get; set; }
    public string? BuyerTownName { get; set; }
    public int? TownLength { get; set; }
    public double Total { get; set; }
    public BuyerDto? Buyer { get; set; }
    public List<SaleItemDto> Items { get; set; } = [];
}

public class BuyerDto
{
    public string First { get; set; } = "";
    public string Last { get; set; } = "";
}

public class SaleItemDto
{
    public string Product { get; set; } = "";
    public double Cost { get; set; }
}

public record SaleLine(int Id, string Text);
