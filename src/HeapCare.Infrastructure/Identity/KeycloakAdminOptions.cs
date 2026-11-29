namespace HeapCare.Infrastructure.Identity;

public sealed class KeycloakAdminOptions
{
    public const string SectionName = "IdentityProvider:Keycloak";

    public bool Enabled { get; set; }
    public string ProviderName { get; set; } = "Keycloak";
    public string BaseUrl { get; set; } = string.Empty;
    public string Realm { get; set; } = "compilecare";
    public string AdminUsername { get; set; } = string.Empty;
    public string AdminPassword { get; set; } = string.Empty;
    public string ExpectedIssuer { get; set; } = string.Empty;
}
