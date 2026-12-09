using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ottoman.Application.Auth;

/// <summary>
/// The one-time code that confirms a new e-mail address: six digits, valid for five minutes, a few wrong guesses
/// allowed. Pure rules; the service keeps the <see cref="State"/> next to the account and spends it once.
/// </summary>
public static class EmailChangeCodes
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    public const int MaxAttempts = 5;
    public const int Digits = 6;

    /// <summary>What is stored: the address it is for, a hash of the code (never the code), when it ends, wrong guesses so far.</summary>
    public record State(string Email, string Hash, DateTime ExpiresUtc, int Attempts)
    {
        public string ToJson() => JsonSerializer.Serialize(this);

        public static State? Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return JsonSerializer.Deserialize<State>(json); }
            catch (JsonException) { return null; }
        }
    }

    public static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    public static bool LooksLikeCode(string? code) =>
        code is { Length: Digits } && code.All(char.IsAsciiDigit);

    public static State Issue(string userId, string email, string code, DateTime nowUtc) =>
        new(email, Hash(userId, email, code), nowUtc + Lifetime, 0);

    public static string Hash(string userId, string email, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{userId}|{email.ToLowerInvariant()}|{code}")));

    public enum Verdict { Accepted, Wrong, Expired, TooManyTries, OtherAddress }

    public static Verdict Check(State state, string userId, string email, string code, DateTime nowUtc)
    {
        if (!string.Equals(state.Email, email, StringComparison.OrdinalIgnoreCase)) return Verdict.OtherAddress;
        if (nowUtc >= state.ExpiresUtc) return Verdict.Expired;
        if (state.Attempts >= MaxAttempts) return Verdict.TooManyTries;
        var given = Encoding.UTF8.GetBytes(Hash(userId, email, code));
        var wanted = Encoding.UTF8.GetBytes(state.Hash);
        return CryptographicOperations.FixedTimeEquals(given, wanted) ? Verdict.Accepted : Verdict.Wrong;
    }

    /// <summary>True when one more wrong guess would use up the last attempt (the code is then spent).</summary>
    public static bool Exhausted(State afterWrongGuess) => afterWrongGuess.Attempts >= MaxAttempts;
}
