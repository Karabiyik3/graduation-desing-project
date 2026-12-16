namespace Erp.Api.Configuration;

/// <summary>Outbound integrations. Every part is optional; an unconfigured part is reported as disabled and nothing is sent.</summary>
public sealed class IntegrationOptions
{
    public const string SectionName = "Integrations";
    /// <summary>Web client address used in e-mail links, e.g. http://127.0.0.1:5173.</summary>
    public string AppBaseUrl { get; set; } = "http://127.0.0.1:5173";
    public SmtpOptions Smtp { get; set; } = new();
    public GoogleOptions Google { get; set; } = new();
    /// <summary>Slack or Microsoft Teams incoming-webhook URL for short notifications.</summary>
    public string? ChatWebhookUrl { get; set; }
    public bool ExchangeRates { get; set; } = true;
    public bool WeeklyDigest { get; set; } = true;
    /// <summary>Background sender; tests switch it off and drive the outbox explicitly.</summary>
    public bool RunWorker { get; set; } = true;

    public sealed class SmtpOptions
    {
        public string? Host { get; set; }
        public int Port { get; set; } = 1025;
        public bool UseTls { get; set; }
        public string? UserName { get; set; }
        public string? Password { get; set; }
        public string From { get; set; } = "erp@erp.invalid";
        public bool Enabled => !string.IsNullOrWhiteSpace(Host);
    }

    public sealed class GoogleOptions
    {
        public string? ClientId { get; set; }
        public string? ClientSecret { get; set; }
        /// <summary>Offline refresh token of the organiser account (see scripts/google-oauth.py).</summary>
        public string? RefreshToken { get; set; }
        public string CalendarId { get; set; } = "primary";
        public bool Enabled => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret) && !string.IsNullOrWhiteSpace(RefreshToken);
    }
}
