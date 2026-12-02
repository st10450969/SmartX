using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace SmartX.Api.Data;

// Validates, classifies and encrypts uploaded sensor files, and decrypts them again on download.
public class UploadVault
{
    public const long MaxBytes = 5 * 1024 * 1024;
    public static readonly string[] DocumentTypes = { "Configuration", "Photo", "Log", "Other" };

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".json"] = "application/json",
        [".txt"] = "text/plain",
        [".log"] = "text/plain",
        [".cfg"] = "text/plain",
        [".conf"] = "text/plain",
        [".csv"] = "text/csv",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".pdf"] = "application/pdf",
    };

    private readonly IDataProtector _protector;
    private readonly string _folder;

    public UploadVault(IDataProtectionProvider provider, IWebHostEnvironment env)
    {
        _protector = provider.CreateProtector("SmartX.Uploads.v1");
        _folder = Path.Combine(env.ContentRootPath, "uploads");
        Directory.CreateDirectory(_folder);
    }

    public static string NormaliseType(string? docType) =>
        DocumentTypes.FirstOrDefault(t => t.Equals(docType?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Other";

    public static string CleanName(string? fileName)
    {
        var name = Path.GetFileName(fileName ?? "");
        return name.Length > 100 ? name[^100..] : name;
    }

    public static string ContentTypeFor(string fileName) =>
        ContentTypes.TryGetValue(Path.GetExtension(fileName), out var type) ? type : "application/octet-stream";

    // Returns an error message, or null when the upload is acceptable.
    public async Task<string?> ValidateAsync(IFormFile file, string? docType)
    {
        if (file.Length == 0) return "The file is empty.";
        if (file.Length > MaxBytes) return $"The file is larger than {MaxBytes / (1024 * 1024)} MB.";

        var extension = Path.GetExtension(CleanName(file.FileName));
        if (string.IsNullOrEmpty(extension) || !ContentTypes.ContainsKey(extension))
            return $"File type not allowed. Allowed types: {string.Join(", ", ContentTypes.Keys.OrderBy(k => k))}.";

        if (!string.IsNullOrWhiteSpace(docType) &&
            !DocumentTypes.Contains(docType.Trim(), StringComparer.OrdinalIgnoreCase))
            return $"Document type must be one of: {string.Join(", ", DocumentTypes)}.";

        // Check the real file signature so a renamed file cannot pass as an image or PDF.
        var header = new byte[8];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAsync(header.AsMemory(0, header.Length));
        if (!SignatureMatches(extension, header, read))
            return "The file contents do not match its extension.";

        return null;
    }

    private static bool SignatureMatches(string extension, byte[] header, int read)
    {
        static bool StartsWith(byte[] h, int count, params byte[] signature) =>
            count >= signature.Length && signature.Select((b, i) => h[i] == b).All(match => match);

        return extension.ToLowerInvariant() switch
        {
            ".png" => StartsWith(header, read, 0x89, 0x50, 0x4E, 0x47),
            ".jpg" or ".jpeg" => StartsWith(header, read, 0xFF, 0xD8, 0xFF),
            ".pdf" => StartsWith(header, read, 0x25, 0x50, 0x44, 0x46),
            _ => true,
        };
    }

    // Encrypts the file and stores it under a generated name. Returns that name and the original size.
    public async Task<(string StoredName, long Size)> SaveAsync(IFormFile file)
    {
        await using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer);

        var encrypted = _protector.Protect(buffer.ToArray());
        var storedName = $"{Guid.NewGuid():N}.bin";
        await File.WriteAllBytesAsync(Path.Combine(_folder, storedName), encrypted);
        return (storedName, file.Length);
    }

    // Returns the decrypted bytes, or null when the stored file is missing.
    // Throws CryptographicException when the encryption key is no longer available.
    public async Task<byte[]?> ReadAsync(string storedName)
    {
        var path = Path.Combine(_folder, Path.GetFileName(storedName));
        if (!File.Exists(path)) return null;
        return _protector.Unprotect(await File.ReadAllBytesAsync(path));
    }

    public void Delete(string? storedName)
    {
        if (string.IsNullOrEmpty(storedName)) return;
        var path = Path.Combine(_folder, Path.GetFileName(storedName));
        if (File.Exists(path)) File.Delete(path);
    }
}