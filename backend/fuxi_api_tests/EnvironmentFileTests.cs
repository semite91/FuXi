using FluentAssertions;
using Xunit;

namespace FuXi.Api.Tests;

/// <summary>Review 3: a value that cannot be written to the env file is not an error.</summary>
[Collection(nameof(SmokeTests))]
public sealed class EnvironmentFileTests
{
    [Fact]
    public void AppendToAReadOnlyFileReturnsFalse()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.env");
        File.WriteAllText(path, "A=1");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        var previous = Environment.GetEnvironmentVariable(EnvironmentFile.PATH_VARIABLE);
        Environment.SetEnvironmentVariable(EnvironmentFile.PATH_VARIABLE, path);
        try
        {
            EnvironmentFile.TryAppend("B", "2").Should().BeFalse();
        }
        finally
        {
            Environment.SetEnvironmentVariable(EnvironmentFile.PATH_VARIABLE, previous);
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }
    }

    [Fact]
    public void AppendToAWritableFileAddsTheValue()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.env");
        File.WriteAllText(path, "A=1");
        var previous = Environment.GetEnvironmentVariable(EnvironmentFile.PATH_VARIABLE);
        Environment.SetEnvironmentVariable(EnvironmentFile.PATH_VARIABLE, path);
        try
        {
            EnvironmentFile.TryAppend("B", "2").Should().BeTrue();
            File.ReadAllText(path).Should().Contain("B=2");
        }
        finally
        {
            Environment.SetEnvironmentVariable(EnvironmentFile.PATH_VARIABLE, previous);
            File.Delete(path);
        }
    }
}
