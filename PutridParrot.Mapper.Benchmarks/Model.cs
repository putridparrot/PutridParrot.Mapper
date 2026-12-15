namespace PutridParrot.Mapper.Benchmarks;

public class Address
{
    public string? Street { get; set; }
    public string? City { get; set; }
    public string? ZipCode { get; set; }
}

public class AddressDto
{
    public string? Street { get; set; }
    public string? City { get; set; }
    public string? ZipCode { get; set; }
}

public class Order
{
    public int Id { get; set; }
    public decimal Total { get; set; }
    public DateTime Placed { get; set; }
}

public class OrderDto
{
    public int Id { get; set; }
    public decimal Total { get; set; }
    public DateTime Placed { get; set; }
}

public class Customer
{
    public int Id { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }
    public Address? Address { get; set; }
    public List<Order> Orders { get; set; } = new();
}

public class CustomerDto
{
    public int Id { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }
    public string? AddressCity { get; set; }
    public List<OrderDto> Orders { get; set; } = new();
}

public static class TestData
{
    public static Address Address() => new() { Street = "1 High St", City = "London", ZipCode = "N1" };

    public static Customer Customer(int id) => new()
    {
        Id = id,
        FirstName = "Ada",
        LastName = "Lovelace",
        Email = "ada@example.com",
        Address = Address(),
        Orders = Enumerable.Range(1, 10).Select(i => new Order { Id = i, Total = i * 1.5m, Placed = new DateTime(2024, 1, i) }).ToList()
    };

    public static List<Customer> Customers(int count) => Enumerable.Range(1, count).Select(Customer).ToList();
}
