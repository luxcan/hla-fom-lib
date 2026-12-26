using System;
using Lxn.Hla.Fom.Wire.Internal;
using Xunit;

namespace Lxn.Hla.Fom.Wire.Tests;

public class GuardTests {
    [Fact]
    public void NotNull_WithAValue_DoesNotThrow() {
        var value = new object();

        Guard.NotNull(value);
    }

    [Fact]
    public void NotNull_WithNull_ThrowsNamingTheArgument() {
        string? document = null;

        var exception = Assert.Throws<ArgumentNullException>(() => Guard.NotNull(document));

        Assert.Equal("document", exception.ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    public void NotNegative_WithZeroOrMore_DoesNotThrow(int count) {
        Guard.NotNegative(count);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void NotNegative_BelowZero_ThrowsNamingTheArgument(int count) {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => Guard.NotNegative(count));

        Assert.Equal("count", exception.ParamName);
        Assert.Equal(count, exception.ActualValue);
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(1, 3)]
    [InlineData(4, 0)]
    [InlineData(0, 0)]
    [InlineData(2, 1)]
    public void WithinBuffer_RangeInsideTheBuffer_DoesNotThrow(int offset, int count) {
        Guard.WithinBuffer(new byte[4], offset, count);
    }

    [Fact]
    public void WithinBuffer_EmptyRangeOfAnEmptyBuffer_DoesNotThrow() {
        Guard.WithinBuffer(Array.Empty<byte>(), 0, 0);
    }

    [Fact]
    public void WithinBuffer_NullBuffer_ThrowsArgumentNullForTheBuffer() {
        var exception = Assert.Throws<ArgumentNullException>(() => Guard.WithinBuffer(null, 0, 0));

        Assert.Equal("buffer", exception.ParamName);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(5, 0)]
    [InlineData(int.MinValue, 0)]
    [InlineData(int.MaxValue, 0)]
    public void WithinBuffer_OffsetOutsideTheBuffer_ThrowsForTheOffset(int offset, int count) {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => Guard.WithinBuffer(new byte[4], offset, count));

        Assert.Equal("offset", exception.ParamName);
    }

    [Theory]
    [InlineData(0, -1)]
    [InlineData(0, 5)]
    [InlineData(3, 2)]
    [InlineData(4, 1)]
    [InlineData(1, int.MaxValue)]
    public void WithinBuffer_CountPastTheEndOrNegative_ThrowsForTheCount(int offset, int count) {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => Guard.WithinBuffer(new byte[4], offset, count));

        Assert.Equal("count", exception.ParamName);
    }
}
