namespace PutridParrot.Mapper.Tests;

public class DomainWithEdgeCases
{
    public string? VeryLongString { get; set; }
    public string? SpecialCharacters { get; set; }
    public int MaxIntValue { get; set; }
    public long MaxLongValue { get; set; }
    public decimal LargeDecimal { get; set; }
}

public class DtoWithEdgeCases
{
    public string? VeryLongString { get; set; }
    public string? SpecialCharacters { get; set; }
    public int MaxIntValue { get; set; }
    public long MaxLongValue { get; set; }
    public decimal LargeDecimal { get; set; }
}
