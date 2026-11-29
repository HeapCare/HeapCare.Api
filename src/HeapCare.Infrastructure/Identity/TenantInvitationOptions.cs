namespace HeapCare.Infrastructure.Identity;

public sealed class TenantInvitationOptions
{
    public const string SectionName = "IdentityProvider";

    public bool ExposeLocalInvitationSecret { get; set; }
    public int DefaultExpiryDays { get; set; } = 7;
    public int MaximumExpiryDays { get; set; } = 30;
}
