using AutoPackages.Abstractions.Metadata;

namespace AutoPackages.Abstractions.Tests;

public class PublicTypeDescriptorTests
{
    [Fact]
    public void FactoryMethods_CreateExpectedDescriptors()
    {
        var str = PublicTypeDescriptor.String(isNullable: true);
        Assert.Equal(PublicTypeIdentifiers.String, str.TypeIdentifier);
        Assert.True(str.IsNullable);

        var num = PublicTypeDescriptor.Integer(isNullable: false);
        Assert.Equal(PublicTypeIdentifiers.Integer, num.TypeIdentifier);
        Assert.False(num.IsNullable);

        var lng = PublicTypeDescriptor.Long();
        Assert.Equal(PublicTypeIdentifiers.Long, lng.TypeIdentifier);

        var dbl = PublicTypeDescriptor.Double();
        Assert.Equal(PublicTypeIdentifiers.Double, dbl.TypeIdentifier);

        var b = PublicTypeDescriptor.Boolean();
        Assert.Equal(PublicTypeIdentifiers.Boolean, b.TypeIdentifier);

        var dt = PublicTypeDescriptor.DateTime();
        Assert.Equal(PublicTypeIdentifiers.DateTime, dt.TypeIdentifier);

        var bin = PublicTypeDescriptor.Binary();
        Assert.Equal(PublicTypeIdentifiers.Binary, bin.TypeIdentifier);

        var obj = PublicTypeDescriptor.Object();
        Assert.Equal(PublicTypeIdentifiers.Object, obj.TypeIdentifier);

        var v = PublicTypeDescriptor.Void();
        Assert.Equal(PublicTypeIdentifiers.Void, v.TypeIdentifier);
        Assert.False(v.IsNullable);
    }

    [Theory]
    [InlineData("string")]
    [InlineData("int")]
    [InlineData("long")]
    [InlineData("double")]
    [InlineData("bool")]
    [InlineData("datetime")]
    [InlineData("bytes")]
    [InlineData("object")]
    [InlineData("void")]
    public void IsKnown_ReturnsTrue_ForStandardTypes(string identifier)
    {
        Assert.True(PublicTypeIdentifiers.IsKnown(identifier));
        Assert.True(PublicTypeIdentifiers.IsKnown(identifier.ToUpperInvariant()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("custom")]
    [InlineData("System.String")]
    public void IsKnown_ReturnsFalse_ForUnknownTypes(string? identifier)
    {
        Assert.False(PublicTypeIdentifiers.IsKnown(identifier));
    }

    [Fact]
    public void FromClrType_MapsStandardTypesCorrectly()
    {
        Assert.Equal(PublicTypeIdentifiers.String, PublicTypeDescriptor.FromClrType(typeof(string)).TypeIdentifier);
        Assert.Equal(PublicTypeIdentifiers.Integer, PublicTypeDescriptor.FromClrType(typeof(int)).TypeIdentifier);
        Assert.Equal(PublicTypeIdentifiers.Long, PublicTypeDescriptor.FromClrType(typeof(long)).TypeIdentifier);
        Assert.Equal(PublicTypeIdentifiers.Double, PublicTypeDescriptor.FromClrType(typeof(double)).TypeIdentifier);
        Assert.Equal(PublicTypeIdentifiers.Boolean, PublicTypeDescriptor.FromClrType(typeof(bool)).TypeIdentifier);
        Assert.Equal(PublicTypeIdentifiers.DateTime, PublicTypeDescriptor.FromClrType(typeof(DateTime)).TypeIdentifier);
        Assert.Equal(PublicTypeIdentifiers.DateTime, PublicTypeDescriptor.FromClrType(typeof(DateTimeOffset)).TypeIdentifier);
        Assert.Equal(PublicTypeIdentifiers.Binary, PublicTypeDescriptor.FromClrType(typeof(byte[])).TypeIdentifier);
        Assert.Equal(PublicTypeIdentifiers.Void, PublicTypeDescriptor.FromClrType(typeof(void)).TypeIdentifier);
        Assert.Equal(PublicTypeIdentifiers.Object, PublicTypeDescriptor.FromClrType(typeof(object)).TypeIdentifier);
    }

    [Fact]
    public void FromClrType_HandlesNullableTypes()
    {
        var nullableInt = PublicTypeDescriptor.FromClrType(typeof(int?));
        Assert.Equal(PublicTypeIdentifiers.Integer, nullableInt.TypeIdentifier);
        Assert.True(nullableInt.IsNullable);

        var nonNullableInt = PublicTypeDescriptor.FromClrType(typeof(int));
        Assert.False(nonNullableInt.IsNullable);
    }

    [Fact]
    public void Constructor_Throws_WhenTypeIdentifierNullOrWhitespace()
    {
        Assert.Throws<ArgumentNullException>(() => new PublicTypeDescriptor(null!));
        Assert.Throws<ArgumentException>(() => new PublicTypeDescriptor(""));
        Assert.Throws<ArgumentException>(() => new PublicTypeDescriptor("   "));
    }
}

