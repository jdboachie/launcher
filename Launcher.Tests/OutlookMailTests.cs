using System.Globalization;
using Launcher;

namespace Launcher.Tests;

public class OutlookMailTests
{
    // An email's ID as Outlook gives it for a cached mailbox: a flag, the store's ID, and the email's place in it.
    private const string Id = "EF000000B84CCC3C60F10E4BB04520FB6BF9AC5C04012000";

    private const string Mailbox = "mapi16://{S-1-12-1-1-2-3-4}/someone@contoso.com($ded180b)/0/";

    /// <summary>An ID as the index writes it in an address: a character a byte, from U+AC00.</summary>
    private static string Written(string hex) =>
        new(Convert.FromHexString(hex).Select(b => (char)(0xAC00 + b)).ToArray());

    private static readonly DateTime Now = new(2026, 11, 30, 13, 30, 0);

    [Fact]
    public void AnEmailsIdIsTheEndOfItsAddress() =>
        Assert.Equal(Id, OutlookMail.EntryIdOf(Mailbox + "Inbox/" + Written(Id)));

    [Fact]
    public void AnEmailInAFolderWithinAFolderHasItsIdToo() =>
        Assert.Equal(Id, OutlookMail.EntryIdOf(Mailbox + "Inbox/Projects/Kumasi/" + Written(Id)));

    [Theory]
    // An attachment: its email's address and more.
    [InlineData("/at=\uAC05\uAC1F\uAC00\uAC00:offer.pdf")]
    // Not an ID: plain text.
    [InlineData("Inbox")]
    public void AnAddressWithoutAnEmailsIdHasNone(string end) =>
        Assert.Null(OutlookMail.EntryIdOf(Mailbox + "Inbox/" + Written(Id) + end));

    [Theory]
    [InlineData("file:C:/Users/someone/mail.eml")]
    [InlineData("mapi16://{S-1-12-1-1-2-3-4}/")]
    public void OnlyOutlooksEmailsHaveIds(string url) => Assert.Null(OutlookMail.EntryIdOf(url));

    [Fact]
    public void EachWordTypedStartsAWord() =>
        Assert.Equal("\"bonus*\" AND \"break*\"", OutlookMail.Condition("bonus break"));

    [Fact]
    public void OnlyLettersAndDigitsAreSearchedFor() =>
        // Quotes and the like would end the query's string, or its condition, early.
        Assert.Equal("\"BP*\" AND \"26*\" AND \"o*\" AND \"brien*\"", OutlookMail.Condition("BP-26 o'brien\"')"));

    [Theory]
    [InlineData("")]
    [InlineData("bo")]
    [InlineData(" '\" ")]
    [InlineData("---")]
    public void TooLittleTypedIsntSearched(string query) => Assert.Null(OutlookMail.Condition(query));

    [Fact]
    public void TheQueryAsksForEmailsOnly()
    {
        var sql = OutlookMail.Sql("\"bonus*\"", 40);
        Assert.Contains("SELECT TOP 40 ", sql);
        Assert.Contains("SCOPE='mapi16:'", sql);
        Assert.Contains("System.Kind = 'email'", sql);
        Assert.Contains("System.Search.AutoSummary", sql);
        Assert.Contains("CONTAINS(*, '\"bonus*\"')", sql);
    }

    [Fact]
    public void InAModeOneLetterIsSearched() => Assert.Equal("\"b*\"", OutlookMail.Condition("b", minLength: 1));

    [Fact]
    public void WithNothingTypedEveryEmailIsAskedFor()
    {
        var sql = OutlookMail.Sql(null, 40);
        Assert.DoesNotContain("CONTAINS", sql);
        Assert.Contains("ORDER BY System.Message.DateReceived DESC", sql);
    }

    [Fact]
    public void AFromFilterKeepsTheEmailsFromThem()
    {
        var sql = OutlookMail.Sql("\"bonus*\"", 40, [new MailFilter(MailRole.From, "Ann O'Neil", "o'neil@contoso.com")]);
        Assert.Contains("CONTAINS(*, '\"bonus*\"')", sql);
        Assert.Contains(" AND System.Message.FromAddress = 'o''neil@contoso.com'", sql);
        Assert.DoesNotContain("ToAddress =", sql);
    }

    [Fact]
    public void AToFilterKeepsTheEmailsToThemOrCopiedToThem()
    {
        var sql = OutlookMail.Sql(null, 40, [new MailFilter(MailRole.To, "Kofi", "kofi@contoso.com")]);
        Assert.Contains(" AND (System.Message.ToAddress = 'kofi@contoso.com' OR System.Message.CcAddress = 'kofi@contoso.com')", sql);
        Assert.DoesNotContain("FromAddress =", sql);
    }

