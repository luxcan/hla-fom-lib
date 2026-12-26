using Lxn.Hla.Fom.Model;

namespace Lxn.Hla.Fom.Merging;

/// <summary>Deep copies of model objects, so merges never share or change their inputs.</summary>
internal static class FomCloner {
    /// <summary>
    /// Deep-copies the FED into a fresh document. The caller may still want its original, so the
    /// merge writes only into this copy.
    /// </summary>
    internal static FomDocument CloneSpine(FomDocument fed) {
        var merged = new FomDocument {
            // The result is still an HLA 1.3 model, read from the file the RTI loads.
            Standard = FomStandard.Hla13,
            SourcePath = fed.SourcePath,
            SourceNamespace = fed.SourceNamespace,
            // An identification is immutable, so the copy shares it.
            Identification = fed.Identification,
            Time = CloneTime(fed.Time),
        };

        foreach (var root in fed.ObjectClasses) {
            merged.ObjectClasses.Add(CloneObjectClass(root, parent: null));
        }

        foreach (var root in fed.InteractionClasses) {
            merged.InteractionClasses.Add(CloneInteractionClass(root, parent: null));
        }

        foreach (var space in fed.RoutingSpaces) {
            merged.RoutingSpaces.Add(CloneRoutingSpace(space));
        }

        // A FED populates none of the tables below, but copying them keeps the merge honest for any
        // caller that hands in a document assembled some other way.
        foreach (var item in fed.Dimensions) {
            merged.Dimensions.Add(CloneDimension(item));
        }

        foreach (var item in fed.Transportations) {
            merged.Transportations.Add(CloneTransportation(item));
        }

        foreach (var item in fed.Synchronizations) {
            merged.Synchronizations.Add(CloneSynchronization(item));
        }

        foreach (var item in fed.UpdateRates) {
            merged.UpdateRates.Add(CloneUpdateRate(item));
        }

        foreach (var item in fed.Switches) {
            merged.Switches.Add(CloneSwitch(item));
        }

        foreach (var item in fed.Tags) {
            merged.Tags.Add(CloneTag(item));
        }

        foreach (var note in fed.Notes) {
            merged.Notes.Add(CloneNote(note));
        }

        return merged;
    }

    internal static FomRoutingSpace CloneRoutingSpace(FomRoutingSpace source) {
        var clone = new FomRoutingSpace {
            Name = source.Name,
            QualifiedName = source.QualifiedName,
            Semantics = source.Semantics,
            Notes = source.Notes,
        };
        clone.Dimensions.AddRange(source.Dimensions);
        return clone;
    }

    internal static FomDimension CloneDimension(FomDimension source) => new() {
        Name = source.Name,
        QualifiedName = source.QualifiedName,
        Semantics = source.Semantics,
        Notes = source.Notes,
        DataType = source.DataType,
        UpperBound = source.UpperBound,
        Normalization = source.Normalization,
        Value = source.Value,
    };

    internal static FomTransportation CloneTransportation(FomTransportation source) => new() {
        Name = source.Name,
        QualifiedName = source.QualifiedName,
        Semantics = source.Semantics,
        Notes = source.Notes,
        Reliable = source.Reliable,
    };

    internal static FomSynchronization CloneSynchronization(FomSynchronization source) => new() {
        Name = source.Name,
        QualifiedName = source.QualifiedName,
        Semantics = source.Semantics,
        Notes = source.Notes,
        Capability = source.Capability,
        DataType = source.DataType,
    };

    internal static FomUpdateRate CloneUpdateRate(FomUpdateRate source) => new() {
        Name = source.Name,
        QualifiedName = source.QualifiedName,
        Semantics = source.Semantics,
        Notes = source.Notes,
        Rate = source.Rate,
    };

    internal static FomSwitch CloneSwitch(FomSwitch source) => new() {
        Name = source.Name,
        QualifiedName = source.QualifiedName,
        Semantics = source.Semantics,
        Notes = source.Notes,
        IsEnabled = source.IsEnabled,
        ResignSwitch = source.ResignSwitch,
    };

    internal static FomTag CloneTag(FomTag source) => new() {
        Name = source.Name,
        QualifiedName = source.QualifiedName,
        Semantics = source.Semantics,
        Notes = source.Notes,
        DataType = source.DataType,
    };

    internal static FomObjectClass CloneObjectClass(FomObjectClass source, FomObjectClass? parent) {
        var clone = new FomObjectClass {
            Name = source.Name,
            QualifiedName = source.QualifiedName,
            Semantics = source.Semantics,
            Notes = source.Notes,
            Sharing = source.Sharing,
            Parent = parent,
        };

        foreach (var attribute in source.Attributes) {
            clone.Attributes.Add(CloneAttribute(attribute));
        }

        foreach (var child in source.Children) {
            clone.Children.Add(CloneObjectClass(child, clone));
        }

        return clone;
    }

    internal static FomAttribute CloneAttribute(FomAttribute source) {
        var clone = new FomAttribute {
            Name = source.Name,
            QualifiedName = source.QualifiedName,
            Semantics = source.Semantics,
            Notes = source.Notes,
            DataType = source.DataType,
            UpdateType = source.UpdateType,
            UpdateCondition = source.UpdateCondition,
            Ownership = source.Ownership,
            Sharing = source.Sharing,
            Transportation = source.Transportation,
            Order = source.Order,
            RoutingSpace = source.RoutingSpace,
            CardinalityText = source.CardinalityText,
            Units = source.Units,
            Resolution = source.Resolution,
            Accuracy = source.Accuracy,
            AccuracyCondition = source.AccuracyCondition,
        };

        clone.Dimensions.AddRange(source.Dimensions);
        return clone;
    }

