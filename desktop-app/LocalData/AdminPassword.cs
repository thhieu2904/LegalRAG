using System.Security.Cryptography;
using System.Text.Json;

namespace HccLongPhu;

internal sealed record PasswordHash(string Salt, string Hash, int Iterations)
{
    private const int Rounds = 600_000;

    public static PasswordHash Create(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return new(Convert.ToBase64String(salt), Convert.ToBase64String(Derive(password, salt, Rounds)), Rounds);
    }

    public bool Matches(string password)
    {
        try { return Iterations is >= 100_000 and <= 5_000_000 && CryptographicOperations.FixedTimeEquals(Derive(password, Convert.FromBase64String(Salt), Iterations), Convert.FromBase64String(Hash)); }
        catch (FormatException) { return false; }
    }

    private static byte[] Derive(string password, byte[] salt, int rounds) =>
        Rfc2898DeriveBytes.Pbkdf2(password.Normalize(), salt, rounds, HashAlgorithmName.SHA256, 32);

    public static PasswordHash? Load(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<PasswordHash>(File.ReadAllText(path), LocalRules.Json) : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}

/// <summary>
/// The package ships the hash of one password. It opens the app until staff set their own, and
/// afterwards only resets a forgotten one. This stops casual tampering, not an attacker.
/// </summary>
internal sealed class AdminPassword(string shippedFile, string localDirectory, TimeProvider? time = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private int failures;
    private DateTimeOffset blockedUntil;
    private string OwnFile => Path.Combine(localDirectory, "quan-tri.json");

    public bool PackageReady => PasswordHash.Load(shippedFile) is not null;
    public bool HasOwn => PasswordHash.Load(OwnFile) is not null;
    public int SecondsBlocked => Math.Max(0, (int)Math.Ceiling((blockedUntil - clock.GetUtcNow()).TotalSeconds));

    public bool Open(string password) => Try(password, PasswordHash.Load(OwnFile) ?? PasswordHash.Load(shippedFile));

    /// <summary>Checks the shipped password for "Quên mật khẩu".</summary>
    public bool Recover(string password) => Try(password, PasswordHash.Load(shippedFile));

    public static string? Problem(string password) =>
        password.Length is < 8 or > 128 ? "Mật khẩu phải có từ 8 đến 128 ký tự." : null;

    public void Set(string password)
    {
        if (Problem(password) is { } problem) throw new ArgumentException(problem);
        Directory.CreateDirectory(localDirectory);
        var temporary = OwnFile + ".tam";
        File.WriteAllText(temporary, JsonSerializer.Serialize(PasswordHash.Create(password), LocalRules.Json));
        File.Move(temporary, OwnFile, overwrite: true);
    }

    private bool Try(string password, PasswordHash? expected)
    {
        if (SecondsBlocked > 0) return false;
        if (expected?.Matches(password) == true) { failures = 0; return true; }
        if (++failures >= 5) { failures = 0; blockedUntil = clock.GetUtcNow().AddSeconds(30); }
        return false;
    }
}
