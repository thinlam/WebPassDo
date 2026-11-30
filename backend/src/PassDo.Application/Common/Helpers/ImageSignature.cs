namespace PassDo.Application.Common.Helpers;

/// <summary>BR-SEC-03: the file's magic bytes must match the declared image type.</summary>
public static class ImageSignature
{
    public static async Task<bool> MatchesAsync(Stream stream, string contentType, CancellationToken ct)
    {
        if (!stream.CanSeek)
        {
            return false;
        }

        var header = new byte[12];
        stream.Position = 0;
        var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        stream.Position = 0;

        if (read < header.Length)
        {
            return false;
        }

        return contentType.ToLowerInvariant() switch
        {
            "image/jpeg" or "image/jpg" => header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            "image/png" => header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47,
            "image/gif" => header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x38,
            "image/webp" => header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46
                            && header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50,
            _ => false
        };
    }
}
