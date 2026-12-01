# Outlook mail search

Type three or more letters and the launcher lists the matching emails from Outlook (up to the 100 newest), below
the apps, files and Settings that match. Each row is laid out as macOS Spotlight lays out an email: Outlook's
icon, the sender and subject, the start of the email's text, and when it arrived. Enter opens the email in its own Outlook
window, as double-clicking it in Outlook does.

It uses no sign-in of its own, no access token and no app registration. It reads the copy of your mailbox that
classic Outlook already keeps on this PC, which Windows Search already indexes, and it asks Outlook to open an email
only when you choose one.

- [How it works, in short](#how-it-works-in-short)
- [Why this approach](#why-this-approach)
- [What it needs](#what-it-needs)
- [Searching](#searching)
- [Opening an email](#opening-an-email)
- [How results reach the list](#how-results-reach-the-list)
- [Threads, failures and performance](#threads-failures-and-performance)
- [Setting](#setting)
- [Limits](#limits)
- [Troubleshooting](#troubleshooting)
- [Code and tests](#code-and-tests)

## How it works, in short

```
 you type "bonus"
        │
        ▼
 MainWindow.Refresh ──► apps, Settings (at once)
        │          ──► files (FileSearch, ~1–5 ms)
        │          ──► mail (MailSearch, ~30–90 ms)
        │                   │
        │                   ▼
        │            Windows Search index ◄── classic Outlook pushes its local
        │            (OLE DB, SystemIndex)     mailbox copy (.ost) into the index
        │                   │
        │                   ▼
        │            subject, sender, date, mapi16:// address
        │                   │
        ▼                   ▼
 one ranked list  ◄── email rows (ID decoded from the address)

 Enter on an email ──► Outlook.Application (COM) ──► Session.GetItemFromID(id).Display()
```

## Why this approach

The goal was to search the mailbox you're already signed in to, using what Windows and Outlook already provide.
These are the options that were considered:

| Option | Why it was or wasn't used |
|---|---|
| **Microsoft Graph** (`/me/messages?$search=`) with a token from Windows' sign-in broker (WAM) | Windows gives each sign-in token to one app, identified by an app registration. The launcher has none, and getting one wasn't an option. Using another app's identity to get a token would get around the tenant's control over which apps can read mail, so that's ruled out. |
| **Drift's approach**: a hidden WebView2 running Outlook on the web, reusing the token its page sends | Same problem: it reuses Outlook on the web's token. It would also keep a browser running in the background (150 MB or more) and depend on an undocumented API. |
| **Opening the index address through the shell** (as Windows 7's Start did) | Tried. The `mapi16` shell folder parses the address but names the item "Microsoft Outlook", and opening it only opens another Outlook window on the Inbox, not the email. |
| **Windows Search index + Outlook's automation (COM)** | **Used.** Outlook does the signing in and keeps the mailbox copy, Windows indexes it, and the launcher reads the index and asks Outlook to open an email. Every step is an interface Microsoft provides for other programs to use. |

## What it needs

- **Classic Outlook** (Outlook 2016 or later, including Microsoft 365's), with a mail profile set up.
- **Cached Exchange Mode**, which is the default: Outlook keeps a copy of the mailbox on the PC
  (`%LOCALAPPDATA%\Microsoft\Outlook\<address>.ost`).
- **Windows Search** running, with Outlook in its indexed locations. That's also the default, since Outlook adds
  itself.

**New Outlook (`olk.exe`) doesn't work.** It keeps no mailbox copy for Windows to index and has no automation
interface. If "New Outlook" is turned on, classic Outlook hands over to it, the index stops getting new mail, and
the launcher's results slowly go out of date. Switch the toggle off in new Outlook (top right) to go back.

Outlook doesn't have to be running to search, because the index is read directly. It's started, if needed, only
to open an email.

## Searching

### The index query

`MailSearch` sends one SQL query per search to Windows Search's OLE DB provider (`Search.CollatorDSO`), built by
`OutlookMail.Sql`:

```sql
SELECT TOP 100 System.Subject, System.Message.FromName, System.Message.DateReceived, System.ItemUrl,
       System.Search.AutoSummary, System.Message.FromAddress, System.Message.ToName, System.IsFlagged,
       System.Message.ConversationID
FROM SystemIndex
WHERE SCOPE='mapi16:' AND System.Kind = 'email' AND CONTAINS(*, '"bonus*" AND "break*"')
ORDER BY System.Message.DateReceived DESC
```

- `SCOPE='mapi16:'` limits the query to Outlook's items. `mapi16` is Outlook 2016 and later; Outlook 2013 used
  `mapi15` and isn't supported.
- `System.Kind = 'email'` keeps emails only. Attachments are indexed as separate items with kind "document", so
  they're excluded.
- `CONTAINS(*, …)` searches every indexed property: subject, sender, recipients and body.
- The query asks for the 100 newest matches (`MainWindow.MaxMail`). All of them are shown, one per conversation,
  ranked as described below. They rank below apps and files, so they can't crowd those out. A short word can match thousands of
  emails, so there's still a ceiling; past it, search in Outlook.

### What the index returns

| Property | .NET type | Used as |
|---|---|---|
| `System.Subject` | `string` | The row's name |
| `System.Message.FromName` | `string[]`, one name per sender | The sender, joined with ", " (`OutlookMail.Text`) |
| `System.Message.DateReceived` | `DateTime`, in UTC | When it came, converted to local time |
| `System.ItemUrl` | `string` | The email's ID (see [Opening an email](#opening-an-email)) |
| `System.Search.AutoSummary` | `string`, the start of the text with the email's line breaks and spacing | The preview, made one line (`OutlookMail.Preview`) |
| `System.Message.FromAddress` | `string[]` | Ranking: a company's name in the sender's address counts as the sender |
| `System.Message.ToName` | `string[]` | Ranking: a recipient's name counts half |
| `System.IsFlagged` | `bool` | Ranking: a flagged email ranks as if it came today |
| `System.Message.ConversationID` | `string`, 32 hex digits | One row per conversation |

The sender and recipients are lists (`string[]`), not strings. Reading one as a string gives nothing, which is why
the first version showed no sender line. `OutlookMail.Column` names each column's place in a row.

### From typed text to a condition

`OutlookMail.Condition` turns what was typed into the `CONTAINS` condition:

- Each run of letters and digits becomes a word, and each word is matched as the start of a word (`"bon*"`), as
  Outlook's own search does. Every word has to match (`AND`).
- Everything else separates words, so `BP-26.2` becomes `"BP*" AND "26*" AND "2*"`. Quotes, apostrophes and
  brackets never reach the query. That's what keeps typed text from being read as SQL or as `CONTAINS` syntax; no
  escaping is needed.
- Mail is searched only from **three characters** typed (`OutlookMail.MinQueryLength`). Fewer than that starts a
  word in nearly every email.

### Ranking

The ranking guesses which email you mean. What people type to find an email is nearly always a word of its subject
or who sent it, often both: "abena bonus" means Abena's email about the bonus. So `OutlookMail.Score` counts **each
word typed** by where it's found, splitting what was typed as the condition does (`BP-26.2` is three words), and
matching each as the start of a word, as the index did:

| Each word found in | Counts | |
|---|---|---|
| The **subject**, or the **sender's name or address** | 1 | What you'd remember an email by. The address finds a company: "contoso" finds mail from `@contoso.com` |
| A **recipient's name** | ½ | Mail you sent someone, or that copied them in; weaker, since mass emails name many |
| Neither (the index found it in the body) | 0 | |

The score is `300 + 300 × counted ÷ words`, on the files' scale (`FileMatch`, `Matcher`): every word in the subject
or sender scores 600, like a file found inside its name and below one whose name starts with the words; none of them
there scores 300, the loosest match (`Matcher.Fuzzy`).

Then age takes something off: `50 × days ÷ (days + 30)`. That's 25 at a month and 40 at four months, and it
approaches 50 without ever reaching it. A **flagged** email loses nothing, because you flagged it to come back to,
so it's current however old it is. So:

- **The newest comes first.** Of emails that match as well, an older one always scores lower. Two dates never tie,
  however far back they are.
- **How well it matches comes before age.** For a word or two typed, matches are at least 75 apart, more than age
  ever takes, so a five-year-old subject match still ranks above today's email that has the word only in its body.
  With four or more words, steps get smaller than 50 and a much newer email can pass one that matches a little
  better.
- **A conversation shows once** (`OutlookMail.BestOfEachConversation`), as its best match, which is nearly always its
  newest message, as Outlook's conversation view shows it. Opening it shows the latest of the thread; ten replies
  don't fill ten rows. An email with no conversation ID stands alone.
- **A subject's length doesn't count**, nor where in it the words are. The first version scored subjects like file
  names, where a shorter name and an earlier match rank higher. For emails that put them in no recognisable order:
  for "Re:", a "Re:" from 20 November came above one from today.
- **Emails rank below apps and files named as well.** A subject is a sentence, not a name you'd type: an email with
  the subject "Bonus" scores 600, and `Bonus.xlsx` scores 1000.

### What a row shows

The row is laid out as macOS Spotlight lays out an email, with Outlook's icon in place of the sender's picture. The
date is on the first line, as Spotlight has it, so the preview has the row's whole width:

```
┌──────┬─────────────────────────────────────────────────────────────────────────────────┐
│ [O]  │ **Abena Mensah** Re: Quarterly planning                          12 minutes ago │
│      │ Thanks, everyone. Here's where we landed on the payout dates and the new thres… │
└──────┴─────────────────────────────────────────────────────────────────────────────────┘
```

| Where | What | From |
|---|---|---|
| Icon | Outlook's own icon, as an app's row shows its own, read from Outlook's program (`MailSearch.OutlookPath`, from Windows' `App Paths\OUTLOOK.EXE`). The mail glyph (U+E715) stands in until it's read, or if Outlook isn't found | `FileIconKey.For(<OUTLOOK.EXE>)` |
| First line | Who sent it, then the subject, both semibold (600): the sender in the primary colour, the subject in the secondary grey. The shade parts them; there's no separator | `System.Message.FromName`, `System.Subject` (or "(No subject)") |
| Second line | The start of its text, in the row's second-line style (`LocationTextStyle`), cut where the row ends | `System.Search.AutoSummary` |
| Right of the first line | When it came, as every row's right-hand caption, which sits on the first line | `System.Message.DateReceived` |

These are `ResultItem.Heading` (the sender, then the subject) and `ResultItem.Preview`, both `Highlighted`. An email
with no sender (a deleted draft has none) shows its subject alone; one with no preview has no second line. A file's
second line (`Location`) and an email's never appear together.

**The words typed are highlighted**, as Outlook's search highlights them: wherever a typed word starts a word, in
the sender, subject and preview, the typed part gets a yellow highlighter background with near-black text ("bon"
highlights "Bon" of "Bonus"). That's the rule the index matched by (`Highlighted.Of`), drawn with a `TextHighlighter`
(`HighlightText`; the colours are `MatchHighlightBrush` and `MatchHighlightTextBrush`, the system's highlight colours
in a contrast theme). Weight isn't used: semibold is already the sender's. The preview is the start of the email, so a word
found further into the body isn't in it to mark; the index has no snippet around a match
(`System.Search.HitHighlightedSummary` isn't one of its columns).

**Why there are no pictures of people.** Spotlight shows the sender's picture; the launcher can't get one, and
initials alone add nothing the name doesn't say. Outlook's `ExchangeUser.GetPicture` works only inside Outlook (from
another program it fails with E_UNEXPECTED); the directory's photo (`PR_EMS_AB_THUMBNAIL_PHOTO`) isn't in the offline
address book that cached mode reads; and Office's people cache (`%LOCALAPPDATA%\Microsoft\Office\PeopleCache`) holds
no photos. Microsoft Graph has them, but needs an app registration.

The preview is the index's summary on one line: line breaks, tabs and runs of spaces, which lay out an email, become
one space each, and it's cut at 200 characters, more than the line holds at its widest.

The date is said as you'd say it, in words, with no more detail than tells one email from another
(`OutlookMail.When`). Times and dates are written in the PC's own format (its culture), and the time is the PC's.

| Arrived | Shown |
|---|---|
| Under a minute ago (or a little ahead of the PC's clock) | `Now` |
| Under an hour ago | `1 minute ago`, `12 minutes ago` |
| Earlier today | The time: `09:07`, `9:07 AM` |
| Yesterday | `Yesterday` |
| Earlier in the last week | The day: `Wednesday` |
| Earlier this year | The day and month: `12 November`, `November 12` |
| Before this year | The PC's long date without the day of the week: `12 November 2025`, `November 12, 2025` |

The words ("Now", "Yesterday", "minutes ago") are in English, as the rest of the launcher is.

## Opening an email

### The ID is in the address

Every item in the index has an address (`System.ItemUrl`). For an email it looks like this:

```
mapi16://{S-1-12-1-…}/someone@contoso.com($ded180b)/0/Inbox/곯가가가걸...갠가
          └─ user SID   └─ mailbox                  └─ folder path └─ the email's ID
```

The last part of the path is the ID Outlook opens the email by, with each byte written as one Hangul character:
U+AC00 is byte `00`, U+AC01 is `01`, up to U+ACFF for `FF`. `OutlookMail.EntryIdOf` turns it back into hex:

```
곯 가 가 가 …  →  EF 00 00 00 …  →  "EF000000B84CCC3C…04012000"
```

For a cached Exchange mailbox it's a 24-byte short ID:

| Bytes | What |
|---|---|
| `EF000000` | Flags |
| next 16 | The mail store's provider ID (the same 16 bytes that follow the flags in the email's full EntryID) |
| last 4 | The email's record in the `.ost` file (its low bits are `04`, "normal message") |

Outlook's `Session.GetItemFromID` accepts this short ID as it is; no store ID is needed. It doesn't accept the same
bytes with the flags set to `00000000`. That was tested in Inbox, Sent Items and Deleted Items, and every sampled
email opened as the right one.

`EntryIdOf` returns null, and the row is skipped, for:

- an address that isn't `mapi16://`
- an attachment's address, which continues past its email's: `…/<id>/at=…:offer.pdf`
- a last part with any character outside U+AC00–U+ACFF

### Asking Outlook to open it

`MailSearch.Open` runs on its own single-threaded COM thread:

1. `Type.GetTypeFromProgID("Outlook.Application")` and `Activator.CreateInstance` get the running Outlook, or start
   one. Outlook only ever runs once per user.
2. `Session.GetItemFromID(id)` gets the email.
3. `AllowSetForegroundWindow(ASFW_ANY)`, so Outlook's window can come to the front once the launcher hides.
4. `Display()` opens it in its own window.
5. Every COM object is released at once. If the launcher started Outlook just for this, Outlook can then close with
   the email's window instead of being kept running by the launcher.

Opening an email isn't recorded in the usage book (`App.RecordLaunch`), unlike apps and files. An email is rarely
opened twice, and recording them would fill the book.

## How results reach the list

`MainWindow.Refresh` runs on each keystroke:

1. Apps, commands and Settings are scored straight away.
2. Files and mail are searched at the same time, off the UI thread. A newer keystroke cancels both (`_search`).
3. Files usually come back within `FileWait` (30 ms). The list is drawn with apps and files, or with apps alone
   first if files take longer.
4. Mail usually takes longer (10–75 ms). Until it arrives, the **last search's emails stay in the list**, with the
   new words highlighted (`_lastMail`). When it arrives, the list is drawn again with the new emails in their place.

**Emails don't flicker as you type.** Without step 4's holdover, each keystroke drew the list without emails and
then, tens of milliseconds later, with them: every email row blinked out and back. The last emails are held only while
you're typing on from, or backspacing over, what was searched (`Continues`: "wed" to "wedd", or back), when they're
mostly the same emails. After an unrelated change, such as replacing the text, they're dropped at once. Under three
characters, or with mail off, there are none to hold.

**An email never moves the top row.** An email shown before its own search came in (held over), or one that arrives
after the list was drawn, is placed no higher than the top row that isn't an email, so pressing Enter right away still
opens what you saw there, never an email that may no longer match. If you had moved the selection, it stays on that row
(`keepSelection`).

Enter on an email row (`EntryKind.Mail`, ID `mail:<EntryID>`) hides the launcher and opens the email. Ctrl+Enter
does the same; there's no second action for emails.

## Mail mode, and filtering by person

Typing `mail:` (or `email:`, `emails:`) puts the search in mail mode (`SearchModes.Parse`, `SearchState`, shown by
`MainWindow.Show`): a badge leads the field, and only emails are listed, up to 50.

- From **one letter** typed (`Condition(query, minLength: 1)`), and the **newest emails** before anything's typed
  (`Sql(null, …)`: no `CONTAINS`).
- The last search's rows stay until the new ones come in; with nothing else in the list, no holdover is needed.
- No web search row when nothing matches.

### `from:` and `to:`

Typing `from:` or `to:` (at the start of the field, from any mode) goes to mail and starts a filter, as Mail on the
Mac takes them. The field becomes the filter's token ("From ▌"): what's typed goes into it, and the list is the people
to pick from. **Enter** (or Ctrl+Enter) on one makes the filter, "From Abena Mensah", and the field is the search
again, among only their emails. A filter's SQL (`Sql(…, filters)`):

| Filter | Condition |
|---|---|
| From | `System.Message.FromAddress = 'abena@contoso.com'` |
| To | `(System.Message.ToAddress = '…' OR System.Message.CcAddress = '…')` |

The index compares addresses ignoring case, and a list (the recipients) by each of its values; quotes in an address
are doubled. `from:` and `to:` chain in either order, one of each (a second `from:` replaces the first), and the
conditions are ANDed: from Abena to Kofi. `mail:` typed in mail keeps the filters; another mode drops them.
**Backspace** in an empty field takes off the token being typed into, then the last filter, then the mode
(`SearchState.Back`); **Escape** leaves the mode, filters and all.

### The people to pick from

Windows keeps no list of Outlook's people that another program can read (the address book and Outlook's own people
cache are open only to code inside Outlook, and the Office people cache has no photos and a relevance of 0 for
everyone), so they're **gathered from mail** (`MailSearch.People`, `OutlookPeople.Gather`):

1. `PeopleSql` reads who sent and received the 300 newest emails whose names or addresses **on the filter's side**
   match what's typed: for `from:`, `CONTAINS` on `FromName` or `FromAddress`; for `to:`, on `ToName`, `ToAddress`,
   `CcName` or `CcAddress`. Only those columns, so a name in an email's text doesn't crowd out the people who have
   it. Among the emails the other filter keeps: after "From Abena", `to:` lists whom she wrote to.
2. With one letter (or none), the index takes seconds to search those columns, so the 300 newest emails' people are
   read instead and filtered here (`PeopleQueryMinLength`, 2).
3. Names and addresses are paired by position, keyed by address (case ignored), on the filter's side only. An email
   counts once per person. An address without `@` (an Exchange internal one, `/O=EXCHANGELABS/…`) is dropped. You
   (your email, from `Account`) are on nearly every email, so you're left out until a word's typed (`from:jude`, for
   what you sent).
4. A person is kept if every word typed starts a word of their name (best) or of their name or address; then the
   most emails first, then the most lately. Each one's name is the newest email's.
5. An address typed in full is offered even if it isn't on a recent email.

A person's row is their name, with their address on the right, and Outlook's icon. There's no second action:
picking is all a row does while you're filtering (writing someone an email is on ROADMAP.md).

Measured on the PC this was written on, from two letters: 40–110 ms (senders or recipients); with one letter, the
newest 300 emails' people, 160 ms (searching the columns took 1–3 s); a filter's emails, 25 ms (6 s the first time
after the index service starts).

## Threads, failures and performance

| What | Where | Why |
|---|---|---|
| Index queries | `MailSearch`'s "Mail" thread (single-threaded COM, below-normal priority), one at a time | One OLE DB connection is opened once and kept, so a search doesn't pay to connect |
| Skipping stale searches | Checked before each query and between rows | Fast typing queues searches; ones a newer keystroke has made pointless don't run |
| Opening | `MailSearch`'s "Outlook" thread (single-threaded COM) | Outlook's automation calls don't block the UI |

**If the index can't be reached** (Windows Search is off, or the provider fails), the error is logged (`App.Log`),
the connection is dropped, and no mail is searched for a minute (`RetryAfter`). That stops every keystroke from
retrying a connection that's failing. Apps and files are unaffected.

**If there's no Outlook mail in the index** (no classic Outlook, or new Outlook only), the query just finds nothing.

**If opening fails** (Outlook not installed, or the email deleted since the search), the error is logged and nothing
opens.

Measured on one mailbox: the connection opens in about 70 ms (once), and a search takes 30–90 ms.

## Setting

In `%LOCALAPPDATA%\Launcher\settings.json`:

```json
"SearchMail": true
```

`false` turns mail off in the results. It's on by default and costs nothing when there's no Outlook mail in the
index.

## Limits

- **Classic Outlook only.** New Outlook's mail isn't indexed (see [What it needs](#what-it-needs)).
- **Only what's on the PC.** Cached Exchange Mode keeps a window of recent mail (Outlook's "Download email for the
  past…" setting, 1 year by default). Older mail on the server isn't in the index, so it isn't found.
- **Emails only.** Attachment contents are indexed, but attachment hits are left out. A later version could show
  them as the email they're attached to.
- **Every folder is searched**, including Deleted Items and Junk.
- **Shared mailboxes and other accounts** are found if Outlook caches and indexes them, but this was only tested
  with the primary mailbox.
- **Dates** are taken to be UTC, as Windows Search documents. That couldn't be confirmed on a PC whose clock is on
  UTC; if it's wrong, times will be off by the time zone's offset elsewhere.

## Troubleshooting

**No emails show up.** Check that the index has Outlook mail (PowerShell):

```powershell
$c = New-Object -ComObject ADODB.Connection
$c.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';")
$r = $c.Execute("SELECT TOP 5 System.Subject, System.Message.DateReceived FROM SystemIndex WHERE SCOPE='mapi16:' AND System.Kind = 'email' ORDER BY System.Message.DateReceived DESC")
while (-not $r.EOF) { "$($r.Fields.Item(1).Value)  $($r.Fields.Item(0).Value)"; $r.MoveNext() }
```

- **Nothing comes back:** classic Outlook isn't set up, isn't in Cached Exchange Mode, or indexing hasn't run.
  Outlook's own events (Event Viewer › Windows Logs › Application, source "Outlook") say when a store is pushed to
  the index (event 29), when the mailbox copy is being set up (event 25), and when indexing failed (event 36).
- **Only old mail comes back:** Outlook has probably switched to new Outlook. Check
  `HKCU\Software\Microsoft\Office\16.0\Outlook\Preferences\UseNewOutlook`, which is `1` when it's on.
- **Rows come back but none show in the launcher:** check that `SearchMail` is `true`, that you've typed at least
  three characters, and look in `%LOCALAPPDATA%\Launcher` for logged errors.

**An email doesn't open.** Check that classic Outlook starts on its own, then look for a logged COM error in
`%LOCALAPPDATA%\Launcher`. Opening through COM needs classic Outlook to be registered as `Outlook.Application`.

## Code and tests

| File | What it does |
|---|---|
| `Launcher/Core/OutlookMail.cs` | UI-free logic: `MailHit`, `MailRole`, `MailFilter`; the ID from an address (`EntryIdOf`); the condition and query (`Condition`, `Sql` with filters, `Columns`, `Column`, and the people's `PeopleSql`, `PeopleColumns`, `PeopleColumn`); ranking (`Score`) and one row per conversation (`BestOfEachConversation`); text from the index, a sender list joined and the preview on one line (`Text`, `Preview`); the date as shown (`When`) |
| `Launcher/MailSearch.cs` | Reads the index over OLE DB on its own thread (`Search`, `People`, `Query`); finds Outlook's program for its icon (`OutlookPath`); opens an email through Outlook's automation |
| `Launcher/Core/OutlookPeople.cs` | `Person`, `MailPeople`, and `Gather`: the people on emails, on one side or both, found and ranked |
| `Launcher/Core/SearchMode.cs`, `SearchState.cs` | Modes and filters typed (`SearchModes.Parse`: "mail:", "from:abe"), and the state they make: entering, picking, chaining, Backspace, the placeholder and what a screen reader hears |
| `Launcher.Tests/OutlookPeopleTests.cs`, `SearchModeTests.cs`, `SearchStateTests.cs` | Gathering people by side, counting, naming, finding them, you once your name's typed; parsing modes and filters; every state change |
| `Launcher/MainWindow.xaml.cs` | `Refresh` (mail as a third source, never above the top row once drawn), `MailRows` and `MailRow` (the rows), `Open` (Enter on an email), `MaxMail` (100) |
| `Launcher/ResultItem.cs`, `MainWindow.xaml` | `Heading` (the bold sender, then the subject) and `Preview` (the second line) |
| `Launcher/Core/Highlighted.cs` | Text with the words typed marked where they start a word (`Of`), and its pieces (`Pieces`) |
| `Launcher/HighlightText.cs` | Draws a `Highlighted` into a TextBlock: the lead semibold, the marked words highlighted (`TextHighlighter`) |
| `Launcher.Tests/HighlightedTests.cs` | Marking where a word starts and not inside one, every word everywhere, split as the search splits, the longer of two, the lead apart |
| `Launcher/Core/Ranking.cs` | `EntryKind.Mail`, `EntryKind.Person` (a person to pick) |
| `Launcher/Core/SettingsFile.cs` | `SearchMail` |
| `Launcher/Launcher.csproj` | `System.Data.OleDb` 10.0.0, for the OLE DB provider |
| `Launcher.Tests/OutlookMailTests.cs` | Decoding IDs, including in nested folders, and rejecting attachments and other addresses; the condition keeping only letters and digits; the query's scope, kind and preview; ranking (words found across subject and sender together, the sender's address, recipients at half, words split as the index splits them, matching the start of a word, newest first however long the subject, how well it matches before age, no two ages tying, flagged as if today); one row per conversation; joining a sender list; the preview on one line and cut; the date in words, in day-first and month-first cultures; in mail mode, one letter searched and every email with none; the From and To filters' conditions, chained; the people query by side, by name or address only, among the filters' emails |

`OutlookMail` is compiled straight into the test project with the rest of `Core/`. `MailSearch` talks to Windows
Search and Outlook, so it's tested by running it: on the PC this was written on, a one-word search found 23 emails
in 91 ms, and opening the newest showed it in its own window ("<subject> - Message (HTML)").
