using System.Globalization;
using System.Text.RegularExpressions;

namespace IconOrganizer.Core;

/// <summary>Works out sums such as "12 * (3 + 4)" typed in the launcher.</summary>
public static class Sum
{
    /// <summary>The answer, or null when the text isn't a sum. A number alone isn't one.</summary>
    public static string? Solve(string text, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        if (Regex.IsMatch(text, @"\d\s+\d")) return null;  // two numbers next to each other
        var reader = new Reader(text.Replace('×', '*').Replace('÷', '/').Replace('−', '-').Replace(" ", ""), culture.NumberFormat.NumberDecimalSeparator == ",");
        if (reader.Text.Length is 0 or > 200 || reader.All() is not { } value || !reader.Worked || double.IsNaN(value) || double.IsInfinity(value)) return null;
        // Twelve digits hide the rounding of sums such as 0.1 + 0.2.
        return double.Parse(value.ToString("G12", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture).ToString("0.############", culture);
    }

    sealed class Reader(string text, bool commaIsPoint)
    {
        int _at, _depth;
        public string Text => text;
        /// <summary>There was something to work out.</summary>
        public bool Worked { get; private set; }

        public double? All() => Plus() is { } v && _at == text.Length ? v : null;

        bool Next(char c)
        {
            if (_at >= text.Length || char.ToLowerInvariant(text[_at]) != c) return false;
            _at++;
            return true;
        }

        double? Plus()
        {
            var left = Times();
            while (left is not null)
                if (Next('+')) (left, Worked) = (left + Times(), true);
                else if (Next('-')) (left, Worked) = (left - Times(), true);
                else break;
            return left;
        }

        double? Times()
        {
            var left = Signed();
            while (left is not null)
                if (Next('*') || Next('x')) (left, Worked) = (left * Signed(), true);
                else if (Next('/')) (left, Worked) = (left / Signed(), true);
                else break;
            return left;
        }

        double? Signed() => Next('-') ? -Signed() : Next('+') ? Signed() : Power();

        double? Power()
        {
            var left = Single();
            if (left is not null && Next('%')) (left, Worked) = (left / 100, true);
            if (left is null || !Next('^')) return left;
            Worked = true;
            return Signed() is { } right ? Math.Pow(left.Value, right) : null;
        }

        double? Single()
        {
            if (Next('('))
            {
                if (++_depth > 50) return null;
                var inside = Plus();
                return Next(')') ? inside : null;
            }
            var start = _at;
            while (_at < text.Length && (char.IsAsciiDigit(text[_at]) || text[_at] is '.' or ',')) _at++;
            var number = text[start.._at];
            if (commaIsPoint) number = number.Replace(',', '.');
            else if (number.Contains(','))
            {
                // 1,000 is a thousand, but 1,5 could be anything.
                if (number.Split('.')[0].Split(',') is var parts && (parts[0].Length is 0 or > 3 || parts[1..].Any(p => p.Length != 3))) return null;
                number = number.Replace(",", "");
            }
            return double.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? v : null;
        }
    }
}
