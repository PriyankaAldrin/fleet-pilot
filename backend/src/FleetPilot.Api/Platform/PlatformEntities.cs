namespace FleetPilot.Api.Platform;

/// <summary>A company that uses the app. Its drivers, bookings and shifts live in its own database.</summary>
public class Client
{
    public int Id { get; set; }
    /// <summary>Short code typed on the app's sign in screen, e.g. "royal-limo".</summary>
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string TimeZone { get; set; } = "Asia/Dubai";
    /// <summary>AES-GCM encrypted with Master:EncryptionKey. Never shown or logged.</summary>
    public string ConnectionStringEncrypted { get; set; } = string.Empty;
    /// <summary>SHA-256 of the dispatch API key. The key itself is shown once and not stored.</summary>
    public string? ApiKeyHash { get; set; }
    public DateTime? ApiKeyCreatedAt { get; set; }
    public DateTime? TablesReadyAt { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}

/// <summary>Someone who can sign in to the client panel. Not related to any client's own users.</summary>
public class PanelUser
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
