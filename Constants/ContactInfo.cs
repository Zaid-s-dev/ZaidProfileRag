namespace ZaidProfileRag.Constants;

public static class ContactInfo
{
    public const string Email = "zaid.s.dev@gmail.com";
    public const string PhoneDisplay = "+923352995065";
    public const string WhatsAppUrl = "https://wa.me/923352995065";
    public const string LinkedInUrl = "https://linkedin.com/in/zaid-s-dev";
    public const string MailtoUrl = "mailto:zaid.s.dev@gmail.com";
    public const string TelUrl = "tel:+923352995065";

    /// <summary>Markdown contact line for assistant answers and out-of-scope replies.</summary>
    public const string MarkdownReachOut =
        "Want to reach him directly? " +
        "[Email](" + MailtoUrl + ") · " +
        "[WhatsApp](" + WhatsAppUrl + ") · " +
        "[Phone](" + TelUrl + ") · " +
        "[LinkedIn](" + LinkedInUrl + ")";

    /// <summary>Markdown contact line for client-side error messages (names Zaid explicitly).</summary>
    public const string MarkdownReachOutNamed =
        "Want to reach Zaid directly? " +
        "[Email](" + MailtoUrl + ") · " +
        "[WhatsApp](" + WhatsAppUrl + ") · " +
        "[Phone](" + TelUrl + ") · " +
        "[LinkedIn](" + LinkedInUrl + ")";

    /// <summary>Plain-text contact line for API/error responses without markdown.</summary>
    public const string PlainReachOut =
        "Want to reach Zaid directly? " +
        "Email: " + Email + " · " +
        "WhatsApp: " + WhatsAppUrl + " · " +
        "Phone: " + PhoneDisplay + " · " +
        "LinkedIn: " + LinkedInUrl;
}
