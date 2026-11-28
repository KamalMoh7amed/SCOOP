namespace Scope.Application.Interfaces;

public interface IFileStorage
{
    /// Saves the content under a generated name and returns that name.
    Task<string> SaveAsync(Stream content, string extension);
    /// Resolves a stored name to a full path, or null when the name is unsafe or missing.
    string? GetFullPath(string stored);
}
