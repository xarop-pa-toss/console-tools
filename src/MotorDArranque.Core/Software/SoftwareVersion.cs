using System.Globalization;
using System.Numerics;
using System.Text.Json.Serialization;

namespace MotorDArranque.Core.Software;

/// <summary>
/// Tolerant software version value shared by inventory, manifests and reconcile logic.
/// </summary>
/// <remarks>
/// Winget and Windows installers do not emit a single version format, so parsing never throws:
/// <list type="bullet">
/// <item><description><b>Unknown</b>: null, empty, whitespace or the literal <c>"Unknown"</c>.
/// <see cref="IsKnown"/> is false and <see cref="Unknown"/> sorts below every known version.</description></item>
/// <item><description><b>Numeric</b>: a dotted numeric core (<c>1.2.3.4</c>, <c>2024.05</c>) with an optional
/// SemVer-style prerelease suffix (<c>-beta.2</c>). Numeric segments are compared numerically and
/// missing segments are treated as zero, so <c>1.2</c> equals <c>1.2.0</c>. Build metadata (<c>+abc</c>) is
/// ignored. A prerelease sorts before the same release (<c>1.0-beta &lt; 1.0</c>).</description></item>
/// <item><description><b>Text</b>: anything else (<c>latest</c>, <c>v1.2.3</c>); compared case-insensitively
/// and ordered below numeric versions so ordering stays total and deterministic.</description></item>
/// </list>
/// Equality, hashing and ordering are consistent: <c>CompareTo</c> returns 0 exactly when values are equal.
/// </remarks>
[JsonConverter(typeof(SoftwareVersionJsonConverter))]
public sealed class SoftwareVersion : IComparable<SoftwareVersion>, IComparable, IEquatable<SoftwareVersion>
{
    private enum VersionKind
    {
        Unknown = 0,
        Text = 1,
        Numeric = 2,
    }

    private readonly VersionKind _kind;
    private readonly BigInteger[] _numbers;
    private readonly string[] _prerelease;

    /// <summary>Sentinel for versions that are absent or explicitly <c>"Unknown"</c>.</summary>
    public static SoftwareVersion Unknown { get; } = new("Unknown", VersionKind.Unknown, [], []);

    private SoftwareVersion(string raw, VersionKind kind, BigInteger[] numbers, string[] prerelease)
    {
        Raw = raw;
        _kind = kind;
        _numbers = numbers;
        _prerelease = prerelease;
    }

    /// <summary>The original text, trimmed (for <see cref="Unknown"/>, the literal <c>"Unknown"</c>).</summary>
    public string Raw { get; }

    /// <summary>False only for <see cref="Unknown"/> values.</summary>
    public bool IsKnown => _kind != VersionKind.Unknown;

    /// <summary>True when a numeric version carries a prerelease suffix (for example <c>-rc.1</c>).</summary>
    public bool IsPrerelease => _prerelease.Length > 0;

    /// <summary>
    /// Parses <paramref name="raw"/> tolerantly. Never throws: null, empty, whitespace and <c>"Unknown"</c>
    /// map to <see cref="Unknown"/>; non-numeric text maps to a text version; anything else is parsed as a
    /// numeric version.
    /// </summary>
    public static SoftwareVersion Parse(string? raw)
    {
        var trimmed = raw?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
        {
            return Unknown;
        }

        var core = trimmed;
        int plusIndex = core.IndexOf('+');
        if (plusIndex >= 0)
        {
            core = core[..plusIndex];
        }

        string[] prerelease = [];
        int dashIndex = core.IndexOf('-');
        if (dashIndex >= 0)
        {
            var prereleaseText = core[(dashIndex + 1)..];
            core = core[..dashIndex];
            if (prereleaseText.Length > 0)
            {
                prerelease = prereleaseText.Split('.', StringSplitOptions.RemoveEmptyEntries);
            }
        }

        var segments = core.Split('.');
        var numbers = new BigInteger[segments.Length];
        bool numeric = core.Length > 0;
        for (int i = 0; i < segments.Length && numeric; i++)
        {
            var segment = segments[i];
            if (!IsAsciiDigits(segment))
            {
                numeric = false;
                break;
            }

            numbers[i] = BigInteger.Parse(segment, NumberStyles.None, CultureInfo.InvariantCulture);
        }

        if (numeric)
        {
            return new SoftwareVersion(trimmed, VersionKind.Numeric, TrimTrailingZeros(numbers), prerelease);
        }

        return new SoftwareVersion(trimmed, VersionKind.Text, [], []);
    }

    /// <summary>
    /// True when this version is known, <paramref name="other"/> is known, and this version sorts strictly
    /// above it. Returns false when either side is <see cref="Unknown"/>: an unknown version can never
    /// justify an upgrade.
    /// </summary>
    public bool IsNewerThan(SoftwareVersion? other)
        => other is not null && IsKnown && other.IsKnown && CompareTo(other) > 0;

