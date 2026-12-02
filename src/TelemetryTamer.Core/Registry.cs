using System.Globalization;

namespace TelemetryTamer.Core;

/// <summary>Registry root. The catalog only ever needs these two.</summary>
public enum RegHive : byte { LocalMachine, CurrentUser }

/// <summary>Registry view on 64-bit Windows. <see cref="Wow32"/> is the WOW6432Node view.</summary>
public enum RegView : byte { Native, Wow32 }

/// <summary>A single registry value: hive, key, value name and view.</summary>
public readonly record struct RegPath(RegHive Hive, string Key, string Name, RegView View = RegView.Native)
{
    public string HiveName => Hive == RegHive.LocalMachine ? "HKLM" : "HKCU";

    public string KeyDisplay => HiveName + "\\" + Key;

    public override string ToString() => KeyDisplay + "\\" + (Name.Length == 0 ? "(Default)" : Name);

    /// <summary>
    /// True when the value lives under one of the two policy roots. In HKCU these are
    /// writable by administrators only, so a per-user policy still needs elevation.
    /// </summary>
    public bool IsUnderPolicyRoot =>
        Key.StartsWith(@"Software\Policies\", StringComparison.OrdinalIgnoreCase) ||
        Key.StartsWith(@"Software\Microsoft\Windows\CurrentVersion\Policies\", StringComparison.OrdinalIgnoreCase);

    public bool NeedsAdminToWrite => Hive == RegHive.LocalMachine || IsUnderPolicyRoot;

    /// <summary>Stable text form used as a backup key and for allow-list comparison.</summary>
    public string ToTargetId() =>
        string.Concat("reg|", HiveName, "|", View == RegView.Native ? "N" : "W", "|", Key, "|", Name);
}

public enum RegKind : byte { Dword, Qword, String, ExpandString, MultiString, Binary, Other }

/// <summary>
/// Registry data in a form the engine can compare and round-trip.
/// Numbers use <see cref="Number"/>; strings use <see cref="Text"/>; multi-strings are joined with
/// '\0' in <see cref="Text"/>; binary is upper-case hex in <see cref="Text"/>.
/// </summary>
public readonly record struct RegData(RegKind Kind, long Number, string Text)
{
    public static RegData Dword(long value) => new(RegKind.Dword, value, "");
    public static RegData Qword(long value) => new(RegKind.Qword, value, "");
    public static RegData Sz(string value) => new(RegKind.String, 0, value);

    public bool IsNumber => Kind is RegKind.Dword or RegKind.Qword;
    public bool IsText => Kind is RegKind.String or RegKind.ExpandString;

    public string Display => Kind switch
    {
        RegKind.Dword => Number.ToString(CultureInfo.InvariantCulture) + " (DWORD)",
        RegKind.Qword => Number.ToString(CultureInfo.InvariantCulture) + " (QWORD)",
        RegKind.String or RegKind.ExpandString => "\"" + Text + "\"",
        RegKind.MultiString => "[" + Text.Replace("\0", ", ") + "]",
        RegKind.Binary => "(binary, " + (Text.Length / 2).ToString(CultureInfo.InvariantCulture) + " bytes)",
        _ => "(unsupported type)",
    };

    /// <summary>Compact text encoding used by the backup store.</summary>
    public string Encode() => Kind switch
    {
        RegKind.Dword => "dword:" + Number.ToString(CultureInfo.InvariantCulture),
        RegKind.Qword => "qword:" + Number.ToString(CultureInfo.InvariantCulture),
        RegKind.String => "sz:" + Text,
        RegKind.ExpandString => "expand:" + Text,
        RegKind.MultiString => "multi:" + Text.Replace("\0", "\u001F"),
        RegKind.Binary => "hex:" + Text,
        _ => "other:",
    };

    public static bool TryDecode(string encoded, out RegData data)
    {
        data = default;
        int colon = encoded.IndexOf(':');
        if (colon <= 0) return false;
        string tag = encoded[..colon];
        string rest = encoded[(colon + 1)..];
        switch (tag)
        {
            case "dword" when long.TryParse(rest, NumberStyles.Integer, CultureInfo.InvariantCulture, out long d)
                              && d is >= 0 and <= uint.MaxValue:
                data = Dword(d);
                return true;
            case "qword" when long.TryParse(rest, NumberStyles.Integer, CultureInfo.InvariantCulture, out long q):
                data = Qword(q);
                return true;
            case "sz":
                data = new RegData(RegKind.String, 0, rest);
                return true;
            case "expand":
                data = new RegData(RegKind.ExpandString, 0, rest);
                return true;
            case "multi":
                data = new RegData(RegKind.MultiString, 0, rest.Replace("\u001F", "\0"));
                return true;
            case "hex" when rest.Length % 2 == 0 && IsHex(rest):
                data = new RegData(RegKind.Binary, 0, rest);
                return true;
            default:
                return false;
        }
    }

    private static bool IsHex(string s)
    {
        foreach (char c in s)
        {
            if (!char.IsAsciiHexDigit(c)) return false;
        }
        return true;
    }
}

public enum ReadState : byte { Found, Missing, AccessDenied, Error }

/// <summary>Outcome of reading one registry value.</summary>
public readonly record struct RegRead(ReadState State, RegData Data)
{
    public static readonly RegRead Missing = new(ReadState.Missing, default);
    public static readonly RegRead Denied = new(ReadState.AccessDenied, default);
    public static readonly RegRead Failed = new(ReadState.Error, default);
    public static RegRead Found(RegData data) => new(ReadState.Found, data);
}
