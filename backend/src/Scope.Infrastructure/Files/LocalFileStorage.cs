using Scope.Application.Interfaces;

namespace Scope.Infrastructure.Files;

/// Stores uploaded files on local disk under a single folder; names are random, never user supplied.
public class LocalFileStorage(string uploadsDir) : IFileStorage
{
    public async Task<string> SaveAsync(Stream content, string extension)
    {
        Directory.CreateDirectory(uploadsDir);
        var stored = $"{Guid.NewGuid():N}{extension}";
        await using var fs = File.Create(Path.Combine(uploadsDir, stored));
        await content.CopyToAsync(fs);
        return stored;
    }

    public string? GetFullPath(string stored)
    {
        if (stored.Contains('/') || stored.Contains('\\') || stored.Contains("..")) return null;
        var path = Path.Combine(uploadsDir, stored);
        return File.Exists(path) ? path : null;
    }
}
