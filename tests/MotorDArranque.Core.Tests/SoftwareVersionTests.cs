using System.Text.Json;
using MotorDArranque.Core.Software;

namespace MotorDArranque.Core.Tests;

public class SoftwareVersionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Unknown")]
    [InlineData("unknown")]
    [InlineData("  UNKNOWN  ")]
    public void Parse_UnknownVariants_ReturnUnknownSentinel(string? raw)
    {
        SoftwareVersion version = SoftwareVersion.Parse(raw);

        Assert.Same(SoftwareVersion.Unknown, version);
        Assert.False(version.IsKnown);
        Assert.Equal("Unknown", version.Raw);
    }

    [Fact]
    public void Parse_NumericVersions_CompareNumericallyNotLexically()
    {
        Assert.True(SoftwareVersion.Parse("1.2.10") > SoftwareVersion.Parse("1.2.9"));
        Assert.True(SoftwareVersion.Parse("10.0") > SoftwareVersion.Parse("9.9"));
        Assert.True(SoftwareVersion.Parse("2026.01.05") > SoftwareVersion.Parse("2025.12.31"));
    }

    [Fact]
    public void Parse_NumericVersions_TreatMissingSegmentsAsZero()
    {
        SoftwareVersion shortVersion = SoftwareVersion.Parse("1.2");
        SoftwareVersion longVersion = SoftwareVersion.Parse("1.2.0.0");

        Assert.Equal(0, shortVersion.CompareTo(longVersion));
        Assert.Equal(shortVersion, longVersion);
        Assert.Equal(shortVersion.GetHashCode(), longVersion.GetHashCode());
        Assert.True(shortVersion == longVersion);
        Assert.False(shortVersion != longVersion);
    }

    [Fact]
    public void Parse_NumericVersions_HandleVeryLargeSegments()
    {
        SoftwareVersion newer = SoftwareVersion.Parse("99999999999999999999.1");
        SoftwareVersion older = SoftwareVersion.Parse("99999999999999999998.9");
        SoftwareVersion fourPart = SoftwareVersion.Parse("2026.12.28.1");
        SoftwareVersion threePart = SoftwareVersion.Parse("2026.12.28");

        Assert.True(newer > older);
        Assert.True(fourPart > threePart);
    }

    [Fact]
    public void Parse_Prerelease_SortsBeforeRelease_AndIdentifiersFollowSemVerRules()
    {
        Assert.True(SoftwareVersion.Parse("1.0.0-beta") < SoftwareVersion.Parse("1.0.0"));
        Assert.True(SoftwareVersion.Parse("1.0.0-alpha") < SoftwareVersion.Parse("1.0.0-beta"));
        Assert.True(SoftwareVersion.Parse("1.0.0-beta.2") < SoftwareVersion.Parse("1.0.0-beta.10"));
        Assert.True(SoftwareVersion.Parse("1.0.0-1") < SoftwareVersion.Parse("1.0.0-alpha"));
        Assert.True(SoftwareVersion.Parse("1.0.0-beta") < SoftwareVersion.Parse("1.0.1-beta"));
        Assert.True(SoftwareVersion.Parse("1.0.0-beta").IsPrerelease);
        Assert.False(SoftwareVersion.Parse("1.0.0").IsPrerelease);
    }

    [Fact]
    public void Parse_BuildMetadata_IsIgnoredForComparison()
    {
        SoftwareVersion withMetadata = SoftwareVersion.Parse("1.0.0+build.5");
        SoftwareVersion plain = SoftwareVersion.Parse("1.0.0");

        Assert.Equal(plain, withMetadata);
        Assert.Equal(0, plain.CompareTo(withMetadata));
        Assert.Equal(plain.GetHashCode(), withMetadata.GetHashCode());
        Assert.Equal("1.0.0+build.5", withMetadata.Raw);
        Assert.False(withMetadata.IsPrerelease);
    }

    [Fact]
    public void Parse_NonNumericText_IsComparedCaseInsensitively_AndOrderedBelowNumeric()
    {
        SoftwareVersion latest = SoftwareVersion.Parse("latest");
        SoftwareVersion latestUpper = SoftwareVersion.Parse("LATEST");
        SoftwareVersion numeric = SoftwareVersion.Parse("0.0.1");
        SoftwareVersion leadingV = SoftwareVersion.Parse("v1.2.3");

        Assert.True(latest.IsKnown);
        Assert.Equal(latest, latestUpper);
        Assert.Equal(latest.GetHashCode(), latestUpper.GetHashCode());
        Assert.True(latest < numeric);
        Assert.True(leadingV < numeric);
        Assert.True(numeric > latest);
    }

    [Fact]
    public void Unknown_SortsBelowEverything_AndNeverJustifiesAnUpgrade()
    {
        SoftwareVersion unknown = SoftwareVersion.Unknown;
        SoftwareVersion zero = SoftwareVersion.Parse("0");

        Assert.True(unknown < zero);
        Assert.Equal(0, unknown.CompareTo(SoftwareVersion.Parse("Unknown")));
        Assert.Equal(unknown, SoftwareVersion.Parse("unknown"));

        Assert.False(SoftwareVersion.Parse("1.0").IsNewerThan(unknown));
        Assert.False(unknown.IsNewerThan(SoftwareVersion.Parse("1.0")));
        Assert.False(SoftwareVersion.Parse("1.0").IsNewerThan(SoftwareVersion.Parse("1.0.0")));
        Assert.False(SoftwareVersion.Parse("1.0").IsNewerThan(null));
        Assert.True(SoftwareVersion.Parse("2.0").IsNewerThan(SoftwareVersion.Parse("1.0")));
        Assert.True(SoftwareVersion.Parse("1.0").IsNewerThan(SoftwareVersion.Parse("1.0-beta")));
    }

    [Fact]
    public void Operators_AndUntypedCompare_HandleNullsAndOrdering()
    {
        SoftwareVersion one = SoftwareVersion.Parse("1.2.3");
        SoftwareVersion two = SoftwareVersion.Parse("1.2.4");

        Assert.True(one < two);
        Assert.True(two > one);
        Assert.True(one <= two);
        Assert.True(one <= SoftwareVersion.Parse("1.2.3"));
        Assert.True(two >= one);
        Assert.True(one != two);
        Assert.True((SoftwareVersion?)null < one);
        Assert.True(one > (SoftwareVersion?)null);
        Assert.False((SoftwareVersion?)null > one);
        Assert.True(one != (SoftwareVersion?)null);

        Assert.True(((IComparable)one).CompareTo(two) < 0);
        Assert.Equal(1, ((IComparable)one).CompareTo(null));
        Assert.Throws<ArgumentException>(() => ((IComparable)one).CompareTo("1.2.3"));
    }

    [Fact]
    public void Ordering_IsConsistentWithEquality_AcrossMixedKinds()
    {
        SoftwareVersion[] versions =
        [
            SoftwareVersion.Parse("1.2.10"),
            SoftwareVersion.Unknown,
            SoftwareVersion.Parse("latest"),
            SoftwareVersion.Parse("1.2.9"),
            SoftwareVersion.Parse("1.2"),
            SoftwareVersion.Parse("kiosk"),
            SoftwareVersion.Parse("1.2-beta"),
            SoftwareVersion.Parse("1.2.0"),
        ];

        var sorted = versions.OrderBy(v => v).ToList();

        Assert.Same(SoftwareVersion.Unknown, sorted[0]);
        Assert.Equal(SoftwareVersion.Parse("kiosk"), sorted[1]);
        Assert.Equal(SoftwareVersion.Parse("latest"), sorted[2]);
        Assert.Equal(SoftwareVersion.Parse("1.2-beta"), sorted[3]);
        Assert.Equal(SoftwareVersion.Parse("1.2"), sorted[4]);
        Assert.Equal(SoftwareVersion.Parse("1.2.0"), sorted[5]);
        Assert.Equal(SoftwareVersion.Parse("1.2.9"), sorted[6]);
        Assert.Equal(SoftwareVersion.Parse("1.2.10"), sorted[7]);
        for (int i = 0; i < sorted.Count - 1; i++)
        {
            Assert.True(sorted[i] <= sorted[i + 1]);
        }
    }

    [Fact]
    public void ToString_ReturnsRawValue()
    {
        Assert.Equal("3.5.2-rc.1", SoftwareVersion.Parse(" 3.5.2-rc.1 ").ToString());
        Assert.Equal("Unknown", SoftwareVersion.Unknown.ToString());
    }

    [Fact]
    public void Json_SerializesAsRawString_AndDeserializesTolerantly()
    {
        SoftwareVersion prerelease = SoftwareVersion.Parse("1.2.3-beta");

        Assert.Equal("\"1.2.3-beta\"", JsonSerializer.Serialize(prerelease));
        Assert.Equal(prerelease, JsonSerializer.Deserialize<SoftwareVersion>("\"1.2.3-beta\""));

        SoftwareVersion? unknown = JsonSerializer.Deserialize<SoftwareVersion>("\"Unknown\"");
        Assert.NotNull(unknown);
        Assert.False(unknown!.IsKnown);

        SoftwareVersion? numericToken = JsonSerializer.Deserialize<SoftwareVersion>("2.5");
        Assert.NotNull(numericToken);
        Assert.Equal("2.5", numericToken!.Raw);

        Assert.Null(JsonSerializer.Deserialize<SoftwareVersion>("null"));
        Assert.Equal("null", JsonSerializer.Serialize<SoftwareVersion?>(null));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SoftwareVersion>("true"));
    }
}
