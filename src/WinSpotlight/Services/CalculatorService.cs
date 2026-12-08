using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Evaluates live mathematical expressions, physical unit conversions, and cached live currency conversions.
/// </summary>
public sealed partial class CalculatorService
{
    private const string CalculatorGlyph =
        "M7,2 H17 A2,2 0 0,1 19,4 V20 A2,2 0 0,1 17,22 H7 A2,2 0 0,1 5,20 V4 A2,2 0 0,1 7,2 Z " +
        "M8,5 V9 H16 V5 H8 Z M8,12 H10 V14 H8 Z M11,12 H13 V14 H11 Z M14,12 H16 V14 H14 Z " +
        "M8,16 H10 V18 H8 Z M11,16 H13 V18 H11 Z M14,16 H16 V20 H14 Z";

    private sealed record UnitSpec(string Category, string Symbol, double ToBaseFactor);

    private readonly CurrencyService? _currencyService;

    public CalculatorService(CurrencyService? currencyService = null)
    {
        _currencyService = currencyService;
    }

    private static readonly Dictionary<string, UnitSpec> LinearUnits = new(StringComparer.OrdinalIgnoreCase)
    {
        // Length (base: meter)
        ["mm"] = new("length", "mm", 0.001),
        ["millimeter"] = new("length", "mm", 0.001),
        ["millimeters"] = new("length", "mm", 0.001),
        ["millimetre"] = new("length", "mm", 0.001),
        ["millimetres"] = new("length", "mm", 0.001),
        ["cm"] = new("length", "cm", 0.01),
        ["centimeter"] = new("length", "cm", 0.01),
        ["centimeters"] = new("length", "cm", 0.01),
        ["centimetre"] = new("length", "cm", 0.01),
        ["centimetres"] = new("length", "cm", 0.01),
        ["m"] = new("length", "m", 1.0),
        ["meter"] = new("length", "m", 1.0),
        ["meters"] = new("length", "m", 1.0),
        ["metre"] = new("length", "m", 1.0),
        ["metres"] = new("length", "m", 1.0),
        ["km"] = new("length", "km", 1000.0),
        ["kilometer"] = new("length", "km", 1000.0),
        ["kilometers"] = new("length", "km", 1000.0),
        ["kilometre"] = new("length", "km", 1000.0),
        ["kilometres"] = new("length", "km", 1000.0),
        ["in"] = new("length", "in", 0.0254),
        ["inch"] = new("length", "in", 0.0254),
        ["inches"] = new("length", "in", 0.0254),
        ["ft"] = new("length", "ft", 0.3048),
        ["foot"] = new("length", "ft", 0.3048),
        ["feet"] = new("length", "ft", 0.3048),
        ["yd"] = new("length", "yd", 0.9144),
        ["yard"] = new("length", "yd", 0.9144),
        ["yards"] = new("length", "yd", 0.9144),
        ["mi"] = new("length", "mi", 1609.344),
        ["mile"] = new("length", "mi", 1609.344),
        ["miles"] = new("length", "mi", 1609.344),
        ["nmi"] = new("length", "nmi", 1852.0),

        // Mass (base: kilogram)
        ["mg"] = new("mass", "mg", 0.000001),
        ["milligram"] = new("mass", "mg", 0.000001),
        ["milligrams"] = new("mass", "mg", 0.000001),
        ["g"] = new("mass", "g", 0.001),
        ["gram"] = new("mass", "g", 0.001),
        ["grams"] = new("mass", "g", 0.001),
        ["kg"] = new("mass", "kg", 1.0),
        ["kilogram"] = new("mass", "kg", 1.0),
        ["kilograms"] = new("mass", "kg", 1.0),
        ["oz"] = new("mass", "oz", 0.028349523125),
        ["ounce"] = new("mass", "oz", 0.028349523125),
        ["ounces"] = new("mass", "oz", 0.028349523125),
        ["lb"] = new("mass", "lb", 0.45359237),
        ["lbs"] = new("mass", "lb", 0.45359237),
        ["pound"] = new("mass", "lb", 0.45359237),
        ["pounds"] = new("mass", "lb", 0.45359237),
        ["t"] = new("mass", "t", 1000.0),
        ["ton"] = new("mass", "t", 1000.0),
        ["tons"] = new("mass", "t", 1000.0),
        ["tonne"] = new("mass", "t", 1000.0),
        ["tonnes"] = new("mass", "t", 1000.0),

        // Data storage (base: byte)
        ["b"] = new("data", "B", 1.0),
        ["byte"] = new("data", "B", 1.0),
        ["bytes"] = new("data", "B", 1.0),
        ["kb"] = new("data", "KB", 1_024.0),
        ["mb"] = new("data", "MB", 1_048_576.0),
        ["gb"] = new("data", "GB", 1_073_741_824.0),
        ["tb"] = new("data", "TB", 1_099_511_627_776.0),
        ["pb"] = new("data", "PB", 1_125_899_906_842_624.0),

        // Volume (base: liter)
        ["ml"] = new("volume", "mL", 0.001),
        ["milliliter"] = new("volume", "mL", 0.001),
        ["milliliters"] = new("volume", "mL", 0.001),
        ["l"] = new("volume", "L", 1.0),
        ["liter"] = new("volume", "L", 1.0),
        ["liters"] = new("volume", "L", 1.0),
        ["litre"] = new("volume", "L", 1.0),
        ["litres"] = new("volume", "L", 1.0),
        ["gal"] = new("volume", "gal", 3.785411784),
        ["gallon"] = new("volume", "gal", 3.785411784),
        ["gallons"] = new("volume", "gal", 3.785411784),
        ["qt"] = new("volume", "qt", 0.946352946),
        ["quart"] = new("volume", "qt", 0.946352946),
        ["pt"] = new("volume", "pt", 0.473176473),
        ["pint"] = new("volume", "pt", 0.473176473),
        ["cup"] = new("volume", "cup", 0.2365882365),
        ["cups"] = new("volume", "cup", 0.2365882365),
        ["floz"] = new("volume", "fl oz", 0.0295735295625),

        // Speed (base: m/s)
        ["mps"] = new("speed", "m/s", 1.0),
        ["m/s"] = new("speed", "m/s", 1.0),
        ["kph"] = new("speed", "km/h", 1.0 / 3.6),
        ["kmh"] = new("speed", "km/h", 1.0 / 3.6),
        ["km/h"] = new("speed", "km/h", 1.0 / 3.6),
        ["mph"] = new("speed", "mph", 0.44704),
        ["knot"] = new("speed", "kt", 0.5144444444),
        ["knots"] = new("speed", "kt", 0.5144444444),

        // Time (base: second)
        ["ms"] = new("time", "ms", 0.001),
        ["s"] = new("time", "s", 1.0),
        ["sec"] = new("time", "s", 1.0),
        ["second"] = new("time", "s", 1.0),
        ["seconds"] = new("time", "s", 1.0),
        ["min"] = new("time", "min", 60.0),
        ["minute"] = new("time", "min", 60.0),
        ["minutes"] = new("time", "min", 60.0),
        ["h"] = new("time", "hr", 3600.0),
        ["hr"] = new("time", "hr", 3600.0),
        ["hour"] = new("time", "hr", 3600.0),
        ["hours"] = new("time", "hr", 3600.0),
        ["d"] = new("time", "day", 86400.0),
        ["day"] = new("time", "day", 86400.0),
        ["days"] = new("time", "day", 86400.0),
        ["wk"] = new("time", "wk", 604800.0),
        ["week"] = new("time", "wk", 604800.0),
        ["weeks"] = new("time", "wk", 604800.0),

        // Area (base: square meter)
        ["m2"] = new("area", "m²", 1.0),
        ["sqm"] = new("area", "m²", 1.0),
        ["km2"] = new("area", "km²", 1_000_000.0),
        ["sqkm"] = new("area", "km²", 1_000_000.0),
        ["ft2"] = new("area", "ft²", 0.09290304),
        ["sqft"] = new("area", "ft²", 0.09290304),
        ["in2"] = new("area", "in²", 0.00064516),
        ["sqin"] = new("area", "in²", 0.00064516),
        ["acre"] = new("area", "acre", 4046.8564224),
        ["acres"] = new("area", "acre", 4046.8564224),
        ["ha"] = new("area", "ha", 10_000.0),
        ["hectare"] = new("area", "ha", 10_000.0),
        ["hectares"] = new("area", "ha", 10_000.0)
    };

