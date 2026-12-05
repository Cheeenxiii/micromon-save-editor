using System.Text;
using Claunia.PropertyList;

namespace MicromonSave.Core.GameFiles;

/// <summary>
/// Turns an NSKeyedArchiver plist back into plain dictionaries, arrays and values. The game's *_SYSTEM data files
/// are archives of {"CORE": {"root": data}}, and some values inside are base64 strings holding another archive.
/// </summary>
public static class KeyedArchive
{
    public static bool IsArchive(NSObject o) =>
        o is NSDictionary d && d.TryGetValue("$archiver", out var a) && a is NSString s && s.Content == "NSKeyedArchiver";

    /// <summary>Decodes an archive, unwraps nested archives and drops the CORE/root wrapping.</summary>
    public static NSObject DecodeGameData(NSDictionary archive)
    {
        var top = Unwrap(Unarchive(archive));
        if (top is NSDictionary d && d.Count == 1 && d.TryGetValue("CORE", out var core))
            top = core;
        if (top is NSDictionary r && r.Count == 1 && r.TryGetValue("root", out var root))
            top = root;
        return top;
    }

    /// <summary>The archive's $top dictionary with every reference resolved.</summary>
    public static NSDictionary Unarchive(NSDictionary archive)
    {
        var objects = (NSArray)archive["$objects"];
        var memo = new Dictionary<int, NSObject>();

        NSObject Res(NSObject v) => v is UID uid ? Obj((int)uid.ToUInt64()) : v;

        NSObject Obj(int i)
        {
            if (memo.TryGetValue(i, out var done))
                return done;
            var o = objects[i];
            if (o is NSString { Content: "$null" })
                return new NSString("");
            if (o is not NSDictionary od || !od.TryGetValue("$class", out var cref))
                return o;
            var cls = (NSDictionary)objects[(int)((UID)cref).ToUInt64()];
            var className = cls.TryGetValue("$classname", out var cn) ? ((NSString)cn).Content : "";
            if (od.TryGetValue("NS.keys", out var keys) && od.TryGetValue("NS.objects", out var vals))
            {
                var d = new NSDictionary();
                memo[i] = d;
                var ka = (NSArray)keys;
                var va = (NSArray)vals;
                for (int k = 0; k < ka.Count; k++)
                    d[Plist.PlistExtensions.AsString(Res(ka[k]))] = Res(va[k]);
                return d;
            }
            if (od.TryGetValue("NS.objects", out var items))
            {
                var a = new NSArray();
                memo[i] = a;
                foreach (var item in (NSArray)items)
                    a.Add(Res(item));
                return a;
            }
            foreach (var key in new[] { "NS.string", "NS.bytes", "NS.time" })
                if (od.TryGetValue(key, out var inner))
                    return inner;
            var obj = new NSDictionary { ["$class"] = new NSString(className) };
            memo[i] = obj;
            foreach (var (k, v) in od)
                if (k != "$class")
                    obj[k] = Res(v);
            return obj;
        }

        var top = new NSDictionary();
        foreach (var (k, v) in (NSDictionary)archive["$top"])
            top[k] = Res(v);
        return top;
    }

    /// <summary>Replaces base64 strings that hold an archive ("YnBsaXN0" is base64 for "bplist").</summary>
    static NSObject Unwrap(NSObject v)
    {
        switch (v)
        {
            case NSString s when s.Content.StartsWith("YnBsaXN0", StringComparison.Ordinal):
                try
                {
                    var inner = Convert.FromBase64String(s.Content);
                    if (Encoding.ASCII.GetString(inner, 0, Math.Min(6, inner.Length)) == "bplist" &&
                        PropertyListParser.Parse(inner) is NSDictionary d && IsArchive(d))
                        return Unwrap(Unarchive(d));
                }
                catch (FormatException)
                {
                }
                return v;
            case NSDictionary d:
                foreach (var k in d.Keys.ToList())
                    d[k] = Unwrap(d[k]);
                return d;
            case NSArray a:
                for (int i = 0; i < a.Count; i++)
                    a[i] = Unwrap(a[i]);
                return a;
            default:
                return v;
        }
    }
}
