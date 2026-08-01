using Microsoft.AspNetCore.Http;
using ZaidProfileRag.Constants;
using ZaidProfileRag.Services;

namespace ZaidProfileRag.Tests;

public class AudioUploadValidatorTests
{
    [Theory]
    [InlineData("audio/webm", true)]
    [InlineData("audio/ogg; codecs=opus", true)]
    [InlineData("audio/wav", true)]
    [InlineData("audio/mpeg", true)]
    [InlineData("audio/mp4", true)]
    [InlineData("application/octet-stream", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsAllowedContentType_RespectsAllowlist(string? contentType, bool expected) =>
        Assert.Equal(expected, AudioUploadValidator.IsAllowedContentType(contentType));

    [Theory]
    [InlineData("audio/wave", "audio/wav")]
    [InlineData("audio/x-wav", "audio/wav")]
    [InlineData("audio/mp3", "audio/mpeg")]
    [InlineData("audio/m4a", "audio/mp4")]
    [InlineData("audio/webm", "audio/webm")]
    public void NormalizeContentType_MapsAliases(string input, string expected) =>
        Assert.Equal(expected, AudioUploadValidator.NormalizeContentType(input));

    [Theory]
    [InlineData("audio/webm", "audio.webm")]
    [InlineData("audio/mpeg", "audio.mp3")]
    [InlineData("audio/mp4", "audio.m4a")]
    public void FilenameForContentType_UsesSafeNames(string contentType, string expected) =>
        Assert.Equal(expected, AudioUploadValidator.FilenameForContentType(contentType));

    [Fact]
    public void MatchesMagicBytes_AcceptsKnownSignaturesAndRejectsJunk()
    {
        Assert.True(AudioUploadValidator.MatchesMagicBytes(Pad([0x1A, 0x45, 0xDF, 0xA3]), "audio/webm"));
        Assert.True(AudioUploadValidator.MatchesMagicBytes(Pad([(byte)'O', (byte)'g', (byte)'g', (byte)'S']), "audio/ogg"));
        Assert.True(AudioUploadValidator.MatchesMagicBytes(
            Pad([(byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0, (byte)'W', (byte)'A', (byte)'V', (byte)'E']),
            "audio/wav"));
        Assert.True(AudioUploadValidator.MatchesMagicBytes(Pad([(byte)'I', (byte)'D', (byte)'3']), "audio/mpeg"));
        Assert.True(AudioUploadValidator.MatchesMagicBytes(
            Pad([0, 0, 0, 0, (byte)'f', (byte)'t', (byte)'y', (byte)'p']),
            "audio/mp4"));

        Assert.False(AudioUploadValidator.MatchesMagicBytes(Pad([1, 2, 3, 4]), "audio/webm"));
        Assert.False(AudioUploadValidator.MatchesMagicBytes(new byte[8], "audio/webm"));
    }

    [Fact]
    public void SanitizeTranscript_StripsControlsCollapsesWhitespaceAndTruncates()
    {
        Assert.Equal(string.Empty, AudioUploadValidator.SanitizeTranscript(null));
        Assert.Equal(string.Empty, AudioUploadValidator.SanitizeTranscript("  "));

        var cleaned = AudioUploadValidator.SanitizeTranscript("hello\n\tworld\u0001!");
        Assert.Equal("hello world!", cleaned);

        var longText = new string('a', ChatLimits.MaxQuestionLength + 50);
        var truncated = AudioUploadValidator.SanitizeTranscript(longText);
        Assert.Equal(ChatLimits.MaxQuestionLength, truncated.Length);
    }

    [Fact]
    public void IsAllowedOrigin_RequiresOriginOrRefererOnAllowlist()
    {
        var allowed = new AllowedOriginOptions([SiteOrigins.Production]);

        var missing = new DefaultHttpContext();
        Assert.False(AudioUploadValidator.IsAllowedOrigin(missing.Request, allowed));

        var withOrigin = new DefaultHttpContext();
        withOrigin.Request.Headers.Origin = SiteOrigins.Production;
        Assert.True(AudioUploadValidator.IsAllowedOrigin(withOrigin.Request, allowed));

        var withReferer = new DefaultHttpContext();
        withReferer.Request.Headers.Referer = SiteOrigins.Production + "/#about";
        Assert.True(AudioUploadValidator.IsAllowedOrigin(withReferer.Request, allowed));

        var evil = new DefaultHttpContext();
        evil.Request.Headers.Origin = "https://evil.example";
        Assert.False(AudioUploadValidator.IsAllowedOrigin(evil.Request, allowed));
    }

    private static byte[] Pad(byte[] prefix)
    {
        var bytes = new byte[Math.Max(12, prefix.Length)];
        prefix.CopyTo(bytes, 0);
        return bytes;
    }
}
