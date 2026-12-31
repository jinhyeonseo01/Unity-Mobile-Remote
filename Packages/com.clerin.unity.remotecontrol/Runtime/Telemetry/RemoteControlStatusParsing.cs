using System;
using System.Globalization;

namespace Clerin.UnityRemoteControl
{
    internal static class RemoteControlStatusParsing
    {
        public static bool TryParseSuffixInt(string input, string prefix, string suffix, out int value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(input) || !input.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var token = input.Substring(prefix.Length).Trim();
            if (!string.IsNullOrEmpty(suffix) && token.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                token = token.Substring(0, token.Length - suffix.Length).Trim();
            }

            return int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        public static bool TryParseNamedDouble(string input, string key, out double value)
        {
            value = 0d;
            if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            var pattern = $"{key}=";
            var start = input.IndexOf(pattern, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                return false;
            }

            start += pattern.Length;
            var end = input.IndexOf(',', start);
            if (end < 0)
            {
                end = input.Length;
            }

            var token = input.Substring(start, end - start).Trim();
            token = token.TrimEnd('m', 's', 'u', 'n');
            var numericLength = 0;
            for (var i = 0; i < token.Length; i++)
            {
                var c = token[i];
                if ((c >= '0' && c <= '9') ||
                    c == '-' ||
                    c == '+' ||
                    c == '.' ||
                    c == 'e' ||
                    c == 'E')
                {
                    numericLength++;
                    continue;
                }

                break;
            }

            if (numericLength <= 0)
            {
                return false;
            }

            token = token.Substring(0, numericLength);
            return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        public static bool TryParseNamedInt(string input, string key, out int value)
        {
            value = 0;
            if (!TryParseNamedDouble(input, key, out var parsed) ||
                double.IsNaN(parsed) ||
                parsed < int.MinValue ||
                parsed > int.MaxValue)
            {
                return false;
            }

            value = Convert.ToInt32(Math.Round(parsed, MidpointRounding.AwayFromZero));
            return value >= 0;
        }

        public static bool TryParseNamedDeltaInt(string input, string key, out int value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            var pattern = $"{key}+";
            var start = input.IndexOf(pattern, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                return false;
            }

            start += pattern.Length;
            var end = input.IndexOf(',', start);
            if (end < 0)
            {
                end = input.Length;
            }

            var token = input.Substring(start, end - start).Trim();
            return int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        public static bool TryParseNamedString(string input, string key, out string value)
        {
            value = string.Empty;
            if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            var pattern = $"{key}=";
            var start = input.IndexOf(pattern, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                return false;
            }

            start += pattern.Length;
            var end = input.IndexOf(',', start);
            if (end < 0)
            {
                end = input.Length;
            }

            value = input.Substring(start, end - start).Trim();
            return !string.IsNullOrWhiteSpace(value);
        }
    }
}