    public int CompareTo(SoftwareVersion? other)
    {
        if (ReferenceEquals(this, other))
        {
            return 0;
        }

        if (other is null)
        {
            return 1;
        }

        int kindOrder = _kind.CompareTo(other._kind);
        if (kindOrder != 0)
        {
            return kindOrder;
        }

        switch (_kind)
        {
            case VersionKind.Unknown:
                return 0;

            case VersionKind.Text:
                return string.Compare(Raw, other.Raw, StringComparison.OrdinalIgnoreCase);

            default:
                int maxLength = Math.Max(_numbers.Length, other._numbers.Length);
                for (int i = 0; i < maxLength; i++)
                {
                    var left = i < _numbers.Length ? _numbers[i] : BigInteger.Zero;
                    var right = i < other._numbers.Length ? other._numbers[i] : BigInteger.Zero;
                    int comparison = left.CompareTo(right);
                    if (comparison != 0)
                    {
                        return comparison;
                    }
                }

                if (_prerelease.Length == 0 && other._prerelease.Length == 0)
                {
                    return 0;
                }

                if (_prerelease.Length == 0)
                {
                    return 1;
                }

                if (other._prerelease.Length == 0)
                {
                    return -1;
                }

                int common = Math.Min(_prerelease.Length, other._prerelease.Length);
                for (int i = 0; i < common; i++)
                {
                    int comparison = ComparePrereleaseIdentifier(_prerelease[i], other._prerelease[i]);
                    if (comparison != 0)
                    {
                        return comparison;
                    }
                }

                return _prerelease.Length.CompareTo(other._prerelease.Length);
        }
    }

    int IComparable.CompareTo(object? obj)
    {
        if (obj is null)
        {
            return 1;
        }

        if (obj is SoftwareVersion other)
        {
            return CompareTo(other);
        }

        throw new ArgumentException($"Object must be of type {nameof(SoftwareVersion)}.", nameof(obj));
    }

    public bool Equals(SoftwareVersion? other) => other is not null && CompareTo(other) == 0;

    public override bool Equals(object? obj) => obj is SoftwareVersion other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_kind);
        switch (_kind)
        {
            case VersionKind.Text:
                hash.Add(Raw, StringComparer.OrdinalIgnoreCase);
                break;

            case VersionKind.Numeric:
                foreach (var number in _numbers)
                {
                    hash.Add(number);
                }

                foreach (var identifier in _prerelease)
                {
                    if (IsAsciiDigits(identifier))
                    {
                        hash.Add(BigInteger.Parse(identifier, NumberStyles.None, CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        hash.Add(identifier, StringComparer.OrdinalIgnoreCase);
                    }
                }

                break;
        }

        return hash.ToHashCode();
    }

    public override string ToString() => Raw;

    public static bool operator <(SoftwareVersion? left, SoftwareVersion? right) => Compare(left, right) < 0;

    public static bool operator >(SoftwareVersion? left, SoftwareVersion? right) => Compare(left, right) > 0;

    public static bool operator <=(SoftwareVersion? left, SoftwareVersion? right) => Compare(left, right) <= 0;

    public static bool operator >=(SoftwareVersion? left, SoftwareVersion? right) => Compare(left, right) >= 0;

    public static bool operator ==(SoftwareVersion? left, SoftwareVersion? right) => Compare(left, right) == 0;

    public static bool operator !=(SoftwareVersion? left, SoftwareVersion? right) => Compare(left, right) != 0;

    private static int Compare(SoftwareVersion? left, SoftwareVersion? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null)
        {
            return -1;
        }

        if (right is null)
        {
            return 1;
        }

        return left.CompareTo(right);
    }

    private static bool IsAsciiDigits(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (c is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    private static BigInteger[] TrimTrailingZeros(BigInteger[] numbers)
    {
        int length = numbers.Length;
        while (length > 0 && numbers[length - 1].IsZero)
        {
            length--;
        }

        if (length == numbers.Length)
        {
            return numbers;
        }

        var trimmed = new BigInteger[length];
        Array.Copy(numbers, trimmed, length);
        return trimmed;
    }

    private static int ComparePrereleaseIdentifier(string left, string right)
    {
        bool leftNumeric = IsAsciiDigits(left);
        bool rightNumeric = IsAsciiDigits(right);
        if (leftNumeric && rightNumeric)
        {
            return BigInteger.Parse(left, NumberStyles.None, CultureInfo.InvariantCulture)
                .CompareTo(BigInteger.Parse(right, NumberStyles.None, CultureInfo.InvariantCulture));
        }

        if (leftNumeric)
        {
            return -1;
        }

        if (rightNumeric)
        {
            return 1;
        }

        return string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
    }
}
