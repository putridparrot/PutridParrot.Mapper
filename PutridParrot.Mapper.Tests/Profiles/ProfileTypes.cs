namespace PutridParrot.Mapper.Tests.Profiles;

public enum CustomerStatus
{
    Active,
    Suspended,
    Closed
}

// Different values, and no Suspended: matched by name, otherwise by value
public enum CustomerStatusDto
{
    Active = 10,
    Closed = 30
}

public class Customer
{
    public int Id { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }
    public Address? Address { get; set; }
    public List<Order>? Orders { get; set; } = new();
    public CustomerStatus Status { get; set; }
    public string? LoyaltyPoints { get; set; }
}

public class Order
{
    public int Id { get; set; }
    public decimal Total { get; set; }
    public Customer? Customer { get; set; }
}

public class CustomerDto
{
    public string? Id { get; set; }
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? AddressCity { get; set; }
    public string? Town { get; set; }
    public string? Postcode { get; set; }
    public List<OrderDto> Orders { get; set; } = new();
    public int OrderCount { get; set; }
    public CustomerStatusDto Status { get; set; }
    public int LoyaltyPoints { get; set; }
    public string? Internal { get; set; }
}

public class OrderDto
{
    public int Id { get; set; }
    public decimal Total { get; set; }
    public CustomerDto? Customer { get; set; }
}

public class Contact
{
    public string? Name { get; set; }
    public string? Phone { get; set; }
    public int Priority { get; set; }
}

public class ContactDto
{
    public string? Name { get; set; }
    public string? Phone { get; set; }
    public int Priority { get; set; }
}

public class Money
{
    public decimal Amount { get; set; }
    public string? Currency { get; set; }
}

public class Account
{
    public string? Owner { get; set; }
    public Money? Balance { get; set; }
}

public class AccountDto
{
    public AccountDto(string owner) => Owner = owner;

    public string Owner { get; }
    public string? Balance { get; set; }
    public List<string> Log { get; set; } = new();
}

public class Node
{
    public string? Name { get; set; }
    public Node? Parent { get; set; }
    public List<Node> Children { get; set; } = new();
}

public class NodeModel
{
    public string? Name { get; set; }
    public NodeModel? Parent { get; set; }
    public List<NodeModel> Children { get; set; } = new();
}
