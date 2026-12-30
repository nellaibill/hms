using System.Security.Claims;

namespace HMS.Shared.Infrastructure;

/// <summary>
/// ADR-232: which permission catalog a sign-in's "Permission" claims were issued against.
/// Hospital tokens never expire (ADR-131), so a session signed in before a permission was split
/// into finer ones keeps only the old, coarser keys until the user signs in again. A token with
/// no version claim is such a session: a module that split a permission reads it through
/// <see cref="IsLegacyPermissionToken"/> and grants what the old key used to allow, so the
/// update changes nothing for anyone already signed in.
/// </summary>
public static class PermissionClaims
{
    /// <summary>The claim JwtTokenGenerator adds to every hospital token it issues.</summary>
    public const string VersionClaimType = "PermissionsVersion";

    /// <summary>2 = the billing permissions are split by service, Edit Bill and Cancel Bill
    /// (ADR-232). Tokens from before carry no version claim at all.</summary>
    public const int CurrentVersion = 2;

    /// <summary>True for a token issued before <see cref="CurrentVersion"/> 2, i.e. without the
    /// version claim.</summary>
    public static bool IsLegacyPermissionToken(this ClaimsPrincipal user)
        => !int.TryParse(user.FindFirst(VersionClaimType)?.Value, out var version) || version < CurrentVersion;
}
