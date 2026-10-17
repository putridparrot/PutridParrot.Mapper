namespace PutridParrot.Mapper.Tests;

public class DomainWithNumericTypes
{
    public int IntValue { get; set; }
    public float FloatValue { get; set; }
    public short ShortValue { get; set; }
}

public class DtoWithConvertedTypes
{
    public long IntValue { get; set; }
    public decimal FloatValue { get; set; }
    public int ShortValue { get; set; }
}

public class DomainWithStringNumber
{
    public string? NumberAsString { get; set; }
    public string? Name { get; set; }
}

public class DtoWithParsedNumber
{
    public int NumberAsString { get; set; }
    public string? Name { get; set; }
}
