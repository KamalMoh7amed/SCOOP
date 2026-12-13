using System.Security.Cryptography;

namespace Scope.Application.Common;

/// <summary>Short, unambiguous codes for public links (no 0/O/1/I) and opaque tokens for guests.</summary>
public static class PublicCode
{
    const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string New(int length = 8) =>
        new(Enumerable.Range(0, length).Select(_ => Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]).ToArray());

    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
}
