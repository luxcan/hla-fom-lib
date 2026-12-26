using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Lxn.Hla.Fom.Model;
using Xunit;

namespace Lxn.Hla.Fom.Tests;

/// <summary>
/// A sealed document read from many threads at once: the lookups, and the effective-member caches
/// that the first readers race to build, give every thread the same answers.
/// </summary>
public sealed class ConcurrentReadTests {
    private const int Branches = 40;
    private const int LeavesPerBranch = 5;

    [Fact]
    public void ManyThreadsReadingAColdDocumentSeeOneConsistentModel() {
        var document = WideDocument();
        var attributeLists = new ConcurrentDictionary<FomObjectClass, IReadOnlyList<EffectiveAttribute>>();
        var parameterLists = new ConcurrentDictionary<FomInteractionClass, IReadOnlyList<EffectiveParameter>>();
        var failures = new ConcurrentQueue<string>();

        Parallel.For(0, 2_000, new ParallelOptions { MaxDegreeOfParallelism = 16 }, iteration => {
            var branch = iteration % Branches;
            var leaf = (iteration / Branches) % LeavesPerBranch;
            var name = $"Branch{branch}.Leaf{leaf}";

            if (!document.TryGetObjectClass("HLAobjectRoot." + name, out var objectClass)
                || !document.TryGetObjectClass("ObjectRoot." + name, out var sameClass)
                || !ReferenceEquals(objectClass, sameClass)) {
                failures.Enqueue("object lookup " + name);
                return;
            }

            var attributes = objectClass.EffectiveAttributes();
            var cached = attributeLists.GetOrAdd(objectClass, attributes);
            if (!ReferenceEquals(cached, attributes) || attributes.Count != 3) {
                failures.Enqueue("attributes " + name);
            }

            if (!objectClass.TryGetAttribute($"Branch{branch}Size", out var inherited)
                || !ReferenceEquals(inherited, attributes[1])
                || !ReferenceEquals(inherited.DeclaredBy, objectClass.Parent)) {
                failures.Enqueue("attribute lookup " + name);
            }

            if (!document.TryGetInteractionClass(name, out var interactionClass)) {
                failures.Enqueue("interaction lookup " + name);
                return;
            }

            var parameters = interactionClass.EffectiveParameters();
            var cachedParameters = parameterLists.GetOrAdd(interactionClass, parameters);
            if (!ReferenceEquals(cachedParameters, parameters) || parameters.Count != 2
                || !interactionClass.TryGetParameter("Sender", out var sender) || !ReferenceEquals(sender, parameters[0])) {
                failures.Enqueue("parameters " + name);
            }
        });

        Assert.Empty(failures);
        Assert.Equal(Branches * LeavesPerBranch, attributeLists.Count);
        Assert.Equal(Branches * LeavesPerBranch, parameterLists.Count);
        Assert.All(attributeLists, pair => Assert.Same(pair.Value, pair.Key.EffectiveAttributes()));
        Assert.Equal(1 + Branches + (Branches * LeavesPerBranch), document.AllObjectClasses().Count);
        Assert.Equal(
            new[] { "HLAprivilegeToDeleteObject", "Branch0Size", "Leaf0Mass" },
            attributeLists.Keys.Single(c => c.QualifiedName == "HLAobjectRoot.Branch0.Leaf0").EffectiveAttributes().Select(e => e.Attribute.Name));
    }

    /// <summary>
    /// A sealed document with one object root and one interaction root, each with
    /// <see cref="Branches"/> branches of <see cref="LeavesPerBranch"/> leaves. Every level declares
    /// one member, so a leaf has three attributes and two parameters.
    /// </summary>
    private static FomDocument WideDocument() {
        var document = new FomDocument { Standard = FomStandard.Ieee1516_2010 };
        var root = new FomObjectClass { Name = HlaWellKnownNames.ObjectRoot };
        root.Attributes.Add(new FomAttribute { Name = HlaWellKnownNames.PrivilegeToDelete });
        var interactionRoot = new FomInteractionClass { Name = HlaWellKnownNames.InteractionRoot };

        for (var b = 0; b < Branches; b++) {
            var branch = new FomObjectClass { Name = "Branch" + b };
            branch.Attributes.Add(new FomAttribute { Name = $"Branch{b}Size" });
            var interactionBranch = new FomInteractionClass { Name = "Branch" + b };
            interactionBranch.Parameters.Add(new FomParameter { Name = "Sender" });

            for (var l = 0; l < LeavesPerBranch; l++) {
                var leaf = new FomObjectClass { Name = "Leaf" + l };
                leaf.Attributes.Add(new FomAttribute { Name = $"Leaf{l}Mass" });
                branch.Children.Add(leaf);

                var interactionLeaf = new FomInteractionClass { Name = "Leaf" + l };
                interactionLeaf.Parameters.Add(new FomParameter { Name = "Payload" });
                interactionBranch.Children.Add(interactionLeaf);
            }

            root.Children.Add(branch);
            interactionRoot.Children.Add(interactionBranch);
        }

        document.ObjectClasses.Add(root);
        document.InteractionClasses.Add(interactionRoot);
        document.Seal();
        return document;
    }
}
