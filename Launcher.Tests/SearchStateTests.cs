using Launcher;

namespace Launcher.Tests;

public class SearchStateTests
{
    private static readonly SearchState Start = SearchState.Everything;

    // The filters' tokens, then the one being picked for (typed into), nameless.
    private static string Tokens(SearchState state) =>
        string.Join(" | ", state.Filters.Select(f => $"{f.Role} {f.Name}").Concat(state.Picking is { } role ? [role.ToString()] : []));

    [Fact]
    public void EverythingHasNoModeAndNoTokens()
    {
        Assert.Equal(SearchMode.All, Start.Mode);
        Assert.Null(Start.Picking);
        Assert.Empty(Start.Filters);
        Assert.Equal("", Tokens(Start));
    }

    [Fact]
    public void AModeIsEntered()
    {
        var files = Start.Enter(SearchMode.Files, null);
        Assert.Equal(SearchMode.Files, files.Mode);
        Assert.Equal("", Tokens(files));
    }

    [Fact]
    public void FromStartsPickingWhoItsFromInMail()
    {
        var from = Start.Enter(SearchMode.Mail, MailRole.From);
        Assert.Equal(SearchMode.Mail, from.Mode);
        Assert.Equal(MailRole.From, from.Picking);
        Assert.Equal("From", Tokens(from));
    }

    [Fact]
    public void PickingSomeoneMakesTheFilter()
    {
        var picked = Start.Enter(SearchMode.Mail, MailRole.From).Pick("Abena Mensah", "abena@contoso.com");
        Assert.Null(picked.Picking);
        Assert.Equal([new MailFilter(MailRole.From, "Abena Mensah", "abena@contoso.com")], picked.Filters);
        Assert.Equal("From Abena Mensah", Tokens(picked));
    }

    [Fact]
    public void PickingWhenNotPickingChangesNothing()
    {
        var mail = Start.Enter(SearchMode.Mail, null);
        Assert.Same(mail, mail.Pick("Abena Mensah", "abena@contoso.com"));
    }

    [Fact]
    public void FromAndToChainInEitherOrder()
    {
        var fromThenTo = Start.Enter(SearchMode.Mail, MailRole.From).Pick("Abena", "abena@contoso.com")
            .Enter(SearchMode.Mail, MailRole.To).Pick("Kofi", "kofi@contoso.com");
        Assert.Equal("From Abena | To Kofi", Tokens(fromThenTo));

        var toThenFrom = Start.Enter(SearchMode.Mail, MailRole.To).Pick("Kofi", "kofi@contoso.com")
            .Enter(SearchMode.Mail, MailRole.From).Pick("Abena", "abena@contoso.com");
        Assert.Equal("To Kofi | From Abena", Tokens(toThenFrom));
    }

    [Fact]
    public void WhileTheSecondIsPickedTheFirstStays() =>
        Assert.Equal("From Abena | To",
            Tokens(Start.Enter(SearchMode.Mail, MailRole.From).Pick("Abena", "abena@contoso.com").Enter(SearchMode.Mail, MailRole.To)));

    [Fact]
    public void ASecondFromTakesTheFirstsPlace()
    {
        var state = Start.Enter(SearchMode.Mail, MailRole.From).Pick("Abena", "abena@contoso.com")
            .Enter(SearchMode.Mail, MailRole.To).Pick("Kofi", "kofi@contoso.com")
            .Enter(SearchMode.Mail, MailRole.From);
        Assert.Equal("To Kofi | From", Tokens(state));
    }

    [Fact]
    public void MailTypedInMailKeepsTheFilters()
    {
        var state = Start.Enter(SearchMode.Mail, MailRole.From).Pick("Abena", "abena@contoso.com").Enter(SearchMode.Mail, null);
        Assert.Equal("From Abena", Tokens(state));
    }

    [Fact]
    public void MailTypedWhilePickingStopsPicking() =>
        Assert.Equal("", Tokens(Start.Enter(SearchMode.Mail, MailRole.From).Enter(SearchMode.Mail, null)));

    [Fact]
    public void AnotherModeDropsTheFilters()
    {
        var files = Start.Enter(SearchMode.Mail, MailRole.From).Pick("Abena", "abena@contoso.com").Enter(SearchMode.Files, null);
        Assert.Equal(SearchMode.Files, files.Mode);
        Assert.Empty(files.Filters);
    }

    [Fact]
    public void ARoleOutsideMailIsIgnored() => Assert.Null(Start.Enter(SearchMode.Files, MailRole.From).Picking);

    [Fact]
    public void BackTakesOffTheLastTokenThenTheMode()
    {
        var state = Start.Enter(SearchMode.Mail, MailRole.From).Pick("Abena", "abena@contoso.com").Enter(SearchMode.Mail, MailRole.To);
        var steps = new List<string>();
        for (var s = state.Back(); s is not null; s = s.Back())
            steps.Add($"{s.Mode}: {Tokens(s)}");
        Assert.Equal(["Mail: From Abena", "Mail: ", "All: "], steps);
    }

    [Fact]
    public void BackWithNoModeIsNothing() => Assert.Null(Start.Back());

    [Fact]
    public void TheFieldSaysWhatsSearched()
    {
        Assert.Equal("Search apps, files and settings", Start.Placeholder);
        Assert.Equal("Search files", Start.Enter(SearchMode.Files, null).Placeholder);
        Assert.Equal("Search mail", Start.Enter(SearchMode.Mail, null).Placeholder);
        Assert.Equal("Name or email address", Start.Enter(SearchMode.Mail, MailRole.To).Placeholder);
        Assert.Equal("Run a program, folder, document or website", Start.Enter(SearchMode.Run, null).Placeholder);
    }

    [Fact]
    public void AScreenReaderHearsTheTokensToo()
    {
        var from = Start.Enter(SearchMode.Mail, MailRole.From).Pick("Abena Mensah", "abena@contoso.com");
        Assert.Equal("Search mail", Start.Enter(SearchMode.Mail, null).AccessibleName);
        Assert.Equal("Search mail from Abena Mensah", from.AccessibleName);
        Assert.Equal("Mail from Abena Mensah to: Name or email address", from.Enter(SearchMode.Mail, MailRole.To).AccessibleName);
        Assert.Equal("Search mail from Abena Mensah to Kofi Owusu",
            from.Enter(SearchMode.Mail, MailRole.To).Pick("Kofi Owusu", "kofi@contoso.com").AccessibleName);
    }
}
