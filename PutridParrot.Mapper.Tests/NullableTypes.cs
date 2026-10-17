namespace PutridParrot.Mapper.Tests;

public class DomainWithNullables
{
    public int? NullableInt { get; set; }
    public DateTime? NullableDateTime { get; set; }
    public decimal? NullableDecimal { get; set; }
    public bool? NullableBool { get; set; }
}

public class DtoWithNullables
{
    public int? NullableInt { get; set; }
    public DateTime? NullableDateTime { get; set; }
    public decimal? NullableDecimal { get; set; }
    public bool? NullableBool { get; set; }
}

public class DtoWithNonNullables
{
    public int NullableInt { get; set; }
    public DateTime NullableDateTime { get; set; }
    public decimal NullableDecimal { get; set; }
    public bool NullableBool { get; set; }
}
