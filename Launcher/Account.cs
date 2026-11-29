using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Win32;
using Windows.System;

namespace Launcher;

/// <summary>The signed-in user as Start shows them: name, email, organisation and picture. Any of them may be missing.</summary>
internal sealed record AccountInfo(string? Name, string? Email, string? Organization, BitmapImage? Picture);

internal static class Account
{
    /// <summary>Reads the account, with the picture decoded for a circle <paramref name="sizeDips"/> across.</summary>
    public static async Task<AccountInfo?> Load(int sizeDips)
    {
        var users = await User.FindAllAsync(UserType.LocalUser, UserAuthenticationStatus.LocallyAuthenticated);
        var user = users.FirstOrDefault();
        if (user is null) return null;

        var name = await user.GetPropertyAsync(KnownUserProperties.DisplayName) as string;
        if (string.IsNullOrWhiteSpace(name))
        {
            var first = await user.GetPropertyAsync(KnownUserProperties.FirstName) as string;
            var last = await user.GetPropertyAsync(KnownUserProperties.LastName) as string;
            name = $"{first} {last}".Trim();
        }

        // The Microsoft or work account's address; empty for a local account.
        var email = await user.GetPropertyAsync(KnownUserProperties.AccountName) as string;
        var organization = await Task.Run(() => OrganizationOf(email));

        BitmapImage? picture = null;
        var reference = await user.GetPictureAsync(UserPictureSize.Size208x208);
        if (reference is not null)
        {
            using var stream = await reference.OpenReadAsync();
            // Decoded at the size it's drawn (Logical scales with the display), not at 208px.
            picture = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = sizeDips };
            await picture.SetSourceAsync(stream);
        }
        return new AccountInfo(Blank(name), Blank(email), organization, picture);
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <summary>
    /// The organisation (Microsoft Entra tenant) the PC is joined to, as Start and dsregcmd show it, but only when
    /// <paramref name="email"/> is the account that joined it: a personal account on a PC with a work account
    /// added has no organisation of its own.
    /// </summary>
    private static unsafe string? OrganizationOf(string? email)
    {
        if (string.IsNullOrEmpty(email)) return null;
        if (PInvoke.NetGetAadJoinInformation(null, out var join).Failed || join is null) return null;
        try
        {
            var joinedBy = join->pUserInfo is not null ? join->pUserInfo->pszUserEmail.ToString() : join->pszJoinUserEmail.ToString();
            if (!string.Equals(joinedBy, email, StringComparison.OrdinalIgnoreCase)) return null;
            return Blank(join->pszTenantDisplayName.ToString());
        }
        finally
        {
            PInvoke.NetFreeAadJoinInformation(join);
        }
    }
}
