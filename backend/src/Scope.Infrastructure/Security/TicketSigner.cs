using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Scope.Application.Common;
using Scope.Application.Interfaces;
using Scope.Domain.Entities;
using Scope.Infrastructure.Data;

namespace Scope.Infrastructure.Security;

/// HMAC-SHA256 over the ticket code. The key comes from App:TicketSigningKey; when that is not set,
/// a random key is made once and kept in the Settings table, so no secret lives in the code.
public class TicketSigner(ScopeDb db, IOptions<AppOptions> options) : ITicketSigner
{
    const string SettingKey = "TicketSigningKey";
    static string? _cached;
    static readonly object Gate = new();

    string Key()
    {
        if (_cached is not null) return _cached;
        lock (Gate)
        {
            if (_cached is not null) return _cached;
            var fromConfig = options.Value.TicketSigningKey;
            if (!string.IsNullOrWhiteSpace(fromConfig)) return _cached = fromConfig.Trim();
            var row = db.Settings.FirstOrDefault(s => s.Key == SettingKey);
            if (row is null)
            {
                row = new Setting { Key = SettingKey, Value = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) };
                db.Settings.Add(row);
                db.SaveChanges();
            }
            return _cached = row.Value;
        }
    }

    static string Base32(byte[] data)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b; bits += 8;
            while (bits >= 5) { sb.Append(alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
        }
        if (bits > 0) sb.Append(alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    public string Signature(string code)
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(Key()));
        var mac = h.ComputeHash(Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant()));
        return Base32(mac.AsSpan(0, 8).ToArray());
    }

    public string Payload(string code) => $"{code}.{Signature(code)}";

    public bool TryRead(string payload, out string code)
    {
        code = "";
        if (string.IsNullOrWhiteSpace(payload)) return false;
        var text = payload.Trim();
        var dot = text.LastIndexOf('.');
        if (dot < 0) { code = text.ToUpperInvariant(); return false; }
        var candidate = text[..dot].Trim().ToUpperInvariant();
        var sig = text[(dot + 1)..].Trim().ToUpperInvariant();
        code = candidate;
        if (candidate.Length != 12 || sig.Length == 0) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(sig), Encoding.ASCII.GetBytes(Signature(candidate)));
    }
}
