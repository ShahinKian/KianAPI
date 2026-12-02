using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Kian.Core.Services.Mvc;

public class FileUpladService(IWebHostEnvironment environment, IConfiguration configuration) : IFileUpladService
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".mp3", ".wav", ".m4a", ".aac", ".ogg", ".mp4", ".webm", ".vtt", ".srt"
    };

    public async Task<string> FileUpload(IFormFile file, string location)
    {
        if (file is null || file.Length == 0) return string.Empty;
        var maximum = configuration.GetValue<long?>("Storage:MaxUploadBytes") ?? 104857600L;
        var extension = Path.GetExtension(file.FileName);
        if (maximum <= 0 || file.Length > maximum || !AllowedExtensions.Contains(extension))
            throw new InvalidOperationException("Unsupported file or upload size.");
        if (string.IsNullOrWhiteSpace(location) || location.Any(ch => !char.IsAsciiLetterOrDigit(ch)))
            throw new ArgumentException("Invalid storage category.", nameof(location));
        var root = Path.GetFullPath(configuration["Storage:PrivateRoot"] ??
            Path.Combine(environment.ContentRootPath, "PrivateMedia"));
        if (!string.IsNullOrWhiteSpace(environment.WebRootPath))
        {
            var web = Path.TrimEndingDirectorySeparator(Path.GetFullPath(environment.WebRootPath));
            if (string.Equals(root, web, StringComparison.OrdinalIgnoreCase) ||
                root.StartsWith(web + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Private storage must be outside the web root.");
        }
        var month = DateTime.UtcNow.ToString("yyyyMM", System.Globalization.CultureInfo.InvariantCulture);
        var directory = Path.Combine(root, month, location);
        Directory.CreateDirectory(directory);
        var name = Guid.NewGuid().ToString("N") + extension.ToLowerInvariant();
        var path = Path.Combine(directory, name);
        try
        {
            await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await file.CopyToAsync(stream);
        }
        catch
        {
            File.Delete(path);
            throw;
        }
        return $"/Uploads/{month}/{location}/{name}";
    }
}
