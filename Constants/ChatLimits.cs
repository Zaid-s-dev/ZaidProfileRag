namespace GetToKnowZaid.Constants;

public static class ChatLimits
{
    public const int MaxQuestionLength = 500;

    /// <summary>Max multipart audio body (1 MB), excluding form overhead.</summary>
    public const long MaxAudioUploadBytes = 1 * 1024 * 1024;

    /// <summary>Reject tiny junk uploads.</summary>
    public const int MinAudioUploadBytes = 1024;

    /// <summary>Extra headroom for multipart boundaries/headers around the file.</summary>
    public const long MaxAudioMultipartBytes = MaxAudioUploadBytes + 64 * 1024;

    public const int MaxRecordingSeconds = 30;
    public const int TranscriptionTimeoutSeconds = 25;
}
