using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.CSharp73Consumer {
    /// <summary>
    /// Loading files and reading the diagnostics, in C# 7.3 against the public surface only.
    /// </summary>
    public sealed class LoadingTests {
        [Fact]
        public void OneFile_GivesTheDocumentAndItsIdentification() {
            FomLoadResult result = FomLoader.Load(Loader("harbour-base.xml"));

            Assert.False(result.IsEmpty && result.HasErrors);
            Assert.DoesNotContain(result.Diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);
            Assert.Same(result.Document.Diagnostics, result.Diagnostics);
            Assert.Equal("HarbourBase", result.Document.Identification.Name);
        }

        [Fact]
        public void AMissingDatatype_IsACompletenessWarning() {
            FomLoadResult result = FomLoader.Load(Loader("harbour-tugs.xml"));

            List<FomDiagnostic> missing = result.Diagnostics.Where(d => d.Category == FomDiagnosticCategory.Completeness).ToList();

            FomDiagnostic diagnostic = Assert.Single(missing);
            Assert.Equal("FOM8001", diagnostic.Code);
            Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
            Assert.Equal("BollardPullTonnes", diagnostic.Subject);
            Assert.Equal(new[] { "HLAobjectRoot.Vessel.Tug.BollardPull" }, diagnostic.RelatedElements);
            Assert.Null(diagnostic.SourceFile);
            Assert.False(result.HasErrors);
        }

        [Fact]
        public void AFileThatReadsNothing_IsEmptyWithErrors() {
            FomLoadResult result = FomLoader.Load(Loader("not-a-fom.txt"));

            Assert.True(result.IsEmpty && result.HasErrors);
            FomDiagnostic firstError = result.Diagnostics.First(d => d.Severity == DiagnosticSeverity.Error);
            Assert.False(string.IsNullOrEmpty(firstError.Message));
            Assert.StartsWith("FOM", firstError.Code, StringComparison.Ordinal);
        }

        [Fact]
        public void AnHla13Pair_ReportsEachUnmatchedElement() {
            string fed = TestFiles.Path("Hla13Merge", "harbour.fed");
            string omt = TestFiles.Path("Hla13Merge", "harbour-drifted.omt");

            FomLoadResult result = FomLoader.Load(fed, omt);

            List<FomDiagnostic> unmatched = result.Diagnostics.Where(d => d.Category == FomDiagnosticCategory.Hla13Merge && d.Severity == DiagnosticSeverity.Warning).ToList();
            Assert.NotEmpty(unmatched);
            Assert.All(unmatched, d => {
                Assert.Equal("FOM4001", d.Code);
                Assert.Equal(DiagnosticSeverity.Warning, d.Severity);
                Assert.NotNull(d.Subject);
                Assert.Contains(d.SourceFile, new[] { fed, omt });
                Assert.Contains(Assert.Single(d.RelatedElements), new[] { fed, omt });
            });
            Assert.Equal(FomStandard.Hla13, result.Document.Standard);
            Assert.DoesNotContain(result.Diagnostics, d => d.Category == FomDiagnosticCategory.Completeness);
        }

        [Fact]
        public void AModuleSet_ReportsConflictsAndTakesANewIdentification() {
            var modulePaths = new List<string> { Loader("harbour-base.xml"), Loader("harbour-callsign-ascii.xml") };

            FomLoadResult result = FomLoader.Load(modulePaths);

            Assert.False(result.HasErrors);
            List<FomDiagnostic> conflicts = result.Diagnostics.Where(d => d.Category == FomDiagnosticCategory.ModuleMerge).ToList();
            FomDiagnostic conflict = Assert.Single(conflicts);
            Assert.Equal("FOM5001", conflict.Code);
            Assert.Equal(DiagnosticSeverity.Warning, conflict.Severity);
            Assert.Equal("HLAobjectRoot.Vessel.CallSign", conflict.Subject);
            Assert.Equal(modulePaths, conflict.RelatedElements);

            ModelIdentificationBuilder id = result.Document.Identification.ToBuilder();
            id.Name = "Whole harbour";
            foreach (ModelReference reference in id.References.Where(r => string.Equals(r.Type, "Dependency", StringComparison.OrdinalIgnoreCase)).ToList()) {
                id.References.Remove(reference);
            }

            id.UseHistory.Add("Merged from 2 modules");
            FomDocument renamed = result.Document.WithIdentification(id.Build());

            Assert.Equal("Whole harbour", renamed.Identification.Name);
            Assert.Equal(new[] { "Merged from 2 modules" }, renamed.Identification.UseHistory);
            Assert.NotEqual("Whole harbour", result.Document.Identification.Name);
            Assert.Same(result.Document.ObjectClasses, renamed.ObjectClasses);
            Assert.Same(result.Document.Diagnostics, renamed.Diagnostics);
        }

        [Fact]
        public void LoadingAgain_GivesTheSameDocumentAndDiagnostics() {
            string[] paths = { Loader("harbour-base.xml"), Loader("harbour-callsign-ascii.xml"), Loader("harbour-tugs.xml") };

            FomLoadResult first = FomLoader.Load(paths);
            FomLoadResult second = FomLoader.Load(paths);

            Assert.Equal(Describe(first.Diagnostics), Describe(second.Diagnostics));
            Assert.Equal(first.Document.AllObjectClasses().Select(c => c.QualifiedName), second.Document.AllObjectClasses().Select(c => c.QualifiedName));
        }

        [Fact]
        public void HasErrors_LetsACallerThrowItsOwnException() {
            InvalidDataException error = Assert.Throws<InvalidDataException>(() => LoadOrThrow(Loader("not-a-fom.txt")));

            Assert.Contains("FOM", error.Message);
        }

        [Fact]
        public void AStandaloneOmt_HasNoRootInItsNames() {
            FomDocument document = LoadOrThrow(Loader("harbour.omt"));

            FomObjectClass tug;
            Assert.True(document.TryGetObjectClass("Vessel.Tug", out tug));
            Assert.Equal("Vessel.Tug", tug.QualifiedName);
            Assert.Equal("ObjectRoot.Vessel.Tug", tug.GetRtiName(FomStandard.Hla13));
        }

        [Fact]
        public void EveryDiagnostic_StatesItsPlaceAndSubject() {
            FomLoadResult good = FomLoader.Load(new[] { Loader("harbour-base.xml"), Loader("harbour-tugs.xml") });
            FomLoadResult bad = FomLoader.Load(Loader("harbour.fed"), Loader("harbour-base.xml"));

            var log = new List<string>();
            foreach (FomDiagnostic d in good.Diagnostics) {
                log.Add(d.Severity + " " + d.Category + " " + d.Code + " " + d.SourceFile + " " + d.Line + " " + d.Subject + " " + d.Message);
            }

            Assert.Single(log);
            Assert.False(good.HasErrors);
            Assert.True(bad.HasErrors);
            Assert.Contains(bad.Diagnostics, d => d.Category == FomDiagnosticCategory.Loader && d.Code == "FOM6001");
        }

        [Fact]
        public void ADiagnostic_NamesAFileOrTheElementsInvolved() {
            FomLoadResult result = FomLoader.Load(Loader("harbour-base.xml"), Loader("harbour-tugs.xml"), Loader("not-a-fom.txt"));

            foreach (FomDiagnostic d in result.Diagnostics) {
                if (d.SourceFile != null) {
                    Assert.True(File.Exists(d.SourceFile));
                } else {
                    Assert.NotNull(d.RelatedElements);
                }
            }

            Assert.Contains(result.Diagnostics, d => d.SourceFile == Loader("not-a-fom.txt"));
        }

        [Fact]
        public void ModuleConflicts_AreWarningsACallerCanFilterByCode() {
            FomLoadResult clean = FomLoader.Load(Loader("harbour-base.xml"), Loader("harbour-tugs.xml"));
            FomLoadResult conflicting = FomLoader.Load(Loader("harbour-base.xml"), Loader("harbour-callsign-ascii.xml"));

            Assert.DoesNotContain(clean.Diagnostics, d => d.Code == FomDiagnosticCodes.ModuleMergeConflict);
            Assert.Contains(conflicting.Diagnostics, d => d.Code == FomDiagnosticCodes.ModuleMergeConflict);
            Assert.False(conflicting.HasErrors);
        }

        [Fact]
        public void Load_ThrowsOnlyForProgrammerErrors() {
            Assert.Throws<ArgumentNullException>(() => FomLoader.Load((string[])null));
            Assert.Throws<ArgumentNullException>(() => FomLoader.Load((IReadOnlyList<string>)null));
            Assert.Throws<ArgumentException>(() => FomLoader.Load());
            Assert.Throws<ArgumentException>(() => FomLoader.Load(new List<string>()));
            Assert.Throws<ArgumentException>(() => FomLoader.Load(Loader("harbour-base.xml"), null));

            FomLoadResult missing = FomLoader.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xml"));
            Assert.True(missing.HasErrors);
            Assert.Contains(missing.Diagnostics, d => d.Code == "FOM1001" && d.Category == FomDiagnosticCategory.Reading);
        }

        private static string Loader(string fileName) => TestFiles.Path("Loader", fileName);

        private static List<string> Describe(IEnumerable<FomDiagnostic> diagnostics) =>
            diagnostics.Select(d => d.ToString()).ToList();

        /// <summary>A load that throws, with one line per error.</summary>
        private static FomDocument LoadOrThrow(params string[] paths) {
            FomLoadResult r = FomLoader.Load(paths);
            if (r.HasErrors) {
                throw new InvalidDataException(string.Join(Environment.NewLine, r.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
            }

            return r.Document;
        }
    }
}
