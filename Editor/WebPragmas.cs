using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal static class WebPragmas
    {
        static readonly Regex Branch = new Regex(@"(?m)^[ \t]*#[ \t]*(if|ifdef|ifndef|elif|else|endif|define|undef)\b([^\r\n]*)");
        static readonly Regex Macro = new Regex(@"^(\w+)(.*)$");
        static readonly Regex Continuation = new Regex(@"\\\r?\n");
        static readonly Regex Token = new Regex(@"\G\s*(defined\b|0[xX][\da-fA-F]+[uUlL]*|\d+[uUlL]*|[a-zA-Z_]\w*|&&|\|\||<<|>>|==|!=|<=|>=|[-+*/%&|^!~<>()?:])");
        static readonly Regex Identifier = new Regex(@"\bdefined\s*(?:\(\s*\w+\s*\)|\s+\w+)|\b[A-Za-z_]\w*");
        static readonly Regex Guard = new Regex(@"(?m)^[ \t]*#\s*ifndef[ \t]+(\w+)[ \t]*\r?\n\s*#\s*define[ \t]+\1\b");

        internal static string JoinContinuations(string program) => program.Contains("\\\n") || program.Contains("\\\r\n") ?
            Continuation.Replace(program, m => new string(' ', m.Length)) : program;

        internal static IEnumerable<Match> Directives(Regex directive, string program, bool includeUnknown,
            ISet<string> declared = null, ISet<string> enabled = null, ISet<string> platformDefines = null)
        {
            var stack = new Stack<(bool? parent, bool? taken)>();
            // Preserve match offsets for edits to the original source.
            program = JoinContinuations(program);
            var first = directive.Match(program);
            if (!first.Success) yield break;
            var branch = Branch.Match(program);
            var symbols = new Dictionary<string, (bool? defined, long? value)>(StringComparer.Ordinal);
            var macros = new Dictionary<string, (string[] parameters, string body)>(StringComparer.Ordinal);
            (bool? defined, long? value) Symbol(string name)
            {
                if (symbols.TryGetValue(name, out var symbol)) return symbol;
                bool? value = Platform(name);
                if (value == null && platformDefines != null && platformDefines.Contains(name)) value = true;
                if (value == null && declared != null && declared.Contains(name)) value = enabled != null && enabled.Contains(name);
                return (value, value.HasValue ? (value.Value ? 1L : 0L) : (long?)null);
            }
            foreach (Match guard in Guard.Matches(program))
            {
                string name = guard.Groups[1].Value;
                if (Symbol(name).defined == null) symbols[name] = (false, 0L);
            }
            bool? active = true;
            for (var line = first; line.Success; line = line.NextMatch())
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
                            string suffix = macro.Groups[2].Value;
                            string replacement = suffix.Trim();
                            macros.Remove(name);
                            symbols[name] = active == null ? ((bool?)null, (long?)null) :
                                op == "undef" ? (false, 0L) : (true, Number(replacement));
                            if (active == true && op == "define")
                            {
                                var args = suffix.StartsWith("(", StringComparison.Ordinal) ? Regex.Match(suffix, @"^\(([^()]*)\)(.*)$") : Match.Empty;
                                macros[name] = args.Success ? (args.Groups[1].Value.Trim().Length == 0 ? Array.Empty<string>() :
                                    Array.ConvertAll(args.Groups[1].Value.Split(','), a => a.Trim()), args.Groups[2].Value.Trim()) : (null, replacement);
                            }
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
                            bool? next = previous.parent == false || previous.taken == true ? false :
                                op == "else" ? true : Evaluate(expression, Symbol, macros);
                            active = previous.parent & !previous.taken & next;
                            stack.Push((previous.parent, previous.taken | next));
                        }
                    }
                    else
                    {
                        bool? next = active == false ? false : op == "ifdef" ? Symbol(expression).defined :
                            op == "ifndef" ? !Symbol(expression).defined : Evaluate(expression, Symbol, macros);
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

        static string Expand(string source, Dictionary<string, (string[] parameters, string body)> macros,
            HashSet<string> expanding, int depth, ref int budget)
        {
            if (depth > 24 || source.Length > budget) return null;
            budget -= source.Length;
            var result = new System.Text.StringBuilder();
            int start = 0;
            for (var m = Identifier.Match(source); m.Success; m = Identifier.Match(source, start))
            {
                result.Append(source, start, m.Index - start);
                start = m.Index + m.Length;
                if (!macros.TryGetValue(m.Value, out var macro) || expanding.Contains(m.Value))
                {
                    result.Append(m.Value);
                    continue;
                }
                string body = macro.body;
                if (macro.parameters != null)
                {
                    int open = start;
                    while (open < source.Length && char.IsWhiteSpace(source[open])) open++;
                    if (open == source.Length || source[open] != '(') { result.Append(m.Value); continue; }
                    int nested = 1, arg = open + 1;
                    var args = new List<string>();
                    for (int k = arg; k < source.Length; k++)
                    {
                        char c = source[k];
                        if (c == '(') nested++;
                        if (c == ')') nested--;
                        if (nested != 0 && (nested != 1 || c != ',')) continue;
                        if (k > arg || macro.parameters.Length > 0) args.Add(source.Substring(arg, k - arg).Trim());
                        arg = k + 1;
                        if (nested == 0) { start = arg; break; }
                    }
                    if (nested != 0 || args.Count != macro.parameters.Length) return null;
                    body = Identifier.Replace(body, token =>
                    {
                        int index = Array.IndexOf(macro.parameters, token.Value);
                        return index < 0 ? token.Value : args[index];
                    });
                }
                expanding.Add(m.Value);
                string expanded = Expand(body, macros, expanding, depth + 1, ref budget);
                expanding.Remove(m.Value);
                if (expanded == null) return null;
                result.Append(' ').Append(expanded).Append(' ');
            }
            return result.Append(source, start, source.Length - start).ToString();
        }

        static int Precedence(string op)
        {
            switch (op)
            {
                case "||": return 1;
                case "&&": return 2;
                case "|": return 3;
                case "^": return 4;
                case "&": return 5;
                case "==": case "!=": return 6;
                case "<": case ">": case "<=": case ">=": return 7;
                case "<<": case ">>": return 8;
                case "+": case "-": return 9;
                case "*": case "/": case "%": return 10;
                default: return 0;
            }
        }

        static long? Binary(string op, long? a, long? b)
        {
            if (op == "||") return a.HasValue && a != 0 || b.HasValue && b != 0 ? 1L : a.HasValue && b.HasValue ? 0L : (long?)null;
            if (op == "&&") return a == 0 || b == 0 ? 0L : a.HasValue && b.HasValue ? 1L : (long?)null;
            if (!a.HasValue || !b.HasValue) return null;
            switch (op)
            {
                case "|": return a | b;
                case "&": return a & b;
                case "^": return a ^ b;
                case "==": return a == b ? 1L : 0;
                case "!=": return a != b ? 1L : 0;
                case "<": return a < b ? 1L : 0;
                case "<=": return a <= b ? 1L : 0;
                case ">": return a > b ? 1L : 0;
                case ">=": return a >= b ? 1L : 0;
                case "<<": return b < 0 || b >= 64 ? null : a << (int)b.Value;
                case ">>": return b < 0 || b >= 64 ? null : a >> (int)b.Value;
                case "+": return unchecked(a + b);
                case "-": return unchecked(a - b);
                case "*": return unchecked(a * b);
                case "/": return b == 0 || a == long.MinValue && b == -1 ? null : a / b;
                case "%": return b == 0 || a == long.MinValue && b == -1 ? null : a % b;
                default: return null;
            }
        }

        static bool? Evaluate(string expression, Func<string, (bool? defined, long? value)> symbol,
            Dictionary<string, (string[] parameters, string body)> macros)
        {
            int budget = 16384;
            string code = Expand(expression.Trim(), macros, new HashSet<string>(StringComparer.Ordinal), 0, ref budget)?.Trim();
            if (string.IsNullOrEmpty(code)) return null;
            int cursor = 0;
            bool valid = true;
            string Next()
            {
                if (cursor == code.Length) return "";
                var token = Token.Match(code, cursor);
                if (!token.Success) { valid = false; cursor = code.Length; return ""; }
                cursor += token.Length;
                return token.Groups[1].Value;
            }
            string current = Next();
            string Take() { var value = current; current = Next(); return value; }
            long? Parse(int minimum, int depth)
            {
                if (depth > 96) { valid = false; return null; }
                string token = Take();
                long? value;
                if (token == "(")
                {
                    value = Parse(1, depth + 1);
                    if (Take() != ")") valid = false;
                }
                else if (token == "defined")
                {
                    bool parens = current == "(";
                    if (parens) Take();
                    bool? defined = symbol(Take()).defined;
                    value = defined.HasValue ? (defined.Value ? 1L : 0L) : (long?)null;
                    if (parens && Take() != ")") valid = false;
                }
                else if (token == "!" || token == "~" || token == "-" || token == "+")
                {
                    value = Parse(11, depth + 1);
                    if (token == "!") value = value.HasValue ? (value == 0 ? 1L : 0L) : (long?)null;
                    if (token == "~") value = ~value;
                    if (token == "-") value = -value;
                }
                else value = Number(token) ?? symbol(token).value;
                while (valid && Precedence(current) >= minimum)
                {
                    string op = Take();
                    value = Binary(op, value, Parse(Precedence(op) + 1, depth + 1));
                }
                if (minimum == 1 && current == "?")
                {
                    Take();
                    var yes = Parse(1, depth + 1);
                    if (Take() != ":") valid = false;
                    var no = Parse(1, depth + 1);
                    value = value.HasValue ? (value != 0 ? yes : no) : yes == no ? yes : null;
                }
                return value;
            }
            long? result = Parse(1, 0);
            return valid && current.Length == 0 && result.HasValue ? result != 0 : (bool?)null;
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
