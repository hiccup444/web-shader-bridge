using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal static class WebPragmas
    {
        static readonly Regex Branch = new Regex(@"(?m)^[ \t]*#[ \t]*(if|ifdef|ifndef|elif|else|endif|define|undef)\b([^\r\n]*)");
        static readonly Regex Defined = new Regex(@"^defined\s*(?:\(\s*(\w+)\s*\)|\s+(\w+))$");
        static readonly Regex Macro = new Regex(@"^(\w+)(.*)$");
        static readonly Regex Continuation = new Regex(@"\\\r?\n");
        static readonly Regex Comparison = new Regex(@"==|!=|<=|>=|(?<![<>])<(?!<)|(?<![<>])>(?!>)");

        internal static string JoinContinuations(string program) => program.Contains("\\\n") || program.Contains("\\\r\n") ?
            Continuation.Replace(program, m => new string(' ', m.Length)) : program;

        internal static IEnumerable<Match> Directives(Regex directive, string program, bool includeUnknown,
            ISet<string> declared = null, ISet<string> enabled = null, ISet<string> platformDefines = null)
        {
            var stack = new Stack<(bool? parent, bool? taken)>();
            // Preserve match offsets for edits to the original source.
            program = JoinContinuations(program);
            var branch = Branch.Match(program);
            var symbols = new Dictionary<string, (bool? defined, long? value)>(StringComparer.Ordinal);
            (bool? defined, long? value) Symbol(string name)
            {
                if (symbols.TryGetValue(name, out var symbol)) return symbol;
                bool? value = Platform(name);
                if (value == null && platformDefines != null && platformDefines.Contains(name)) value = true;
                if (value == null && declared != null && declared.Contains(name)) value = enabled != null && enabled.Contains(name);
                return (value, value.HasValue ? (value.Value ? 1L : 0L) : (long?)null);
            }
            bool? active = true;
            foreach (Match line in directive.Matches(program))
            {
                while (branch.Success && branch.Index < line.Index)
                {
                    string op = branch.Groups[1].Value;
                    string expression = branch.Groups[2].Value.Trim();
                    if (op == "define" || op == "undef")
                    {
                        var macro = Macro.Match(expression);
                        if (active != false && macro.Success)
                        {
                            string name = macro.Groups[1].Value;
                            string replacement = macro.Groups[2].Value.Trim();
                            symbols[name] = active == null ? ((bool?)null, (long?)null) :
                                op == "undef" ? (false, 0L) : (true, Number(replacement));
                        }
                    }
                    else if (op == "endif")
                    {
                        if (stack.Count > 0) active = stack.Pop().parent;
                    }
                    else if (op == "else" || op == "elif")
                    {
                        if (stack.Count > 0)
                        {
                            var previous = stack.Pop();
                            bool? next = op == "else" ? true : Evaluate(expression, Symbol);
                            active = previous.parent & !previous.taken & next;
                            stack.Push((previous.parent, previous.taken | next));
                        }
                    }
                    else
                    {
                        bool? next = op == "ifdef" ? Symbol(expression).defined : op == "ifndef" ? !Symbol(expression).defined : Evaluate(expression, Symbol);
                        stack.Push((active, next));
                        active &= next;
                    }
                    branch = branch.NextMatch();
                }
                if (active == true || (active == null && includeUnknown)) yield return line;
            }
        }

        static long? Number(string token)
        {
            string n = token.TrimEnd('U','u','L','l');
            bool hex = n.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            if (!hex && n.Length > 1 && n[0] == '0') return null;
            return long.TryParse(hex ? n.Substring(2) : n, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.Integer,
                CultureInfo.InvariantCulture, out long result) ? result : (long?)null;
        }

        static bool? Evaluate(string expression, Func<string, (bool? defined, long? value)> symbol)
        {
            long? value = Value(expression, symbol);
            return value.HasValue ? value != 0 : (bool?)null;
        }

        static long? AsNumber(bool? value) => value.HasValue ? (value.Value ? 1L : 0L) : (long?)null;

        static long? Value(string expression, Func<string, (bool? defined, long? value)> symbol)
        {
            expression = expression.Trim();
            if (expression.Length == 0 || expression.Contains("?") || expression.EndsWith("\\")) return null;
            int depth = 0, and = -1, or = -1, close = -1;
            var comparison = Match.Empty;
            for (int i = 0; i < expression.Length; i++)
            {
                char ch = expression[i];
                if (ch == '(') depth++;
                else if (ch == ')')
                {
                    if (--depth < 0) return null;
                    if (depth == 0 && close < 0) close = i;
                }
                else if (depth == 0)
                {
                    if (i + 1 < expression.Length && expression[i + 1] == ch)
                    {
                        if (ch == '|' && or < 0) or = i;
                        if (ch == '&' && and < 0) and = i;
                    }
                    if (ch == '=' || ch == '!' || ch == '<' || ch == '>')
                    {
                        var op = Comparison.Match(expression, i);
                        if (op.Success && op.Index == i)
                        {
                            bool equality = op.Value == "==" || op.Value == "!=";
                            if (equality || comparison.Value != "==" && comparison.Value != "!=") comparison = op;
                            i += op.Length - 1;
                        }
                    }
                }
            }
            if (depth != 0) return null;
            if (or >= 0) return AsNumber(Evaluate(expression.Substring(0, or), symbol) | Evaluate(expression.Substring(or + 2), symbol));
            if (and >= 0) return AsNumber(Evaluate(expression.Substring(0, and), symbol) & Evaluate(expression.Substring(and + 2), symbol));
            if (expression[0] == '(' && close == expression.Length - 1) return Value(expression.Substring(1, close - 1), symbol);
            if (comparison.Success)
            {
                long? left = Value(expression.Substring(0, comparison.Index), symbol);
                long? right = Value(expression.Substring(comparison.Index + comparison.Length), symbol);
                if (left == null || right == null) return null;
                switch (comparison.Value)
                {
                    case "==": return AsNumber(left == right);
                    case "!=": return AsNumber(left != right);
                    case "<": return AsNumber(left < right);
                    case ">": return AsNumber(left > right);
                    case ">=": return AsNumber(left >= right);
                    case "<=": return AsNumber(left <= right);
                }
            }
            if (expression[0] == '!') return AsNumber(!Evaluate(expression.Substring(1), symbol));
            var defined = Defined.Match(expression);
            if (defined.Success)
            {
                return AsNumber(symbol(defined.Groups[1].Success ? defined.Groups[1].Value : defined.Groups[2].Value).defined);
            }
            return Number(expression) ?? symbol(expression).value;
        }

        static bool? Platform(string name)
        {
            switch (name)
            {
                case "SHADER_API_GLES3":
                case "SHADER_API_GLES30": return true;
                case "SHADER_API_D3D11":
                case "SHADER_API_D3D12":
                case "SHADER_API_METAL":
                case "SHADER_API_VULKAN":
                case "SHADER_API_GLCORE":
                case "SHADER_API_GLES31":
                case "SHADER_API_GLES32": return false;
                default: return null;
            }
        }
    }
}
