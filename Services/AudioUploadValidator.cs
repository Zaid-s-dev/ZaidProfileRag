using System.Text;
using ZaidProfileRag.Constants;

namespace ZaidProfileRag.Services;

public static class AudioUploadValidator
{
    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "audio/webm",
        "audio/ogg",
        "audio/wav",
        "audio/wave",
        "audio/x-wav",
        "audio/mpeg",
        "audio/mp3",
        "audio/mp4",
        "audio/m4a",
        "audio/x-m4a",
    };

    public static bool IsAllowedContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
            return false;

        var mime = contentType.Split(';', 2)[0].Trim();
        return AllowedContentTypes.Contains(mime);
    }

    public static string NormalizeContentType(string contentType)
    {
        var mime = contentType.Split(';', 2)[0].Trim().ToLowerInvariant();
        return mime switch
        {
            "audio/wave" or "audio/x-wav" => "audio/wav",
            "audio/mp3" => "audio/mpeg",
            "audio/m4a" or "audio/x-m4a" => "audio/mp4",
            _ => mime,
        };
    }

    public static string FilenameForContentType(string contentType) =>
        NormalizeContentType(contentType) switch
        {
            "audio/webm" => "audio.webm",
            "audio/ogg" => "audio.ogg",
            "audio/wav" => "audio.wav",
            "audio/mpeg" => "audio.mp3",
            "audio/mp4" => "audio.m4a",
            _ => "audio.bin",
        };

    public static bool MatchesMagicBytes(ReadOnlySpan<byte> data, string contentType)
    {
        if (data.Length < 12)
            return false;

        return NormalizeContentType(contentType) switch
        {
            "audio/webm" => IsWebm(data),
            "audio/ogg" => IsOgg(data),
            "audio/wav" => IsWav(data),
            "audio/mpeg" => IsMp3(data),
            "audio/mp4" => IsMp4Family(data),
            _ => false,
        };
    }

    public static string SanitizeTranscript(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.Trim())
        {
            if (ch is '\n' or '\r' or '\t')
            {
                sb.Append(' ');
                continue;
            }

            if (char.IsControl(ch))
                continue;

            sb.Append(ch);
        }

        var cleaned = string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length <= ChatLimits.MaxQuestionLength)
            return cleaned;

        return cleaned[..ChatLimits.MaxQuestionLength].TrimEnd();
    }

    public static bool IsAllowedOrigin(HttpRequest request, AllowedOriginOptions allowedOrigins)
    {
        if (request.Headers.TryGetValue("Origin", out var originValues))
        {
            var origin = originValues.FirstOrDefault();
            return allowedOrigins.Contains(origin);
        }

        if (request.Headers.TryGetValue("Referer", out var refererValues))
        {
            var referer = refererValues.FirstOrDefault();
            return allowedOrigins.Contains(referer);
        }

        // Browsers always send Origin on POST fetch. Missing both is non-browser;
        // reject so this endpoint is not a free anonymous Whisper proxy.
        return false;
    }

    private static bool IsWebm(ReadOnlySpan<byte> data) =>
        data[0] == 0x1A && data[1] == 0x45 && data[2] == 0xDF && data[3] == 0xA3;

    private static bool IsOgg(ReadOnlySpan<byte> data) =>
        data[0] == (byte)'O' && data[1] == (byte)'g' && data[2] == (byte)'g' && data[3] == (byte)'S';

    private static bool IsWav(ReadOnlySpan<byte> data) =>
        data[0] == (byte)'R' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'F'
        && data[8] == (byte)'W' && data[9] == (byte)'A' && data[10] == (byte)'V' && data[11] == (byte)'E';

    private static bool IsMp3(ReadOnlySpan<byte> data)
    {
        if (data[0] == (byte)'I' && data[1] == (byte)'D' && data[2] == (byte)'3')
            return true;

        // MPEG frame sync
        return data[0] == 0xFF && (data[1] & 0xE0) == 0xE0;
    }

    private static bool IsMp4Family(ReadOnlySpan<byte> data)
    {
        // ....ftyp
        if (data.Length < 8)
            return false;

        return data[4] == (byte)'f' && data[5] == (byte)'t' && data[6] == (byte)'y' && data[7] == (byte)'p';
    }
}
