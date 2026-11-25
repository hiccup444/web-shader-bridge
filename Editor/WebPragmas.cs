using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal static class WebPragmas
    {
        static readonly Regex Branch = new Regex(@"(?m)^[ \t]*#[ \t]*(if|ifdef|ifndef|elif|else|endif)\b([^\r\n]*)");
        static readonly Regex Defined = new Regex(@"^(!?)\s*defined\s*(?:\(\s*(\w+)\s*\)|\s+(\w+))$");

        internal static IEnumerable<Match> Directives(Regex directive, string program, bool includeUnknown)
        {
            var stack = new Stack<(bool? parent, bool? taken)>();
            var branch = Branch.Match(program);
            bool? active = true;
            foreach (Match line in directive.Matches(program))
            {
                while (branch.Success && branch.Index < line.Index)
                {
                    string op = branch.Groups[1].Value;
                    string expression = branch.Groups[2].Value.Trim();
                    if (op == "endif")
                    {
                        if (stack.Count > 0) active = stack.Pop().parent;
                    }
                    else if (op == "else" || op == "elif")
                    {
                        if (stack.Count > 0)
                        {
                            var previous = stack.Pop();
                            bool? next = op == "else" ? true : Evaluate(expression);
                            active = previous.parent & !previous.taken & next;
                            stack.Push((previous.parent, previous.taken | next));
                        }
                    }
                    else
                    {
                        bool? next = op == "ifdef" ? Platform(expression) : op == "ifndef" ? !Platform(expression) : Evaluate(expression);
                        stack.Push((active, next));
                        active &= next;
                    }
                    branch = branch.NextMatch();
                }
                if (active == true || (active == null && includeUnknown)) yield return line;
            }
        }

        static bool? Evaluate(string expression)
        {
            expression = expression.Trim();
            if (expression.Length == 0 || expression.Contains("?") || expression.EndsWith("\\")) return null;
            int depth = 0, and = -1, or = -1, close = -1;
            for (int i = 0; i < expression.Length; i++)
            {
                char ch = expression[i];
                if (ch == '(') depth++;
                else if (ch == ')')
                {
                    if (--depth < 0) return null;
                    if (depth == 0 && close < 0) close = i;
                }
                else if (depth == 0 && i + 1 < expression.Length && expression[i + 1] == ch)
                {
                    if (ch == '|' && or < 0) or = i;
                    if (ch == '&' && and < 0) and = i;
                }
            }
            if (depth != 0) return null;
            if (or >= 0) return Evaluate(expression.Substring(0, or)) | Evaluate(expression.Substring(or + 2));
            if (and >= 0) return Evaluate(expression.Substring(0, and)) & Evaluate(expression.Substring(and + 2));
            if (expression[0] == '(' && close == expression.Length - 1) return Evaluate(expression.Substring(1, close - 1));
            if (expression[0] == '!' && expression.Length > 1 && expression[1] == '(') return !Evaluate(expression.Substring(1));
            var defined = Defined.Match(expression);
            if (defined.Success)
            {
                bool? value = Platform(defined.Groups[2].Success ? defined.Groups[2].Value : defined.Groups[3].Value);
                return defined.Groups[1].Length == 0 ? value : !value;
            }
            if (expression == "0" || expression == "1") return expression == "1";
            return Platform(expression);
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
