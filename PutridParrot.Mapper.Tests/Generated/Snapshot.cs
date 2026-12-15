using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace PutridParrot.Mapper.Tests.Generated;

/// <summary>
/// Compares generated source with a checked-in snapshot in Generated/Snapshots, so changes to generated code
/// show up in review. Run with UPDATE_SNAPSHOTS=1 to accept changes; a missing snapshot is written and fails.
/// </summary>
internal static class Snapshot
{
    public static void Match(string actual, [CallerMemberName] string name = "", [CallerFilePath] string callerPath = "")
    {
        var path = Path.Combine(Path.GetDirectoryName(callerPath)!, "Snapshots", name + ".txt");
        actual = actual.Replace("\r\n", "\n");

        // The generator's version changes with every release
        actual = Regex.Replace(actual, @"(GeneratedCode\(""[^""]+"", "")[\d.]+", "${1}VERSION");

        var update = Environment.GetEnvironmentVariable("UPDATE_SNAPSHOTS") == "1";
        if (update || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actual);
            if (!update)
                Assert.Fail($"Snapshot created at {path}; review it and run the test again.");
            return;
        }

        var expected = File.ReadAllText(path).Replace("\r\n", "\n");
        Assert.That(actual, Is.EqualTo(expected),
            $"Generated code differs from {path}. If the change is intended, run the tests with UPDATE_SNAPSHOTS=1.");
    }
}
