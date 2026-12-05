using System.Globalization;
using System.Text;

namespace MicromonSave.Core.Save;

/// <summary>
/// The game's light obfuscation of money in the save (-[GameData encodeString:times:]). Each round base64-encodes
/// the string and wraps it in two random numbers from 10 to 99. Gold and diamonds are also stored as ten "pieces"
/// (Treasure), and on load the game takes the money from the sum of the pieces, not from the Gold field.
/// </summary>
public static class Taint
{
    public const int PieceCount = 10;

    /// <summary>
    /// The game sums the pieces as 32-bit floats, which stop holding every integer past 2^23, so larger totals
    /// would not come back exactly.
    /// </summary>
    public const int MaxMoney = 8_000_000;

    public static string Encode(string s, int times, Random rng)
    {
        for (; times > 0; times--)
        {
            int a = rng.Next(90) + 10;
            int b = rng.Next(90) + 10;
            s = a.ToString(CultureInfo.InvariantCulture) + Convert.ToBase64String(Encoding.UTF8.GetBytes(s)) +
                b.ToString(CultureInfo.InvariantCulture);
        }
        return s;
    }

    public static string Decode(string s, int times)
    {
        for (; times > 0; times--)
        {
            s = s.Length >= 4 ? s.Substring(2, s.Length - 4) : "";
            try
            {
                s = Encoding.UTF8.GetString(Convert.FromBase64String(s));
            }
            catch (FormatException)
            {
                return "";
            }
        }
        return s;
    }

    /// <summary>A decoded piece as the game reads it: atof, then a float.</summary>
    public static float ParsePiece(string decoded) => (float)Plist.PlistExtensions.ParseLeadingNumber(decoded);

    /// <summary>The game's total: the pieces summed as floats, truncated to an int.</summary>
    public static int SumPieces(IEnumerable<string> decodedPieces)
    {
        float sum = 0f;
        foreach (var p in decodedPieces)
            sum += ParsePiece(p);
        return (int)sum;
    }

    /// <summary>
    /// Splits a total into pieces written with "%f". The game's own split (Treasure startWith:) is value / 10 in
    /// each piece; whole-number pieces are used instead because floats hold them exactly, so the game's truncated
    /// float sum always comes back to the value.
    /// </summary>
    public static string[] SplitPieces(int value)
    {
        value = Math.Clamp(value, 0, MaxMoney);
        int each = value / PieceCount;
        var pieces = new string[PieceCount];
        for (int i = 0; i < PieceCount; i++)
            pieces[i] = Format(i == PieceCount - 1 ? value - each * (PieceCount - 1) : each);
        if (SumPieces(pieces) != value)
            throw new InvalidOperationException($"Cannot split {value} into pieces.");
        return pieces;
    }

    static string Format(float f) => ((double)f).ToString("F6", CultureInfo.InvariantCulture);
}
