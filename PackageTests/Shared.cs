using PutridParrot.Mapper;

namespace PackageTests;

internal static class Checks
{
    private static int _failures;

    public static void Check(string name, object? actual, object? expected)
    {
        var passed = Equals(actual, expected);
        Console.WriteLine($"{(passed ? "ok  " : "FAIL")} {name}{(passed ? "" : $": expected {expected}, got {actual}")}");
        if (!passed)
            _failures++;
    }

    public static int Finish()
    {
        Console.WriteLine(_failures == 0 ? "All checks passed" : $"{_failures} failed");
        return _failures;
    }

    public static Order CreateOrder() => new()
    {
        Id = 7,
        Customer = new Customer { First = "Ada", Last = "Lovelace" },
        Lines = { new Line { Quantity = 2, Price = 3 } }
    };

    /// <summary>[Mapper] classes, which both packages support.</summary>
    public static void CheckMapperClasses()
    {
        var order = CreateOrder();

        var dto = order.ToDto();
        Check("[Mapper] map", (dto.Id, dto.CustomerName, dto.Lines[0].Total), (7, "Ada Lovelace", 6));

        var existing = new OrderDto { Id = 1 };
        order.ApplyTo(existing);
        Check("[Mapper] update", (existing.Id, existing.CustomerName), (7, "Ada Lovelace"));

        var projected = Query.Of(order).ProjectToDto().ToList()[0];
        Check("[Mapper] projection", (projected.Id, projected.CustomerName, projected.Lines[0].Total), (7, "Ada Lovelace", 6));
    }

    public static void CheckThrowsForCycle(string name, Action<Node> map)
    {
        var node = new Node();
        node.Next = node;
        try
        {
            map(node);
            Check(name, "mapped", nameof(MappingException));
        }
        catch (MappingException)
        {
            Check(name, nameof(MappingException), nameof(MappingException));
        }
    }
}
[Mapper]
public static partial class OrderMaps
{
    public static partial OrderDto ToDto(this Order order);

    public static partial NodeDto ToDto(this Node node);

    public static partial void ApplyTo(this Order order, OrderDto dto);

    public static partial IQueryable<OrderDto> ProjectToDto(this IQueryable<Order> orders);

    [MapTo(nameof(OrderDto.CustomerName))]
    private static string CustomerName(Order order) => order.Customer.First + " " + order.Customer.Last;

    [MapTo(nameof(LineDto.Total))]
    private static int Total(Line line) => line.Quantity * line.Price;
}

internal static class Query
{
    // The warnings are about in-memory queries, not the mapper, so they're accepted only here
#if NET
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Only uses Select")]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Only uses Select")]
#endif
    public static IQueryable<T> Of<T>(params T[] items) => items.AsQueryable();
}

public class Order
{
    public int Id { get; set; }
    public Customer Customer { get; set; } = new();
    public List<Line> Lines { get; set; } = new();
}

public class Customer
{
    public string First { get; set; } = "";
    public string Last { get; set; } = "";
}

public class Line
{
    public int Quantity { get; set; }
    public int Price { get; set; }
}

public class OrderDto
{
    public int Id { get; set; }
    public string CustomerName { get; set; } = "";
    public List<LineDto> Lines { get; set; } = new();
}

public class LineDto
{
    public int Total { get; set; }
}

public class Node
{
    public Node? Next { get; set; }
}

public class NodeDto
{
    public NodeDto? Next { get; set; }
}
