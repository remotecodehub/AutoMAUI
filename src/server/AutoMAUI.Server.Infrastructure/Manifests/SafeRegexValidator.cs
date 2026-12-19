using System.Text.RegularExpressions;

namespace AutoMAUI.Server.Infrastructure.Manifests;

/// <summary>
/// Enforces the <c>manifestValidation.regexSafety</c> rules: bounded pattern length, prohibited backtracking constructs,
/// non-backtracking engine compilation, and bounded match timeouts to prevent ReDoS.
/// </summary>
internal static partial class SafeRegexValidator
{
    /// <summary>
    /// Default match timeout enforced for every user-supplied regex evaluation.
    /// </summary>
    internal static readonly TimeSpan DefaultMatchTimeout = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Validates a user-supplied regular expression pattern against length, construct, and non-backtracking engine safety rules.
    /// </summary>
    /// <param name="pattern">The candidate regular expression pattern.</param>
    /// <param name="maxPatternLength">The maximum permitted pattern length from <c>manifestValidation.regexSafety</c>.</param>
    /// <param name="failureReason">When invalid, contains a safe diagnostic reason.</param>
    /// <returns><see langword="true"/> when the pattern is safe and compiles under <see cref="RegexOptions.NonBacktracking"/>.</returns>
    public static bool TryValidatePattern(string? pattern, int maxPatternLength, out string? failureReason)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            failureReason = "Regular expression pattern must not be empty.";
            return false;
        }

        if (pattern.Length > maxPatternLength)
        {
            failureReason = $"Regular expression pattern exceeds maximum length of {maxPatternLength} characters.";
            return false;
        }

        if (HasProhibitedConstructs(pattern, out var constructReason))
        {
            failureReason = constructReason;
            return false;
        }

        if (HasNestedQuantifiers(pattern))
        {
            failureReason = "Regular expression contains nested quantifiers prohibited for ReDoS safety.";
            return false;
        }

        try
        {
            _ = new Regex(
                pattern,
                RegexOptions.NonBacktracking | RegexOptions.CultureInvariant,
                DefaultMatchTimeout);
        }
        catch (NotSupportedException)
        {
            failureReason = "Regular expression uses constructs unsupported by the non-backtracking regex engine.";
            return false;
        }
        catch (ArgumentException)
        {
            failureReason = "Regular expression syntax is invalid.";
            return false;
        }

        failureReason = null;
        return true;
    }

    /// <summary>
    /// Evaluates a validated regular expression against an input string with non-backtracking execution and a strict timeout.
    /// </summary>
    /// <param name="pattern">The regular expression pattern.</param>
    /// <param name="input">The input string to match.</param>
    /// <param name="maxPatternLength">The maximum allowed pattern length.</param>
    /// <param name="isMatch">Set to whether the input matched the pattern.</param>
    /// <param name="failureReason">Set when the pattern is unsafe or matching times out.</param>
    /// <returns><see langword="true"/> if evaluation completed safely; otherwise <see langword="false"/>.</returns>
    public static bool TryIsMatch(
        string pattern,
        string input,
        int maxPatternLength,
        out bool isMatch,
        out string? failureReason)
    {
        isMatch = false;

        if (!TryValidatePattern(pattern, maxPatternLength, out failureReason))
        {
            return false;
        }

        try
        {
            var regex = new Regex(
                pattern,
                RegexOptions.NonBacktracking | RegexOptions.CultureInvariant,
                DefaultMatchTimeout);

            isMatch = regex.IsMatch(input);
            failureReason = null;
            return true;
        }
        catch (RegexMatchTimeoutException)
        {
            failureReason = "Regular expression evaluation exceeded the maximum permitted match timeout.";
            return false;
        }
        catch (Exception)
        {
            failureReason = "Regular expression could not be evaluated safely.";
            return false;
        }
    }

    /// <summary>
    /// Detects prohibited regex constructs (lookahead, lookbehind, atomic groups, backreferences, recursive/balancing groups).
    /// </summary>
    /// <param name="pattern">The pattern to inspect.</param>
    /// <param name="reason">The diagnostic reason when prohibited constructs are found.</param>
    /// <returns><see langword="true"/> if prohibited constructs are present.</returns>
    private static bool HasProhibitedConstructs(string pattern, out string? reason)
    {
        if (pattern.Contains("(?=", StringComparison.Ordinal) ||
            pattern.Contains("(?!", StringComparison.Ordinal))
        {
            reason = "Regular expression lookahead constructs are prohibited.";
            return true;
        }

        if (pattern.Contains("(?<=", StringComparison.Ordinal) ||
            pattern.Contains("(?<!", StringComparison.Ordinal))
        {
            reason = "Regular expression lookbehind constructs are prohibited.";
            return true;
        }

        if (pattern.Contains("(?>", StringComparison.Ordinal))
        {
            reason = "Regular expression atomic groups are prohibited.";
            return true;
        }

        if (pattern.Contains("(?R", StringComparison.Ordinal) ||
            pattern.Contains("(?0", StringComparison.Ordinal) ||
            BalancingGroupRegex().IsMatch(pattern))
        {
            reason = "Recursive or balancing group constructs are prohibited.";
            return true;
        }

        if (BackreferenceRegex().IsMatch(pattern))
        {
            reason = "Regular expression backreferences are prohibited.";
            return true;
        }

        reason = null;
        return false;
    }

    /// <summary>
    /// Detects nested quantifiers such as <c>(a+)+</c>, <c>(a*)*</c>, <c>(\w+){2,}</c>, or <c>(a+b?)+</c> outside character classes.
    /// </summary>
    /// <param name="pattern">The regex pattern.</param>
    /// <returns><see langword="true"/> when a quantified group contains an inner quantifier.</returns>
    private static bool HasNestedQuantifiers(string pattern)
    {
        var groupHasQuantifier = new Stack<bool>();
        var inCharClass = false;
        var escaped = false;

        for (var i = 0; i < pattern.Length; i++)
        {
            var ch = pattern[i];
            if (escaped)
            {
                escaped = false;
                continue;
            }

            if (ch == '\\')
            {
                escaped = true;
                continue;
            }

            if (inCharClass)
            {
                if (ch == ']')
                {
                    inCharClass = false;
                }

                continue;
            }

            if (ch == '[')
            {
                inCharClass = true;
                continue;
            }

            if (ch == '(')
            {
                groupHasQuantifier.Push(false);
                continue;
            }

            if (ch == ')')
            {
                var innerHadQuantifier = groupHasQuantifier.Count > 0 && groupHasQuantifier.Pop();
                var nextIsQuantifier = i + 1 < pattern.Length && IsQuantifierStart(pattern[i + 1]);
                if (innerHadQuantifier && nextIsQuantifier)
                {
                    return true;
                }

                if ((innerHadQuantifier || nextIsQuantifier) && groupHasQuantifier.Count > 0)
                {
                    groupHasQuantifier.Pop();
                    groupHasQuantifier.Push(true);
                }

                continue;
            }

            if (IsQuantifierStart(ch) && groupHasQuantifier.Count > 0)
            {
                groupHasQuantifier.Pop();
                groupHasQuantifier.Push(true);
            }
        }

        return false;
    }

    /// <summary>
    /// Returns whether the character starts a regex quantifier.
    /// </summary>
    /// <param name="ch">The character to test.</param>
    /// <returns><see langword="true"/> for <c>*</c>, <c>+</c>, <c>?</c>, or <c>{</c>.</returns>
    private static bool IsQuantifierStart(char ch) => ch is '*' or '+' or '?' or '{';

    /// <summary>
    /// Matches numbered or named backreferences such as <c>\1</c> or <c>\k&lt;name&gt;</c>.
    /// </summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex(@"(?<!\\)\\(?:[1-9]|k<[^>]+>)", RegexOptions.CultureInvariant, 100)]
    private static partial Regex BackreferenceRegex();

    /// <summary>
    /// Matches .NET balancing group definitions such as <c>(?&lt;a-b&gt;)</c>.
    /// </summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex(@"\(\?<[A-Za-z0-9_]*-[A-Za-z0-9_]+>", RegexOptions.CultureInvariant, 100)]
    private static partial Regex BalancingGroupRegex();
}
