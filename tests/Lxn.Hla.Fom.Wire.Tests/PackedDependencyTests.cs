#if NET
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace Lxn.Hla.Fom.Wire.Tests;

/// <summary>
/// The packed Wire package depends on Lxn.Hla.Fom within the same minor version, as the two are
/// released from one tag. Runs once (on .NET), packing the already-built project.
/// </summary>
public sealed class PackedDependencyTests {
#if DEBUG
    private const string Configuration = "Debug";
#else
    private const string Configuration = "Release";
#endif

    /// <summary>The upper bound ends in <c>-0</c>, the lowest prerelease: a preview of the next minor sorts below its release.</summary>
    [Theory]
    [InlineData("0.2.0", "[0.2.0, 0.3.0-0)")]
    [InlineData("0.2.1", "[0.2.1, 0.3.0-0)")]
    [InlineData("1.9.0-beta.1", "[1.9.0-beta.1, 1.10.0-0)")]
    public void Pack_PinsLxnHlaFomToTheSameMinorVersion(string version, string expectedRange) {
        var output = Path.Combine(Path.GetTempPath(), "lxn-hla-fom-wire-pack-" + Guid.NewGuid().ToString("N"));
        try {
            Pack(version, output);

            var dependency = Assert.Single(NuspecDependencies(Path.Combine(output, $"Lxn.Hla.Fom.Wire.{version}.nupkg")),
                element => (string?)element.Attribute("id") == "Lxn.Hla.Fom");
            Assert.Equal(expectedRange, (string?)dependency.Attribute("version"));
        } finally {
            if (Directory.Exists(output)) {
                Directory.Delete(output, recursive: true);
            }
        }
    }

    private static void Pack(string version, string output) {
        var project = Path.Combine(RepositoryRoot(), "src", "Lxn.Hla.Fom.Wire", "Lxn.Hla.Fom.Wire.csproj");
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet") {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in new[] { "pack", project, "--no-build", "-c", Configuration, $"-p:Version={version}", "-o", output, "-nologo" }) {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();
        Assert.True(process.WaitForExit(120_000), "dotnet pack did not finish within two minutes.");
        Assert.True(process.ExitCode == 0, $"dotnet pack failed:\n{standardOutput.Result}\n{standardError.Result}");
    }

    private static XElement[] NuspecDependencies(string package) {
        using var archive = ZipFile.OpenRead(package);
        var nuspec = archive.Entries.Single(entry => entry.FullName.EndsWith(".nuspec", StringComparison.Ordinal));
        using var stream = nuspec.Open();
        return XDocument.Load(stream).Descendants().Where(element => element.Name.LocalName == "dependency").ToArray();
    }

    private static string RepositoryRoot() {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent) {
            if (File.Exists(Path.Combine(directory.FullName, "Lxn.Hla.slnx"))) {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (Lxn.Hla.slnx) was not found above the test output.");
    }
}
#endif
