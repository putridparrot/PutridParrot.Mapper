namespace PutridParrot.Mapper.Tests;

public class Level3Domain
{
    public string? Level3Value { get; set; }
}

public class Level3Dto
{
    public string? Level3Value { get; set; }
}

public class Level2Domain
{
    public string? Level2Value { get; set; }
    public Level3Domain? Level3 { get; set; }
}

public class Level2Dto
{
    public string? Level2Value { get; set; }
    public Level3Dto? Level3 { get; set; }
}

public class Level1Domain
{
    public string? Level1Value { get; set; }
    public Level2Domain? Level2 { get; set; }
}

public class Level1Dto
{
    public string? Level1Value { get; set; }
    public Level2Dto? Level2 { get; set; }
}
