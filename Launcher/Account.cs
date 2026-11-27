using Microsoft.UI.Xaml.Media.Imaging;
using Windows.System;

namespace Launcher;

/// <summary>The signed-in user's name and account picture, as Start shows them.</summary>
internal static class Account
{
    /// <summary>The display name, and the picture decoded for a circle <paramref name="sizeDips"/> across; either may be missing.</summary>
    public static async Task<(string? Name, BitmapImage? Picture)> Load(int sizeDips)
    {
        var users = await User.FindAllAsync(UserType.LocalUser, UserAuthenticationStatus.LocallyAuthenticated);
        var user = users.FirstOrDefault();
        if (user is null) return (null, null);

        var name = await user.GetPropertyAsync(KnownUserProperties.DisplayName) as string;
        if (string.IsNullOrWhiteSpace(name))
        {
            var first = await user.GetPropertyAsync(KnownUserProperties.FirstName) as string;
            var last = await user.GetPropertyAsync(KnownUserProperties.LastName) as string;
            name = $"{first} {last}".Trim();
        }

        BitmapImage? picture = null;
        var reference = await user.GetPictureAsync(UserPictureSize.Size208x208);
        if (reference is not null)
        {
            using var stream = await reference.OpenReadAsync();
            // Decoded at the size it's drawn (Logical scales with the display), not at 208px.
            picture = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = sizeDips };
            await picture.SetSourceAsync(stream);
        }
        return (string.IsNullOrWhiteSpace(name) ? null : name, picture);
    }
}