    [Fact]
    public void FiltersChainedKeepTheEmailsEveryOneKeeps()
    {
        var sql = OutlookMail.Sql(null, 40,
            [new MailFilter(MailRole.To, "Kofi", "kofi@contoso.com"), new MailFilter(MailRole.From, "Abena", "abena@contoso.com")]);
        Assert.Contains(" AND (System.Message.ToAddress = 'kofi@contoso.com' OR System.Message.CcAddress = 'kofi@contoso.com')", sql);
        Assert.Contains(" AND System.Message.FromAddress = 'abena@contoso.com'", sql);
    }

    [Fact]
    public void PeopleToPickAreAmongTheEmailsTheFiltersKeep()
    {
        var sql = OutlookMail.PeopleSql("\"ko*\"", MailRole.To, 300, [new MailFilter(MailRole.From, "Abena", "abena@contoso.com")]);
        Assert.Contains("CONTAINS(System.Message.ToName, '\"ko*\"')", sql);
        Assert.Contains(" AND System.Message.FromAddress = 'abena@contoso.com'", sql);
    }

    [Fact]
    public void ThePeopleQueryAsksForWhoSentAndReceived()
    {
        var sql = OutlookMail.PeopleSql(null, MailRole.From, 300);
        Assert.Contains("SELECT TOP 300 ", sql);
        Assert.Contains("System.Message.ToAddress", sql);
        Assert.Contains("System.Kind = 'email'", sql);
        Assert.DoesNotContain("CONTAINS", sql);
    }

    [Fact]
    public void PeopleToPickFromAreFoundByTheSendersNamesOrAddressesOnly()
    {
        var sql = OutlookMail.PeopleSql("\"ab*\"", MailRole.From, 300);
        Assert.Contains("(CONTAINS(System.Message.FromName, '\"ab*\"') OR CONTAINS(System.Message.FromAddress, '\"ab*\"'))", sql);
        Assert.DoesNotContain("CONTAINS(*", sql);
        Assert.DoesNotContain("CONTAINS(System.Message.ToName", sql);
    }

    [Fact]
    public void PeopleToPickToAreFoundByTheRecipientsNamesOrAddresses()
    {
        var sql = OutlookMail.PeopleSql("\"ab*\"", MailRole.To, 300);
        Assert.Contains("CONTAINS(System.Message.ToName, '\"ab*\"')", sql);
        Assert.Contains("CONTAINS(System.Message.CcAddress, '\"ab*\"')", sql);
        Assert.DoesNotContain("CONTAINS(System.Message.FromName", sql);
    }

    private static double Score(string query, string subject, string from = "", string to = "", DateTime? received = null, bool flagged = false) =>
        OutlookMail.Score(query, subject, from, to, received ?? Now, flagged, Now);

    [Fact]
    public void ASubjectOrSenderMatchBeatsARecipientMatchBeatsOneInTheBody()
    {
        var subject = Score("bonus", "Your Bonus Breakdown", "Payroll");
        var sender = Score("abena", "Hello", "Abena Mensah");
        var recipient = Score("kofi", "Hello", "Payroll", "Kofi Owusu");
        var body = Score("bonus", "Hello", "Payroll");
        Assert.Equal(subject, sender);
        Assert.True(sender > recipient, $"{sender} > {recipient}");
        Assert.True(recipient > body, $"{recipient} > {body}");
    }

    [Fact]
    public void WordsCanBeFoundInTheSubjectAndTheSenderTogether() =>
        // "abena bonus": Abena's email about the bonus, as much as one with both words in its subject.
        Assert.Equal(Score("abena bonus", "Abena's bonus"), Score("abena bonus", "Your Bonus Breakdown", "Abena Mensah"));

    [Fact]
    public void AnEmailWithMoreOfTheWordsInItsSubjectOrSenderRanksHigher() =>
        Assert.True(Score("abena bonus", "Hello", "Abena Mensah") > Score("abena bonus", "Hello", "Payroll"));

    [Fact]
    public void TheSendersAddressCounts() =>
        // A company's name, found in who it's from.
        Assert.Equal(Score("contoso", "Contoso"), Score("contoso", "Hello", "Abena Mensah ama@contoso.com"));

    [Fact]
    public void WordsAreSplitAsTheIndexSplitsThem() =>
        // "BP-26.2" is found by the index as three words; the subject has all three.
        Assert.Equal(Score("bonus", "Bonus"), Score("BP-26.2", "Release BP-26.2 notes"));

    [Fact]
    public void AWordMustStartAWordInTheSubject() =>
        Assert.True(Score("port", "Report") < Score("port", "Port of Tema"));

    [Fact]
    public void ASubjectMatchRanksBelowAFileNamedTheSame() =>
        Assert.True(Score("bonus", "Bonus") < FileMatch.Score(["bonus"], "Bonus.xlsx"));

    [Fact]
    public void OfTheSameMatchTheNewerComesFirst() =>
        Assert.True(Score("bonus", "Bonus", received: Now.AddDays(-1)) > Score("bonus", "Bonus", received: Now.AddDays(-20)));

