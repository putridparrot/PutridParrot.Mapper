using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace PutridParrot.Mapper.Tests.Generated;

/// <summary>[Mapper] methods that update an existing object.</summary>
[TestFixture]
public class UpdateTests
{
    private static EmployeeEdit CreateEdit() => new()
    {
        Name = "New",
        Grade = 5,
        Home = new PlaceEdit { City = "Leeds" },
        Work = new OfficeEdit { Floor = 2 },
        Skills = ["b", "c"]
    };

    private static Employee CreateEmployee() => new()
    {
        Id = 42,
        Name = "Old",
        Grade = 1,
        Home = new Place { Id = 7, City = "York" },
        Work = new Office { Id = 8, Floor = 1 },
        Skills = ["a"]
    };

    [Test]
    public void Update_AssignsMembers_AndLeavesIgnoredOnes()
    {
        var employee = CreateEmployee();

        CreateEdit().ApplyTo(employee);

        Assert.That(employee.Id, Is.EqualTo(42), "ignored");
        Assert.That(employee.Name, Is.EqualTo("New"), "required but settable");
        Assert.That(employee.Grade, Is.EqualTo(5L), "converted");
        Assert.That(employee.Label, Is.EqualTo("New/5"), "[MapTo]");
        Assert.That(employee.Skills, Is.EqualTo(new[] { "b", "c" }), "collections are replaced");
    }

    [Test]
    public void Update_NestedObject_IsUpdatedInPlaceOnlyWithAnUpdateMethod()
    {
        var employee = CreateEmployee();
        var (home, work) = (employee.Home, employee.Work);

        CreateEdit().ApplyTo(employee);

        Assert.That(employee.Home, Is.SameAs(home), "PlaceEdit -> Place has an update method");
        Assert.That((home!.Id, home.City), Is.EqualTo((7, "Leeds")));
        Assert.That(employee.Work, Is.Not.SameAs(work), "OfficeEdit -> Office hasn't");
        Assert.That(employee.Work!.Floor, Is.EqualTo(2));
    }

    [Test]
    public void Update_NestedObject_IsCreatedOrClearedWhenEitherSideIsNull()
    {
        var withoutHome = CreateEmployee();
        withoutHome.Home = null;
        CreateEdit().ApplyTo(withoutHome);

        var edit = CreateEdit();
        edit.Home = null;
        var cleared = CreateEmployee();
        edit.ApplyTo(cleared);

        Assert.That(withoutHome.Home!.City, Is.EqualTo("Leeds"));
        Assert.That(cleared.Home, Is.Null);
    }

    [Test]
    public void Update_ReturningTarget_ReturnsTheSameObject_AndAcceptsNullSourceWhenNullable()
    {
        var place = new Place { Id = 1, City = "York" };
        var mapper = new PlaceMapper();

        Assert.That(mapper.Update(new PlaceEdit { City = "Leeds" }, place), Is.SameAs(place));
        Assert.That(mapper.Update(null, place), Is.SameAs(place));
        Assert.That(place.City, Is.EqualTo("Leeds"), "a null source changes nothing");
    }

    [Test]
    public void Update_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => ((EmployeeEdit)null!).ApplyTo(CreateEmployee()));
        Assert.Throws<ArgumentNullException>(() => CreateEdit().ApplyTo(null!));
    }

    [Test]
    public void Update_CyclicGraph_WithPreserveReferences_KeepsCycle()
    {
        var source = new NodeDomain { Name = "a" };
        source.Parent = new NodeDomain { Name = "b", Parent = source };
        var target = new NodeDto { Parent = new NodeDto { Name = "old" } };
        var parent = target.Parent;

        source.ApplyTo(target);

        Assert.That(target.Parent, Is.SameAs(parent));
        Assert.That(parent.Name, Is.EqualTo("b"));
        Assert.That(parent.Parent, Is.SameAs(target));
    }

    [Test]
    public void Update_CyclicGraph_WithoutPreserveReferences_Throws()
    {
        var source = new NodeDomain();
        source.Parent = source;
        var target = new NodeDto();
        target.Parent = target;

        Assert.Throws<MappingException>(() => source.ApplyUntracked(target));
    }

    [Test]
    public void Update_TrackedEntities_SavesChangesToTheSameRows()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<StaffContext>().UseSqlite(connection).Options;
        using (var db = new StaffContext(options))
        {
            db.Database.EnsureCreated();
            db.Add(CreateEmployee());
            db.SaveChanges();
        }

        using (var db = new StaffContext(options))
        {
            CreateEdit().ApplyTo(db.Employees.Include(e => e.Home).Include(e => e.Work).Single());
            db.SaveChanges();
        }

        using (var db = new StaffContext(options))
        {
            var saved = db.Employees.Include(e => e.Home).Single();
            Assert.That((saved.Id, saved.Name), Is.EqualTo((42, "New")));
            Assert.That((saved.Home!.Id, saved.Home.City), Is.EqualTo((7, "Leeds")));
            Assert.That(db.Set<Place>().Count(), Is.EqualTo(1), "updated, not replaced");
        }
    }

    private sealed class StaffContext(DbContextOptions options) : DbContext(options)
    {
        public DbSet<Employee> Employees => Set<Employee>();
    }
}

[Mapper]
public static partial class EmployeeMaps
{
    [MapperIgnoreTarget(nameof(Employee.Id))]
    public static partial void ApplyTo(this EmployeeEdit edit, Employee employee);

    [MapperIgnoreTarget(nameof(Place.Id))]
    private static partial void Update(PlaceEdit edit, Place place);

    [MapperIgnoreTarget(nameof(Place.Id))]
    private static partial Place Create(PlaceEdit edit);

    [MapperIgnoreTarget(nameof(Office.Id))]
    private static partial Office Create(OfficeEdit edit);

    [MapTo(nameof(Employee.Label))]
    private static string Label(EmployeeEdit edit) => $"{edit.Name}/{edit.Grade}";
}

[Mapper]
public partial class PlaceMapper
{
    [MapperIgnoreTarget(nameof(Place.Id))]
    public partial Place Update(PlaceEdit? edit, Place place);
}

[Mapper(PreserveReferences = true)]
public static partial class TrackedUpdateMaps
{
    public static partial void ApplyTo(this NodeDomain source, NodeDto target);
}

[Mapper]
public static partial class UntrackedUpdateMaps
{
    public static partial void ApplyUntracked(this NodeDomain source, NodeDto target);
}

public class EmployeeEdit
{
    public string Name { get; set; } = "";
    public int Grade { get; set; }
    public PlaceEdit? Home { get; set; }
    public OfficeEdit? Work { get; set; }
    public List<string> Skills { get; set; } = [];
}

public class PlaceEdit
{
    public string City { get; set; } = "";
}

public class OfficeEdit
{
    public int Floor { get; set; }
}

public class Employee
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public long Grade { get; set; }
    public string Label { get; set; } = "";
    public Place? Home { get; set; }
    public Office? Work { get; set; }
    public List<string> Skills { get; set; } = [];
}

public class Place
{
    public int Id { get; set; }
    public string City { get; set; } = "";
}

public class Office
{
    public int Id { get; set; }
    public int Floor { get; set; }
}