    [GeneratedRegex(@"^\s*(?<sym>[$€£₺¥])?\s*(?<val>[+-]?\d+(?:[.,]\d+)?)\s*(?<from>°?[a-zA-Z$€£₺¥][a-zA-Z0-9/]*)?\s+(?:to|in|as|->)\s+(?<to>°?[a-zA-Z$€£₺¥][a-zA-Z0-9/]*)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ConversionRegex();

    [GeneratedRegex(@"^\s*(?<pct>[+-]?\d+(?:\.\d+)?)\s*%\s+of\s+(?<target>.+?)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PercentOfRegex();

    [GeneratedRegex(@"^(?<lhs>.+?)\s*(?<op>[+-])\s*(?<pct>\d+(?:\.\d+)?)\s*%$", RegexOptions.CultureInvariant)]
    private static partial Regex AddSubtractPercentRegex();

    public SearchResultItem? TryEvaluate(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        string trimmed = query.Trim();

        // 1. Unit or Currency Conversion
        if (TryEvaluateUnitOrCurrencyConversion(trimmed, out string unitDisplay, out string unitCopyValue, out string unitSubtitle))
        {
            return CreateCalculatorResult(trimmed, unitDisplay, unitCopyValue, unitSubtitle);
        }

        // 2. Mathematical Expression
        if (TryEvaluateMath(trimmed, out double numericResult))
        {
            string formatted = FormatNumber(numericResult);
            return CreateCalculatorResult(trimmed, formatted, formatted, $"{trimmed}  —  Press Enter to copy");
        }

        return null;
    }

    private static SearchResultItem CreateCalculatorResult(string rawExpression, string displayValue, string copyValue, string subtitle)
    {
        return new SearchResultItem
        {
            Id = $"calc:{rawExpression}",
            Title = displayValue,
            Subtitle = subtitle,
            Category = ResultCategory.Calculator,
            Payload = copyValue,
            GlyphPathData = CalculatorGlyph,
            Score = 10_000.0,
            ExecuteAction = () => CopyToClipboard(copyValue)
        };
    }

    private static void CopyToClipboard(string text)
    {
        try
        {
            Clipboard.SetDataObject(text, true);
        }
        catch
        {
            // Clipboard temporarily locked
        }
    }

    public bool TryEvaluateUnitOrCurrencyConversion(string input, out string display, out string copyValue, out string subtitle)
    {
        display = string.Empty;
        copyValue = string.Empty;
        subtitle = string.Empty;

        Match match = ConversionRegex().Match(input);
        if (!match.Success)
        {
            return false;
        }

        string valStr = match.Groups["val"].Value.Replace(',', '.');
        if (!double.TryParse(valStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
        {
            return false;
        }

        string prefixSym = match.Groups["sym"].Value.Trim();
        string fromRaw = match.Groups["from"].Value.Trim();
        if (string.IsNullOrEmpty(fromRaw))
        {
            fromRaw = prefixSym;
        }

        string toRaw = match.Groups["to"].Value.Trim();
        if (string.IsNullOrEmpty(fromRaw) || string.IsNullOrEmpty(toRaw))
        {
            return false;
        }

        // 1. Currency Conversion
        if (_currencyService is not null &&
            _currencyService.TryNormalizeCurrency(fromRaw, out string fromIso) &&
            _currencyService.TryNormalizeCurrency(toRaw, out string toIso) &&
            _currencyService.TryConvert(value, fromIso, toIso, out double convertedCurrency, out bool isLive))
        {
            string formattedAmount = convertedCurrency.ToString("N2", CultureInfo.InvariantCulture);
            display = $"{formattedAmount} {toIso}";
            copyValue = convertedCurrency.ToString("0.00", CultureInfo.InvariantCulture);
            string rateTag = isLive ? "Live rate" : "Cached/offline rate";
            subtitle = $"{FormatNumber(value, maxDecimals: 2)} {fromIso} = {display} ({rateTag})  —  Press Enter to copy";
            return true;
        }

        // 2. Temperature Conversion
        if (TryNormalizeTempUnit(fromRaw, out char fromTemp, out string fromTempSym) &&
            TryNormalizeTempUnit(toRaw, out char toTemp, out string toTempSym))
        {
            double converted = ConvertTemperature(value, fromTemp, toTemp);
            string formattedNum = FormatNumber(converted, maxDecimals: 4);
            display = $"{formattedNum} {toTempSym}";
            copyValue = display;
            subtitle = $"{FormatNumber(value, maxDecimals: 4)} {fromTempSym} = {display}  —  Press Enter to copy";
            return true;
        }

        // 3. Linear Physical Unit Conversion
        if (LinearUnits.TryGetValue(fromRaw, out UnitSpec? fromSpec) &&
            LinearUnits.TryGetValue(toRaw, out UnitSpec? toSpec) &&
            string.Equals(fromSpec.Category, toSpec.Category, StringComparison.Ordinal))
        {
            double inBase = value * fromSpec.ToBaseFactor;
            double converted = inBase / toSpec.ToBaseFactor;
            string formattedNum = FormatNumber(converted, maxDecimals: 4);
            display = $"{formattedNum} {toSpec.Symbol}";
            copyValue = display;
            subtitle = $"{FormatNumber(value, maxDecimals: 4)} {fromSpec.Symbol} = {display}  —  Press Enter to copy";
            return true;
        }

        return false;
    }

    private static bool TryNormalizeTempUnit(string raw, out char scale, out string symbol)
    {
        string normalized = raw.TrimStart('°').ToLowerInvariant();
        switch (normalized)
        {
            case "c" or "celsius" or "centigrade":
                scale = 'C';
                symbol = "°C";
                return true;
            case "f" or "fahrenheit":
                scale = 'F';
                symbol = "°F";
                return true;
            case "k" or "kelvin":
                scale = 'K';
                symbol = "K";
                return true;
            default:
                scale = default;
                symbol = string.Empty;
                return false;
        }
    }

    private static double ConvertTemperature(double value, char from, char to)
    {
        if (from == to)
        {
            return value;
        }

        double celsius = from switch
        {
            'C' => value,
            'F' => (value - 32.0) * 5.0 / 9.0,
            'K' => value - 273.15,
            _ => value
        };

        return to switch
        {
            'C' => celsius,
            'F' => (celsius * 9.0 / 5.0) + 32.0,
            'K' => celsius + 273.15,
            _ => celsius
        };
    }

    public bool TryEvaluateMath(string input, out double result)
    {
        result = 0;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string expression = input.Trim();
        if (expression.StartsWith('='))
        {
            expression = expression[1..].Trim();
        }

        expression = expression
            .Replace('×', '*')
            .Replace('÷', '/')
            .Replace('−', '-')
            .Replace("**", "^", StringComparison.Ordinal);

        Match pctOfMatch = PercentOfRegex().Match(expression);
        if (pctOfMatch.Success)
        {
            string pctStr = pctOfMatch.Groups["pct"].Value;
            string targetExpr = pctOfMatch.Groups["target"].Value;
            expression = $"(({pctStr}) / 100) * ({targetExpr})";
        }
        else
        {
            Match addSubPct = AddSubtractPercentRegex().Match(expression);
            if (addSubPct.Success)
            {
                string lhs = addSubPct.Groups["lhs"].Value.Trim();
                string op = addSubPct.Groups["op"].Value;
                string pct = addSubPct.Groups["pct"].Value;
                expression = $"({lhs}) * (1 {op} ({pct} / 100))";
            }
        }

        if (!LooksLikeMathExpression(expression))
        {
            return false;
        }

        try
        {
            var parser = new ExpressionParser(expression);
            double value = parser.Parse();
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return false;
            }

            result = CleanFloatingPoint(value);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool LooksLikeMathExpression(string expr)
    {
        bool hasOperatorOrFunc = false;
        bool hasDigit = false;

        for (int i = 0; i < expr.Length; i++)
        {
            char c = expr[i];
            if (char.IsDigit(c))
            {
                hasDigit = true;
            }
            else if (c is '+' or '-' or '*' or '/' or '^' or '%' or '(')
            {
                if (i > 0 || c == '(')
                {
                    hasOperatorOrFunc = true;
                }
            }
        }

        return hasOperatorOrFunc && (hasDigit || expr.Contains("pi", StringComparison.OrdinalIgnoreCase));
    }

    private static double CleanFloatingPoint(double value)
    {
        if (Math.Abs(value) < 1e-12)
        {
            return 0;
        }

        double rounded = Math.Round(value, 10, MidpointRounding.AwayFromZero);
        return Math.Abs(value - rounded) < 1e-9 ? rounded : value;
    }

    private static string FormatNumber(double value, int maxDecimals = 8)
    {
        double clean = CleanFloatingPoint(value);
        if (Math.Abs(clean) >= 1e15 || (Math.Abs(clean) > 0 && Math.Abs(clean) < 1e-6))
        {
            return clean.ToString("G10", CultureInfo.InvariantCulture);
        }

        double rounded = Math.Round(clean, maxDecimals, MidpointRounding.AwayFromZero);
        string format = "0." + new string('#', maxDecimals);
        return rounded.ToString(format, CultureInfo.InvariantCulture);
    }

    private sealed class ExpressionParser
    {
        private readonly string _text;
        private int _pos;

        public ExpressionParser(string text)
        {
            _text = text;
        }

        public double Parse()
        {
            double value = ParseAdditive();
            SkipWhitespace();
            if (_pos < _text.Length)
            {
                throw new FormatException("Unexpected trailing token.");
            }

            return value;
        }

        private double ParseAdditive()
        {
            double left = ParseMultiplicative();
            while (true)
            {
                SkipWhitespace();
                if (MatchChar('+'))
                {
                    left += ParseMultiplicative();
                }
                else if (MatchChar('-'))
                {
                    left -= ParseMultiplicative();
                }
                else
                {
                    break;
                }
            }

            return left;
        }

        private double ParseMultiplicative()
        {
            double left = ParsePower();
            while (true)
            {
                SkipWhitespace();
                if (MatchChar('*'))
                {
                    left *= ParsePower();
                }
                else if (MatchChar('/'))
                {
                    double right = ParsePower();
                    if (right == 0)
                    {
                        throw new DivideByZeroException();
                    }

                    left /= right;
                }
                else if (_pos < _text.Length && _text[_pos] == '%' && !IsPostfixPercent())
                {
                    _pos++;
                    double right = ParsePower();
                    if (right == 0)
                    {
                        throw new DivideByZeroException();
                    }

                    left %= right;
                }
                else if (_pos < _text.Length && (_text[_pos] == '(' || char.IsLetter(_text[_pos])))
                {
                    left *= ParsePower();
                }
                else
                {
                    break;
                }
            }

            return left;
        }

        private double ParsePower()
        {
            double left = ParseUnary();
            SkipWhitespace();
            if (MatchChar('^'))
            {
                return Math.Pow(left, ParsePower());
            }

            return left;
        }

        private double ParseUnary()
        {
            SkipWhitespace();
            if (MatchChar('+'))
            {
                return ParseUnary();
            }

            if (MatchChar('-'))
            {
                return -ParseUnary();
            }

            return ParsePostfix();
        }

        private double ParsePostfix()
        {
            double value = ParsePrimary();
            while (true)
            {
                SkipWhitespace();
                if (_pos < _text.Length && _text[_pos] == '%' && IsPostfixPercent())
                {
                    _pos++;
                    value /= 100.0;
                }
                else
                {
                    break;
                }
            }

            return value;
        }

        private bool IsPostfixPercent()
        {
            int next = _pos + 1;
            while (next < _text.Length && char.IsWhiteSpace(_text[next]))
            {
                next++;
            }

            if (next >= _text.Length)
            {
                return true;
            }

            char c = _text[next];
            return c is '+' or '-' or '*' or '/' or '^' or ')' or ',';
        }

        private double ParsePrimary()
        {
            SkipWhitespace();
            if (_pos >= _text.Length)
            {
                throw new FormatException("Unexpected end of expression.");
            }

            if (MatchChar('('))
            {
                double inner = ParseAdditive();
                SkipWhitespace();
                if (!MatchChar(')'))
                {
                    throw new FormatException("Missing closing parenthesis.");
                }

                return inner;
            }

            if (char.IsDigit(_text[_pos]) || _text[_pos] == '.')
            {
                return ParseNumber();
            }

            if (char.IsLetter(_text[_pos]))
            {
                return ParseIdentifier();
            }

            throw new FormatException($"Unexpected character '{_text[_pos]}'.");
        }

        private double ParseNumber()
        {
            int start = _pos;
            bool seenDot = false;

            while (_pos < _text.Length)
            {
                char c = _text[_pos];
                if (char.IsDigit(c))
                {
                    _pos++;
                }
                else if (c == '.' && !seenDot)
                {
                    seenDot = true;
                    _pos++;
                }
                else
                {
                    break;
                }
            }

            string token = _text[start.._pos];
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            {
                throw new FormatException($"Invalid number '{token}'.");
            }

            return value;
        }

        private double ParseIdentifier()
        {
            int start = _pos;
            while (_pos < _text.Length && (char.IsLetterOrDigit(_text[_pos]) || _text[_pos] == '_'))
            {
                _pos++;
            }

            string name = _text[start.._pos].ToLowerInvariant();
            SkipWhitespace();

            if (MatchChar('('))
            {
                var args = new List<double>();
                SkipWhitespace();
                if (!MatchChar(')'))
                {
                    while (true)
                    {
                        args.Add(ParseAdditive());
                        SkipWhitespace();
                        if (MatchChar(','))
                        {
                            continue;
                        }

                        if (!MatchChar(')'))
                        {
                            throw new FormatException($"Missing ')' in call to {name}.");
                        }

                        break;
                    }
                }

                return EvaluateFunction(name, args);
            }

            return name switch
            {
                "pi" => Math.PI,
                "e" => Math.E,
                _ => throw new FormatException($"Unknown identifier '{name}'.")
            };
        }

        private static double EvaluateFunction(string name, List<double> args)
        {
            return (name, args.Count) switch
            {
                ("sqrt", 1) => Math.Sqrt(args[0]),
                ("cbrt", 1) => Math.Cbrt(args[0]),
                ("abs", 1) => Math.Abs(args[0]),
                ("sin", 1) => Math.Sin(args[0]),
                ("cos", 1) => Math.Cos(args[0]),
                ("tan", 1) => Math.Tan(args[0]),
                ("asin", 1) => Math.Asin(args[0]),
                ("acos", 1) => Math.Acos(args[0]),
                ("atan", 1) => Math.Atan(args[0]),
                ("log", 1) or ("log10", 1) => Math.Log10(args[0]),
                ("ln", 1) => Math.Log(args[0]),
                ("log2", 1) => Math.Log2(args[0]),
                ("exp", 1) => Math.Exp(args[0]),
                ("round", 1) => Math.Round(args[0], MidpointRounding.AwayFromZero),
                ("round", 2) => Math.Round(args[0], (int)args[1], MidpointRounding.AwayFromZero),
                ("floor", 1) => Math.Floor(args[0]),
                ("ceil", 1) or ("ceiling", 1) => Math.Ceiling(args[0]),
                ("pow", 2) => Math.Pow(args[0], args[1]),
                ("min", 2) => Math.Min(args[0], args[1]),
                ("max", 2) => Math.Max(args[0], args[1]),
                _ => throw new FormatException($"Unknown function '{name}'.")
            };
        }

        private void SkipWhitespace()
        {
            while (_pos < _text.Length && char.IsWhiteSpace(_text[_pos]))
            {
                _pos++;
            }
        }

        private bool MatchChar(char expected)
        {
            if (_pos < _text.Length && _text[_pos] == expected)
            {
                _pos++;
                return true;
            }

            return false;
        }
    }
}
