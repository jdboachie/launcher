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
    public void ASubjectMatchBeatsASenderMatchBeatsOneInTheBody()
    {
        var subject = OutlookMail.Score("bonus", "Your Bonus Breakdown", "Payroll", Now, Now);
        var sender = OutlookMail.Score("bonus", "Hello", "Bonus Team", Now, Now);
        var body = OutlookMail.Score("bonus", "Hello", "Payroll", Now, Now);
        Assert.True(subject > sender, $"{subject} > {sender}");
        Assert.True(sender > body, $"{sender} > {body}");
    }

    [Fact]
    public void ASubjectMatchRanksBelowAFileNamedTheSame() =>
        Assert.True(OutlookMail.Score("bonus", "Bonus", "", Now, Now) < FileMatch.Score(["bonus"], "Bonus.xlsx"));

    [Fact]
    public void OfTheSameMatchTheNewerComesFirst() =>
        Assert.True(OutlookMail.Score("bonus", "Bonus", "", Now.AddDays(-1), Now) > OutlookMail.Score("bonus", "Bonus", "", Now.AddDays(-20), Now));

    [Fact]
    public void OfEmailsFoundByTheirSubjectsTheNewerComesFirstHoweverLongTheSubject() =>
        // "Re:" starts the long one's subject, and is further into the short one's; neither counts.
        Assert.True(
            OutlookMail.Score("Re:", "Re: Introducing Entra: Our Internal Project Application System", "", Now.AddHours(-1), Now) >
            OutlookMail.Score("Re:", "Fwd Re: Wedding", "", Now.AddDays(-10), Now));

    [Fact]
    public void EmailsOfAnyAgeAreInTheOrderTheyCame() =>
        // Years apart, still apart: no age is old enough to tie with an older one.
        Assert.True(OutlookMail.Score("bonus", "Bonus", "", Now.AddYears(-2), Now) > OutlookMail.Score("bonus", "Bonus", "", Now.AddYears(-3), Now));

    [Fact]
    public void AnOldSubjectMatchStillBeatsANewSenderMatch() =>
        Assert.True(OutlookMail.Score("bonus", "Bonus", "", Now.AddYears(-5), Now) > OutlookMail.Score("bonus", "Hello", "Bonus Team", Now, Now));

    [Fact]
    public void AnOldSenderMatchStillBeatsANewOneInTheBody() =>
        Assert.True(OutlookMail.Score("bonus", "Hello", "Bonus Team", Now.AddYears(-5), Now) > OutlookMail.Score("bonus", "Hello", "Payroll", Now, Now));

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
    [InlineData("2026-11-30T09:07:00", "09:07")]
    [InlineData("2026-11-29T21:00:00", "Yesterday")]
    [InlineData("2026-11-25T10:00:00", "Wed")]
    [InlineData("2026-11-12T10:00:00", "12 Nov")]
    [InlineData("2025-11-12T10:00:00", "12/11/2025")]
    public void WhenItCameIsSaidAsOutlookSaysIt(string received, string said) =>
        Assert.Equal(said, OutlookMail.When(DateTime.Parse(received, CultureInfo.InvariantCulture), Now, CultureInfo.GetCultureInfo("en-GB")));

    [Fact]
    public void WhereTheMonthGoesFirstItsWrittenFirst() =>
        Assert.Equal("Nov 12", OutlookMail.When(new DateTime(2026, 11, 12), Now, CultureInfo.GetCultureInfo("en-US")));
}
