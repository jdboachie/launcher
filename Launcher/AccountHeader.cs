using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Launcher;

/// <summary>
/// The top of the account menu: picture, name, email and organisation. A menu item so it can sit in the MenuFlyout,
/// but disabled, so it can't be clicked and the keyboard steps over it; its look is the AccountHeader style in App.xaml.
/// </summary>
public sealed partial class AccountHeader : MenuFlyoutItem
{
    private AccountInfo? _account;
    private PersonPicture? _picture;
    private TextBlock? _name;
    private TextBlock? _email;
    private TextBlock? _organization;

    internal void Show(AccountInfo account)
    {
        _account = account;
        Update();
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _picture = GetTemplateChild("Picture") as PersonPicture;
        _name = GetTemplateChild("NameText") as TextBlock;
        _email = GetTemplateChild("EmailText") as TextBlock;
        _organization = GetTemplateChild("OrganizationText") as TextBlock;
        Update();
    }

    private void Update()
    {
        if (_account is null) return;
        AutomationProperties.SetName(this, string.Join(", ", new[] { _account.Name, _account.Email, _account.Organization }.OfType<string>()));
        if (_picture is null || _name is null || _email is null || _organization is null) return;

        _picture.DisplayName = _account.Name ?? "";
        _picture.ProfilePicture = _account.Picture;
        Set(_name, _account.Name);
        Set(_email, _account.Email);
        Set(_organization, _account.Organization);
    }

    private static void Set(TextBlock text, string? value)
    {
        text.Text = value ?? "";
        text.Visibility = value is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