    [Fact]
    public void OfEmailsFoundByTheirSubjectsTheNewerComesFirstHoweverLongTheSubject() =>
        // "Re" starts the long one's subject, and is further into the short one's; neither counts.
        Assert.True(
            Score("Re:", "Re: Introducing Entra: Our Internal Project Application System", received: Now.AddHours(-1)) >
            Score("Re:", "Fwd Re: Wedding", received: Now.AddDays(-10)));

    [Fact]
    public void EmailsOfAnyAgeAreInTheOrderTheyCame() =>
        // Years apart, still apart: no age is old enough to tie with an older one.
        Assert.True(Score("bonus", "Bonus", received: Now.AddYears(-2)) > Score("bonus", "Bonus", received: Now.AddYears(-3)));

    [Fact]
    public void AnOldSubjectMatchStillBeatsANewRecipientMatch() =>
        Assert.True(Score("kofi", "Kofi", received: Now.AddYears(-5)) > Score("kofi", "Hello", "Payroll", "Kofi Owusu"));

    [Fact]
    public void AnOldRecipientMatchStillBeatsANewOneInTheBody() =>
        Assert.True(Score("kofi", "Hello", "Payroll", "Kofi Owusu", Now.AddYears(-5)) > Score("kofi", "Hello", "Payroll"));

    [Fact]
    public void AFlaggedEmailRanksAsIfItCameToday() =>
        Assert.Equal(Score("bonus", "Bonus"), Score("bonus", "Bonus", received: Now.AddYears(-1), flagged: true));

    [Fact]
    public void AConversationShowsOnceAsItsBestMatch()
    {
        MailHit Hit(string subject, double score, string conversation, int daysAgo = 0) =>
            new(subject, "Abena Mensah", Now.AddDays(-daysAgo), subject, score, Conversation: conversation);
        var best = OutlookMail.BestOfEachConversation(
        [
            Hit("Re: Bonus", 590, "A", daysAgo: 2),
            Hit("Re: Re: Bonus", 595, "A"),
            Hit("Lunch", 300, ""),
            Hit("Bonus", 580, "A", daysAgo: 9),
            Hit("Also lunch", 300, ""),
            Hit("Bonus round", 592, "B"),
        ]);
        Assert.Equal(["Re: Re: Bonus", "Bonus round", "Lunch", "Also lunch"], best.Select(h => h.Subject).ToArray());
    }

    [Fact]
    public void SendersComeAsAListAndAreJoined() =>
        Assert.Equal("Abena Mensah, Kofi Owusu", OutlookMail.Text(new[] { "Abena Mensah", " ", "Kofi Owusu " }));

    [Fact]
    public void ATextPropertyIsTrimmedAndAMissingOneIsEmpty()
    {
        Assert.Equal("Bonus", OutlookMail.Text(" Bonus "));
        Assert.Equal("", OutlookMail.Text(DBNull.Value));
        Assert.Equal("", OutlookMail.Text(null));
    }

    [Fact]
    public void APreviewIsOneLine() =>
        Assert.Equal("Utilisation Bonus Score Breakdown AmaliTech",
            OutlookMail.Preview("Utilisation Bonus Score Breakdown            \r\n\r\n AmaliTech\t"));

    [Fact]
    public void APreviewIsCutPastWhatARowShows() =>
        Assert.Equal(200, OutlookMail.Preview(string.Join(' ', Enumerable.Repeat("word", 100))).Length);

    [Theory]
    [InlineData("2026-11-30T13:29:40", "Now")]
    // A little ahead, as another clock may be.
    [InlineData("2026-11-30T13:31:00", "Now")]
    [InlineData("2026-11-30T13:29:00", "1 minute ago")]
    [InlineData("2026-11-30T13:18:00", "12 minutes ago")]
    [InlineData("2026-11-30T09:07:00", "09:07")]
    [InlineData("2026-11-29T21:00:00", "Yesterday")]
    [InlineData("2026-11-25T10:00:00", "Wednesday")]
    [InlineData("2026-11-12T10:00:00", "12 November")]
    [InlineData("2025-11-12T10:00:00", "12 November 2025")]
    public void WhenItCameIsSaidAsYoudSayIt(string received, string said) =>
        Assert.Equal(said, OutlookMail.When(DateTime.Parse(received, CultureInfo.InvariantCulture), Now, CultureInfo.GetCultureInfo("en-GB")));

    [Theory]
    [InlineData("2026-11-12T10:00:00", "November 12")]
    [InlineData("2025-11-12T10:00:00", "November 12, 2025")]
    public void DatesAreWrittenAsThePCWritesThem(string received, string said) =>
        Assert.Equal(said, OutlookMail.When(DateTime.Parse(received, CultureInfo.InvariantCulture), Now, CultureInfo.GetCultureInfo("en-US")));
}
