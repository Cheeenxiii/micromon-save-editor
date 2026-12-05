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
    /// Splits a total into pieces written with "%f", as Treasure startWith: does (value / 10 each). The last piece
    /// absorbs any float rounding so the game's truncated sum comes back to exactly the value.
    /// </summary>
    public static string[] SplitPieces(int value)
    {
        value = Math.Clamp(value, 0, MaxMoney);
        var pieces = new float[PieceCount];
        for (int i = 0; i < PieceCount; i++)
            pieces[i] = value / 10f;
        var text = pieces.Select(Format).ToArray();
        if (SumPieces(text) == value)
            return text;
        // Put the rounding error in the last piece, half a unit above the target so truncation lands on it.
        float rest = 0f;
        for (int i = 0; i < PieceCount - 1; i++)
            rest += ParsePiece(text[i]);
        text[PieceCount - 1] = Format(value - rest + 0.5f);
        if (SumPieces(text) == value)
            return text;
        throw new InvalidOperationException($"Cannot split {value} into pieces.");
    }

    static string Format(float f) => ((double)f).ToString("F6", CultureInfo.InvariantCulture);
}
