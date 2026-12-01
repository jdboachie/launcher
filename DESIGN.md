# Design

How the launcher looks and behaves. These rules come from the owner's corrections. Follow them in every view, not only the one that prompted them.

## Typography

- **All text uses Segoe UI Variable Display, through `ContentControlThemeFontFamily` (App.xaml). Never use the Text or Small cuts, and never set a `FontFamily` on a control.**
  Why: the owner wants a single face across the search field, rows, captions and menus.
  <!-- 2026-11-30: "looks like the app is using segoe ui variable. should use display" -->

## Spacing & layout

- **Every result row is 48px tall, whether it has a second line or not.**
  Why: one rhythm. A list of rows with mixed heights looks ragged.
  <!-- 2026-11-30: "every row should be the same height", then "can the rows be slightly shorter" -->

- **A right-column label (Detail: "Application", "Amos edited this") gets up to half the row's text width (`MaxWidth="300"`). It is cut only when that space runs out, and before the name is cut.**
  Why: the label carries information. Cutting it while space is free looks broken.
  <!-- 2026-11-30: pointed at truncated activity text on the right -->

## Content

- **Only files, folders, cloud documents, Settings pages and emails get a second line. For the first four it says where the thing is (`Location`). For an email it's the start of its text (`Preview`). Apps and commands say what they are in the right column instead.**
  Why: location only means something for things that live somewhere. An email is told apart by its sender and its opening, not by a place.
  <!-- 2026-11-30: "the second line should only show for files and folders ( and maybe setings)"; emails added with Outlook search -->

- **An email row is laid out as Spotlight's: Outlook's icon; the sender in semibold (600) and `TextFillColorPrimaryBrush`, followed by the subject in semibold and `TextFillColorSecondaryBrush`; the start of its text on the second line; the date on the right, as on every row. Never separate pieces of a line with punctuation (—, ·, |); use weight and shade instead.**
  Why: the owner chose Spotlight's layout, and asked for weight and colour, not an em dash, to part the sender from the subject.
  <!-- 2026-11-30: subject semibold in the secondary grey: "can we make the subject bold but not black", then "grey" from a prototype; before that, medium in black was "difficult to differentiate". Earlier: "lets go the spotlight route.. (modify the date to our style and placement) then replace the em-dash (use font styling - boldening and colors to separate the differnt pieces of info)" -->

- **In an email row, the typed part of each matching word is highlighted as Outlook's search does it: a yellow highlighter background (`MatchHighlightBrush`, #FFF100 light, #F2D600 dark) with near-black text (`MatchHighlightTextBrush`), wherever a typed word starts a word, in the sender, subject and preview (`Highlighted`, `HighlightText`). Never mark matches with weight: semibold already means the sender. A highlight changes only background and text colour; text that's semibold (the sender) stays semibold when highlighted.**
  Why: it shows why a result matched, in the way Outlook users already know. Bold would collide with the sender's weight.
  <!-- 2026-11-30: "some sort of highlighting for the search results (just email for now)", then "not the bold? lolll. we already use bold for the email sender/recipient. use a yellow highlight", with an Outlook screenshot; "if something was bold already, it should be bold anyway even when highlighted" -->

- **A row's right-hand caption (date, "Application", activity) sits on the first line, beside the name, never centred across both lines.**
  Why: centred, it takes width from both lines and truncates both; on the first line, the second line gets the row's whole width.
  <!-- 2026-11-30: "the date should be on the top row like this so it doesn't truncate both top and bottom rows simultaneously" (Spotlight screenshot) -->

- **Never show initials or placeholder avatars in place of a person's picture. Where real pictures can't be had, show the app's icon.**
  Why: initials alone add nothing the name beside them doesn't already say.
  <!-- 2026-11-30: "i think we should not show avatars since we can't show images. lets just use the outlook logo" -->

- **Times and dates are said in words, with only as much detail as tells items apart: "Now", "12 minutes ago", the time today, "Yesterday", the weekday ("Wednesday"), "12 November", then "12 November 2025". Write them in the PC's culture formats and never abbreviate them ("Wed", "12 Nov", "12/11/2025").**
  Why: natural language reads faster than a coded date.
  <!-- 2026-11-30: "natural language is always better" (the email date column) -->
- **Locations read nearest first, as in "autoclock in Code\at": first the folder the thing is in, then where that folder is. Don't use place icons. When a location is too long, drop folders from the middle of the "where" part and keep its end, because that end is next to the folder. Use `FileLocation` and `LocationText`.**
  Why: the nearest folder is what tells results with the same name apart.
  <!-- 2026-11-30: picked "nearest first" over "places" in a prototype -->

## Icons

- **A result shows the icon Windows' Start shows for it.** For an app or a Settings page, use the icon Start uses, not a generic glyph.
  Why: matching Windows makes results recognisable at a glance.
  <!-- 2026-11-30: settings should have icons like Start -->

- **Image and video files show their thumbnail in the 28px icon cell, in its own proportions with a hairline border, and their type's icon as a 14px badge on the bottom-right corner, as Spotlight does. Other files (documents included) keep their type's icon.**
  Why: at 28px a picture or a frame is recognisable; a document's page is a near-blank sheet that says less than its type's icon.
  <!-- 2026-11-30: "image previews for image files. generally, file thumbnails with a file icon as a badge", then "consider if spotlight does it. consider the size of the thumnails and whether it'll be useful" -->

## Interaction

- **A search mode (`mail:`, `files:`, …) shows as a badge leading the search field, as Spotlight's filters do: the mode's glyph and name. Mail's filters follow it as tokens, as Mail on the Mac shows them: the side ("From", `TextFillColorSecondaryBrush`) then the person (primary), with no punctuation. Badge and tokens are `TokenHeight` (32px) tall within the 56px search row, on a `RowSelectedBrush` fill with CornerRadius 4. The field's placeholder says what's searched ("Search mail"), and the list holds only that kind.**
  Why: the badge and the kind of results are how the owner asked a mode to be evident; taller badges read as controls without making the search row taller.
  <!-- 2026-11-30: "when you type "mail:" it switches to mail mode (evidenced by a badge (mimic spotlight) and the nature of results)"; "can we make the badges taller (without affecting the height of the search area)" -->

- **A filter that takes a value is typed into its token: after `from:`, the field is the "From" token, at the tokens' 16px, as wide as what's typed (or its placeholder), until a person is picked.**
  Why: the value belongs to the filter, so it's typed where the filter is.
  <!-- 2026-11-30: "when you're typing the from: for the filter (or any filter for that matter that requires a value), you should be typing into the badge" -->

- **A row offers only what fits what you're doing. While picking a person for a filter, Enter and Ctrl+Enter both pick them; actions on a person, such as writing them an email, belong elsewhere (see ROADMAP.md).**
  Why: "we're filtering.. but then its giving me an option to send the person a new email".
  <!-- 2026-11-30: the Ctrl hint said "New email" on a person while picking a from: filter -->

- **Rows ignore the pointer until it moves after the list changes.** A pointer resting over the list must not highlight a row when the results change under it. Moving the pointer, clicking or scrolling re-enables hover.
  Why: Raycast and Spotlight work this way. Without it, typing makes the highlight jump to wherever the mouse happens to sit.
  <!-- 2026-11-30: "fix the second thing" (rows highlighted under a still pointer) -->
