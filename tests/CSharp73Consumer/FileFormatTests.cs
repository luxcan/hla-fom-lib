using System;
using System.IO;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.CSharp73Consumer {
    /// <summary>The supported formats and standard detection, in C# 7.3.</summary>
    public sealed class FileFormatTests {
        [Fact]
        public void SupportedFormats_GiveTheExtensionsOfEachFileKind() {
            FomFileFormat fed = FomLoader.SupportedFormats.First(f => f.Standard == FomStandard.Hla13 && f.HasExtension(".fed"));
            FomFileFormat omt = FomLoader.SupportedFormats.First(f => f.Standard == FomStandard.Hla13 && f.HasExtension(".omt"));

            Assert.Equal(new[] { ".fed" }, fed.Extensions);
            Assert.Equal(new[] { ".omt", ".omd" }, omt.Extensions);
            Assert.True(omt.HasExtension("OMD"));
            Assert.False(omt.HasExtension(null));
            Assert.Equal(5, FomLoader.SupportedFormats.Count);
        }

        [Fact]
        public void DetectStandard_ReadsTheContentWithoutThrowing() {
            string omtPath = TestFiles.Path("Loader", "harbour.omt");
            FomFileFormat omt = FomLoader.SupportedFormats[1];

            Assert.True(omt.HasExtension(Path.GetExtension(omtPath)) && FomLoader.DetectStandard(omtPath) == FomStandard.Hla13);
            Assert.Equal(FomStandard.Ieee1516_2010, FomLoader.DetectStandard(TestFiles.Path("Loader", "harbour-base.xml")));
            Assert.Equal(FomStandard.Unknown, FomLoader.DetectStandard(TestFiles.Path("Loader", "not-a-fom.txt")));
            Assert.Equal(FomStandard.Unknown, FomLoader.DetectStandard(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".omt")));
            Assert.Throws<ArgumentNullException>(() => FomLoader.DetectStandard(null));
        }
    }
}
