using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MoonUI.Services;

public static class CalculatorEvaluator
{
    private static readonly Regex MathCharsRegex = new(@"^[\d\s\+\-\*\/\^\%\(\)\.\,]+$", RegexOptions.Compiled);
    private static readonly Regex HasOperatorRegex = new(@"[\+\-\*\/\^\%]", RegexOptions.Compiled);

    public static bool TryEvaluate(string expression, out string result)
    {
        result = string.Empty;
        if (string.IsNullOrWhiteSpace(expression)) return false;

        string expr = expression.Trim();

        // Behandlung von "15% of 200" oder "15% von 200"
        expr = Regex.Replace(expr, @"\s+(of|von)\s+", " * ", RegexOptions.IgnoreCase);

        // Mindestens ein Operator und nur mathematische Zeichen
        if (!HasOperatorRegex.IsMatch(expr) || !MathCharsRegex.IsMatch(expr))
        {
            return false;
        }

        // Kommas durch Punkte ersetzen für InvariantCulture
        expr = expr.Replace(',', '.');

        try
        {
            var parser = new MathParser(expr);
            double val = parser.Parse();

            if (double.IsNaN(val) || double.IsInfinity(val))
            {
                return false;
            }

            // Schöne Formatierung
            result = val.ToString("G12", CultureInfo.InvariantCulture);
            if (result.Contains('.'))
            {
                result = result.TrimEnd('0').TrimEnd('.');
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private sealed class MathParser(string text)
    {
        private int _pos = 0;
        private readonly string _text = text.Replace(" ", "");

        public double Parse()
        {
            _pos = 0;
            double res = ParseExpression();
            if (_pos < _text.Length) throw new FormatException();
            return res;
        }

        private double ParseExpression()
        {
            double left = ParseTerm();

            while (_pos < _text.Length)
            {
                char op = _text[_pos];
                if (op != '+' && op != '-') break;
                _pos++;

                double right = ParseTerm();
                left = op == '+' ? left + right : left - right;
            }

            return left;
        }

        private double ParseTerm()
        {
            double left = ParseFactor();

            while (_pos < _text.Length)
            {
                char op = _text[_pos];
                if (op != '*' && op != '/' && op != '%') break;
                _pos++;

                double right = ParseFactor();
                if (op == '*') left *= right;
                else if (op == '/')
                {
                    if (Math.Abs(right) < double.Epsilon) throw new DivideByZeroException();
                    left /= right;
                }
                else if (op == '%')
                {
                    left %= right;
                }
            }

            return left;
        }

        private double ParseFactor()
        {
            double baseVal = ParseUnary();

            if (_pos < _text.Length && _text[_pos] == '^')
            {
                _pos++;
                double exponent = ParseFactor();
                return Math.Pow(baseVal, exponent);
            }

            return baseVal;
        }

        private double ParseUnary()
        {
            if (_pos < _text.Length && _text[_pos] == '+')
            {
                _pos++;
                return ParseUnary();
            }
            if (_pos < _text.Length && _text[_pos] == '-')
            {
                _pos++;
                return -ParseUnary();
            }

            return ParsePrimary();
        }

        private double ParsePrimary()
        {
            if (_pos >= _text.Length) throw new FormatException();

            if (_text[_pos] == '(')
            {
                _pos++;
                double res = ParseExpression();
                if (_pos >= _text.Length || _text[_pos] != ')') throw new FormatException();
                _pos++;
                return res;
            }

            int start = _pos;
            while (_pos < _text.Length && (char.IsDigit(_text[_pos]) || _text[_pos] == '.'))
            {
                _pos++;
            }

            if (start == _pos) throw new FormatException();

            string numberStr = _text[start.._pos];
            if (!double.TryParse(numberStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                throw new FormatException();
            }

            // Prozentzeichen direkt nach der Zahl (z. B. 50%)
            if (_pos < _text.Length && _text[_pos] == '%')
            {
                _pos++;
                val /= 100.0;
            }

            return val;
        }
    }
}
