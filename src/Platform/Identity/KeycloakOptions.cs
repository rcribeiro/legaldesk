namespace LegalDesk.Platform.Identity;

public sealed class KeycloakOptions
{
    public const string Section = "Identity";

    /// <summary>Realm URL as browsers see it; also the expected token issuer.</summary>
    public string Authority { get; init; } = string.Empty;

    /// <summary>Optional internal discovery URL, when the API reaches Keycloak by another host name.</summary>
    public string? MetadataAddress { get; init; }

    public string Audience { get; init; } = "legaldesk-api";

    public bool RequireHttpsMetadata { get; init; } = true;
}
