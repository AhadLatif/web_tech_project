namespace Api.Common;

public sealed class FrontendOptions
{
    public const string SectionName = "Frontend";
    public string Origin { get; set; } = "http://localhost:5173";
}

public sealed class EmailOptions
{
    public const string SectionName = "Email";
    public string SmtpHost { get; set; } = "localhost";
    public int SmtpPort { get; set; } = 1025;
    public string FromAddress { get; set; } = "no-reply@webtech.local";
    public string FromName { get; set; } = "WEB Tech Project";
    public string? Username { get; set; }
    public string? Password { get; set; }
    public bool UseSsl { get; set; }
}

public sealed class GoogleAuthOptions
{
    public const string SectionName = "GoogleAuth";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
}