    internal static FomInteractionClass CloneInteractionClass(FomInteractionClass source, FomInteractionClass? parent) {
        var clone = new FomInteractionClass {
            Name = source.Name,
            QualifiedName = source.QualifiedName,
            Semantics = source.Semantics,
            Notes = source.Notes,
            Sharing = source.Sharing,
            Transportation = source.Transportation,
            Order = source.Order,
            RoutingSpace = source.RoutingSpace,
            Parent = parent,
        };

        clone.Dimensions.AddRange(source.Dimensions);

        foreach (var parameter in source.Parameters) {
            clone.Parameters.Add(CloneParameter(parameter));
        }

        foreach (var child in source.Children) {
            clone.Children.Add(CloneInteractionClass(child, clone));
        }

        return clone;
    }

    internal static FomParameter CloneParameter(FomParameter source) => new() {
        Name = source.Name,
        QualifiedName = source.QualifiedName,
        Semantics = source.Semantics,
        Notes = source.Notes,
        DataType = source.DataType,
        CardinalityText = source.CardinalityText,
        Units = source.Units,
        Resolution = source.Resolution,
        Accuracy = source.Accuracy,
        AccuracyCondition = source.AccuracyCondition,
    };

    internal static FomTime CloneTime(FomTime source) => new() {
        TimeStampDataType = source.TimeStampDataType,
        TimeStampSemantics = source.TimeStampSemantics,
        LookaheadDataType = source.LookaheadDataType,
        LookaheadSemantics = source.LookaheadSemantics,
    };

    internal static FomNote CloneNote(FomNote source) => new() {
        Name = source.Name,
        QualifiedName = source.QualifiedName,
        Semantics = source.Semantics,
        Notes = source.Notes,
        Label = source.Label,
        Text = source.Text,
    };

    internal static BasicDataType CloneBasic(BasicDataType source) => new() {
        Name = source.Name,
        QualifiedName = source.QualifiedName,
        Semantics = source.Semantics,
        Notes = source.Notes,
        Size = source.Size,
        Interpretation = source.Interpretation,
        Endian = source.Endian,
        Encoding = source.Encoding,
    };

    internal static SimpleDataType CloneSimple(SimpleDataType source) => new() {
        Name = source.Name,
        QualifiedName = source.QualifiedName,
        Semantics = source.Semantics,
        Notes = source.Notes,
        Representation = source.Representation,
        Units = source.Units,
        Resolution = source.Resolution,
        Accuracy = source.Accuracy,
    };

    internal static EnumeratedDataType CloneEnumerated(EnumeratedDataType source) {
        var clone = new EnumeratedDataType {
            Name = source.Name,
            QualifiedName = source.QualifiedName,
            Semantics = source.Semantics,
            Notes = source.Notes,
            Representation = source.Representation,
        };

        foreach (var enumerator in source.Enumerators) {
            clone.Enumerators.Add(new EnumeratorValue {
                Name = enumerator.Name,
                QualifiedName = enumerator.QualifiedName,
                Semantics = enumerator.Semantics,
                Notes = enumerator.Notes,
                Values = enumerator.Values,
                HasComputedValues = enumerator.HasComputedValues,
            });
        }

        return clone;
    }

    internal static ArrayDataType CloneArray(ArrayDataType source) => new() {
        Name = source.Name,
        QualifiedName = source.QualifiedName,
        Semantics = source.Semantics,
        Notes = source.Notes,
        DataType = source.DataType,
        CardinalityText = source.CardinalityText,
        Encoding = source.Encoding,
    };

    internal static FixedRecordDataType CloneFixedRecord(FixedRecordDataType source) {
        var clone = new FixedRecordDataType {
            Name = source.Name,
            QualifiedName = source.QualifiedName,
            Semantics = source.Semantics,
            Notes = source.Notes,
            Encoding = source.Encoding,
            Include = source.Include,
        };

        foreach (var field in source.Fields) {
            clone.Fields.Add(new RecordField {
                Name = field.Name,
                QualifiedName = field.QualifiedName,
                Semantics = field.Semantics,
                Notes = field.Notes,
                DataType = field.DataType,
                CardinalityText = field.CardinalityText,
                Units = field.Units,
                Resolution = field.Resolution,
                Accuracy = field.Accuracy,
                AccuracyCondition = field.AccuracyCondition,
            });
        }

        return clone;
    }

    internal static VariantRecordDataType CloneVariantRecord(VariantRecordDataType source) {
        var clone = new VariantRecordDataType {
            Name = source.Name,
            QualifiedName = source.QualifiedName,
            Semantics = source.Semantics,
            Notes = source.Notes,
            Discriminant = source.Discriminant,
            DataType = source.DataType,
            Encoding = source.Encoding,
        };

        foreach (var alternative in source.Alternatives) {
            clone.Alternatives.Add(new VariantAlternative {
                Name = alternative.Name,
                QualifiedName = alternative.QualifiedName,
                Semantics = alternative.Semantics,
                Notes = alternative.Notes,
                Enumerator = alternative.Enumerator,
                DataType = alternative.DataType,
            });
        }

        return clone;
    }
}
