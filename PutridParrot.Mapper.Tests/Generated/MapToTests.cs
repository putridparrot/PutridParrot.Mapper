namespace PutridParrot.Mapper.Tests.Generated;

/// <summary>Extension method mappers and [MapTo] methods.</summary>
[TestFixture]
public class MapToTests
{
    private static Invoice CreateInvoice() => new()
    {
        Number = 7,
        First = "Ada",
        Last = "Lovelace",
        Lines = [new InvoiceLine { Quantity = 2, Price = 1.5m }]
    };

    [Test]
    public void ExtensionMethod_MapsWithMapToMembers()
    {
        var dto = CreateInvoice().ToDto();

        Assert.That(dto.Number, Is.EqualTo(7), "by convention");
        Assert.That(dto.Customer, Is.EqualTo("Ada Lovelace"));
    }

    [Test]
    public void ExtensionMethod_NullSource_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ((Invoice)null!).ToDto());
    }

    [Test]
    public void MapTo_AppliesToNestedObjects()
    {
        Assert.That(CreateInvoice().ToDto().Lines.Single().Total, Is.EqualTo(3m));
    }

    [Test]
    public void MapTo_SuppliesConstructorParametersAndRequiredMembers()
    {
        var summary = CreateInvoice().ToSummary();

        Assert.That(summary.Customer, Is.EqualTo("Ada Lovelace"), "positional record parameter");
        Assert.That(summary.LineCount, Is.EqualTo(1), "required member");
    }

    [Test]
    public void MapTo_AttributeOnMappingMethod_TakesPriority()
    {
        Assert.That(CreateInvoice().ToDtoWithLastName().Customer, Is.EqualTo("Lovelace"));
    }

    [Test]
    public void MapTo_ResultIsConverted_AndNullResultStaysNull()
    {
        var invoice = CreateInvoice();

        Assert.That(invoice.ToHeader().FirstLine, Is.Null, "quantity below the threshold");
        invoice.Lines[0].Quantity = 10;
        Assert.That(invoice.ToHeader().FirstLine!.Total, Is.EqualTo(15m), "InvoiceLine -> InvoiceLineDto");
    }

    [Test]
    public void MapTo_InstanceMethod_CanUseMapperState()
    {
        Assert.That(new PrefixMapper("INV-").Map(CreateInvoice()).Number, Is.EqualTo("INV-7"));
    }

    [Test]
    public void ExtensionMethod_WithPreserveReferences_KeepsCycles()
    {
        var parent = new NodeDomain { Name = "a" };
        parent.Children.Add(new NodeDomain { Name = "b", Parent = parent });

        var dto = parent.ToTracked();

        Assert.That(dto.Children.Single().Parent, Is.SameAs(dto));
    }
}

[Mapper]
public static partial class InvoiceMaps
{
    public static partial InvoiceDto ToDto(this Invoice invoice);

    public static partial InvoiceSummary ToSummary(this Invoice invoice);

    public static partial InvoiceHeader ToHeader(this Invoice invoice);

    [MapProperty(nameof(Invoice.Last), nameof(InvoiceDto.Customer))]
    public static partial InvoiceDto ToDtoWithLastName(this Invoice invoice);

    [MapTo(nameof(InvoiceDto.Customer))]
    private static string CustomerName(Invoice invoice) => $"{invoice.First} {invoice.Last}";

    [MapTo(nameof(InvoiceLineDto.Total))]
    private static decimal LineTotal(InvoiceLine line) => line.Quantity * line.Price;

    [MapTo(nameof(InvoiceSummary.LineCount))]
    private static int CountLines(Invoice invoice) => invoice.Lines.Count;

    [MapTo(nameof(InvoiceHeader.FirstLine))]
    private static InvoiceLine? LargeFirstLine(Invoice invoice) => invoice.Lines.FirstOrDefault(l => l.Quantity > 5);
}

[Mapper]
public partial class PrefixMapper(string prefix)
{
    public partial NumberedDto Map(Invoice invoice);

    [MapTo(nameof(NumberedDto.Number))]
    private string Number(Invoice invoice) => prefix + invoice.Number;
}

[Mapper(PreserveReferences = true)]
public static partial class TrackedNodeMaps
{
    public static partial NodeDto ToTracked(this NodeDomain node);
}

public class Invoice
{
    public int Number { get; set; }
    public string First { get; set; } = "";
    public string Last { get; set; } = "";
    public List<InvoiceLine> Lines { get; set; } = [];
}

public class InvoiceLine
{
    public int Quantity { get; set; }
    public decimal Price { get; set; }
}

public class InvoiceDto
{
    public int Number { get; set; }
    public string Customer { get; set; } = "";
    public List<InvoiceLineDto> Lines { get; set; } = [];
}

public class InvoiceLineDto
{
    public decimal Total { get; set; }
}

public record InvoiceSummary(string Customer)
{
    public required int LineCount { get; init; }
}

public class InvoiceHeader
{
    public InvoiceLineDto? FirstLine { get; set; }
}

public class NumberedDto
{
    public string Number { get; set; } = "";
}
