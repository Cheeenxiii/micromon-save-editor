using System.Globalization;
using Claunia.PropertyList;

namespace MicromonSave.Core.Plist;

/// <summary>
/// Typed access to plist nodes. The game stores the same field as an integer in one save and a real in another
/// (cocos2d's NSNumber round-trips), and some numbers as strings, so reads accept any of them and writes keep the
/// type already there.
/// </summary>
public static class PlistExtensions
{
    public static NSObject? Get(this NSDictionary d, string key) => d.TryGetValue(key, out var v) ? v : null;

    public static NSDictionary? Dict(this NSDictionary d, string key) => d.Get(key) as NSDictionary;

    public static NSArray? Array(this NSDictionary d, string key) => d.Get(key) as NSArray;

    public static NSArray EnsureArray(this NSDictionary d, string key)
    {
        if (d.Get(key) is NSArray a)
            return a;
        a = new NSArray();
        d[key] = a;
        return a;
    }

    public static string Str(this NSDictionary d, string key, string fallback = "") => AsString(d.Get(key), fallback);

    public static double Num(this NSDictionary d, string key, double fallback = 0) => AsDouble(d.Get(key), fallback);

    /// <summary>Integer value, truncated like Value::asInt on a real.</summary>
    public static int Int(this NSDictionary d, string key, int fallback = 0) => (int)AsDouble(d.Get(key), fallback);

    public static bool Bool(this NSDictionary d, string key) => d.Get(key) switch
    {
        NSNumber n => n.isBoolean() ? n.ToBool() : n.ToDouble() != 0,
        NSString s => IsYes(s.Content),
        _ => false,
    };

    public static bool IsYes(string s) =>
        s.Equals("YES", StringComparison.OrdinalIgnoreCase) || s.Equals("true", StringComparison.OrdinalIgnoreCase) ||
        s == "1";

    public static string AsString(NSObject? o, string fallback = "") => o switch
    {
        NSString s => s.Content,
        NSNumber n => n.isReal() ? n.ToDouble().ToString(CultureInfo.InvariantCulture) : n.ToString(),
        _ => fallback,
    };

    public static double AsDouble(NSObject? o, double fallback = 0) => o switch
    {
        NSNumber n => n.isBoolean() ? (n.ToBool() ? 1 : 0) : n.ToDouble(),
        NSString s => ParseLeadingNumber(s.Content),
        _ => fallback,
    };

    /// <summary>atof: the longest numeric prefix, 0 when there is none.</summary>
    public static double ParseLeadingNumber(string s)
    {
        s = s.TrimStart();
        int end = 0;
        while (end < s.Length && (char.IsDigit(s[end]) || s[end] is '.' or '-' or '+' or 'e' or 'E'))
            end++;
        for (; end > 0; end--)
            if (double.TryParse(s.AsSpan(0, end), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                return v;
        return 0;
    }

    /// <summary>Sets a number, keeping the node's current type (integer, real or numeric string).</summary>
    public static void SetNum(this NSDictionary d, string key, double value)
    {
        d[key] = d.Get(key) switch
        {
            NSNumber n when n.isReal() => new NSNumber(value),
            NSNumber => new NSNumber((long)value),
            NSString => new NSString(FormatNumber(value)),
            _ => value == Math.Floor(value) ? new NSNumber((long)value) : new NSNumber(value),
        };
    }

    public static void SetStr(this NSDictionary d, string key, string value) => d[key] = new NSString(value);

    public static void SetBool(this NSDictionary d, string key, bool value) => d[key] = new NSNumber(value);

    public static string FormatNumber(double v) =>
        v == Math.Floor(v) ? ((long)v).ToString(CultureInfo.InvariantCulture) : v.ToString(CultureInfo.InvariantCulture);

    public static IEnumerable<string> Strings(this NSArray? a) =>
        a is null ? [] : a.Select(o => AsString(o));

    public static NSObject DeepCopy(NSObject o) => o switch
    {
        NSDictionary d => CopyDict(d),
        NSArray a => new NSArray(a.Select(DeepCopy).ToArray()),
        _ => o,
    };

    static NSDictionary CopyDict(NSDictionary d)
    {
        var c = new NSDictionary();
        foreach (var (k, v) in d)
            c[k] = DeepCopy(v);
        return c;
    }
}
