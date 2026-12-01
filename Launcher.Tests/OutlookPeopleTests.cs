using Launcher;

namespace Launcher.Tests;

public class OutlookPeopleTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0);

    private static MailPeople Email(string fromName, string fromAddress, string[] toNames, string[] toAddresses, int daysAgo = 0) =>
        new([fromName], [fromAddress], toNames, toAddresses, Now.AddDays(-daysAgo));

    private const string Me = "jude@contoso.com";

    [Fact]
    public void PeopleAreGatheredFromSendersAndRecipientsButNotYou()
    {
        var people = OutlookPeople.Gather(
            [Email("Abena Mensah", "abena@contoso.com", ["Jude", "Kofi Owusu"], [Me, "kofi@contoso.com"])], "", Me);
        Assert.Equal(["abena@contoso.com", "kofi@contoso.com"], people.Select(p => p.Address).Order());
    }

    [Fact]
    public void ThoseYouEmailMostComeFirst()
    {
        var people = OutlookPeople.Gather(
        [
            Email("Abena Mensah", "abena@contoso.com", ["Jude"], [Me]),
            Email("Kofi Owusu", "kofi@contoso.com", ["Jude"], [Me]),
            Email("Kofi Owusu", "Kofi@Contoso.com", ["Jude"], [Me], daysAgo: 3),
        ], "", Me);
        Assert.Equal("kofi@contoso.com", people[0].Address);
        Assert.Equal(2, people[0].Emails);
    }

    [Fact]
    public void AnEmailCountsOnceForEachPerson()
    {
        var people = OutlookPeople.Gather([Email("Kofi Owusu", "kofi@contoso.com", ["Kofi Owusu"], ["kofi@contoso.com"])], "", Me);
        Assert.Equal(1, Assert.Single(people).Emails);
    }

    [Fact]
    public void TheNewestNameForThemWins()
    {
        var people = OutlookPeople.Gather(
        [
            Email("kofi", "kofi@contoso.com", [], [], daysAgo: 9),
            Email("Kofi Owusu", "kofi@contoso.com", [], []),
        ], "", Me);
        Assert.Equal("Kofi Owusu", Assert.Single(people).Name);
    }

    [Fact]
    public void AnAddressThatCantBeWrittenToIsLeftOut()
    {
        var people = OutlookPeople.Gather([Email("Abena Mensah", "/O=EXCHANGELABS/OU=EXCHANGE/CN=RECIPIENTS/CN=ABENA", [], [])], "", Me);
        Assert.Empty(people);
    }

    [Fact]
    public void WordsTypedFindPeopleByTheStartOfTheirNamesFirst()
    {
        var people = OutlookPeople.Gather(
        [
            Email("Esi Boateng", "ama.b@contoso.com", [], []),
            Email("Ama Asante", "aasante@contoso.com", [], [], daysAgo: 5),
            Email("Lama Osei", "lama@contoso.com", [], []),
        ], "ama", Me);
        // Ama by name first, then Esi by her address; Lama's name has "ama" inside a word, not at its start.
        Assert.Equal(["Ama Asante", "Esi Boateng"], people.Select(p => p.Name));
    }

    [Fact]
    public void SomeoneWithNoNameIsTheirAddress()
    {
        var people = OutlookPeople.Gather([Email("", "noreply@contoso.com", [], [])], "", Me);
        Assert.Equal("noreply@contoso.com", Assert.Single(people).Name);
    }

    private static readonly MailPeople[] SentAndReceived =
    [
        Email("Abena Mensah", "abena@contoso.com", ["Jude"], [Me]),
        Email("Jude", Me, ["Kofi Owusu"], ["kofi@contoso.com"]),
    ];

    [Fact]
    public void ForFromTheyreTheSenders() =>
        Assert.Equal(["abena@contoso.com"], OutlookPeople.Gather(SentAndReceived, "", Me, MailRole.From).Select(p => p.Address));

    [Fact]
    public void YoureAmongThemOnceYourNameIsTyped() =>
        // "from:jude", for what you sent.
        Assert.Equal([Me], OutlookPeople.Gather(SentAndReceived, "jud", Me, MailRole.From).Select(p => p.Address));

    [Fact]
    public void ForToTheyreTheRecipients() =>
        Assert.Equal(["kofi@contoso.com"], OutlookPeople.Gather(SentAndReceived, "", Me, MailRole.To).Select(p => p.Address));
}
