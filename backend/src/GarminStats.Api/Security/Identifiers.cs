using System.Text.RegularExpressions;

namespace GarminStats.Api.Security;

/// <summary>An account identifier is either an email address or a plain username (for people without email).</summary>
public static partial class Identifiers
{
    public const string Invalid = "Enter a valid email or a username (3–50 characters: letters, numbers, dot, hyphen and underscore).";

    public const string InvalidUserName = "The username must be 3–50 characters: letters, numbers, dot, hyphen and underscore.";

    public static bool IsPlainUserName(string s) => UserRx().IsMatch(s);
    public static bool IsValidEmail(string s) => s.Length <= 254 && EmailRx().IsMatch(s);

    public static bool IsEmail(string s) => s.Contains('@');

    public static bool IsValid(string s) =>
        s.Length <= 254 && (IsEmail(s) ? EmailRx().IsMatch(s) : UserRx().IsMatch(s));

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")] private static partial Regex EmailRx();
    [GeneratedRegex(@"^[A-Za-z0-9._-]{3,50}$")] private static partial Regex UserRx();
}
