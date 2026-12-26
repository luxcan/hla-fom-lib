using System;
using System.IO;

namespace Lxn.Hla.Fom.Tests;

/// <summary>Locates the FOM files in <c>tests/TestData</c>, which the build copies beside the test assembly.</summary>
internal static class TestFiles {
    /// <summary>Full path of a file under <c>TestData</c>, e.g. <c>TestFiles.Path("Hla13Merge", "harbour.fed")</c>.</summary>
    public static string Path(params string[] parts) {
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", System.IO.Path.Combine(parts));
        if (!File.Exists(path)) {
            throw new FileNotFoundException($"Test file not found. Is it under tests/TestData and copied to the output?", path);
        }

        return path;
    }
}
