using System.Globalization;
using System.Text.RegularExpressions;

namespace DeadDrop
{
    // Reads numbers people type. Nothing here needs the game, so it can be tested on its own.
    internal static class Numbers
    {
        // An optional sign, digits with optional commas, and an optional unit like "x", "px", "pt" or "%".
        private static readonly Regex number = new Regex(@"^\s*\+?\s*(-?(?:\d[\d, ]*(?:\.\d*)?|\.\d+))\s*(?:\p{L}{1,3}|%)?\s*$");
        private static readonly Regex clock = new Regex(@"^\s*(\d{1,2})(?::(\d{2}))?\s*$");

        public static bool TryRead(string text, out double value)
        {
            value = 0;
            Match m = number.Match(text ?? "");
            return m.Success
                && double.TryParse(m.Groups[1].Value.Replace(",", "").Replace(" ", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        // The same, kept between min and max.
        public static bool TryRead(string text, double min, double max, out double value)
        {
            if (!TryRead(text, out value)) return false;
            value = value < min ? min : value > max ? max : value;
            return true;
        }

        // "14:30", or just "14".
        public static bool TryReadTime(string text, out float hours)
        {
            hours = 0f;
            Match m = clock.Match(text ?? "");
            if (!m.Success) return false;
            int h = int.Parse(m.Groups[1].Value), min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
            if (h > 23 || min > 59) return false;
            hours = h + min / 60f;
            return true;
        }
    }
}
