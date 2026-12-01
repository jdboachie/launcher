# Roadmap

What we want to build next. Each item says what it is, and anything already worked out about how.

## Actions

Things you *do* to a result, beyond opening it: kept apart from searching and filtering, so a row never offers
something unrelated to what you're in the middle of.

- **Send a new email to someone.** Open Outlook's new-email window with the person in To. Worked out: Outlook's
  automation does it, on the "Outlook" thread `MailSearch.Open` uses: `CreateItem(0)` (a mail item),
  `Recipients.Add(address)`, `AllowSetForegroundWindow(ASFW_ANY)`, then `Display()`, releasing each COM object after.
  The people come from mail (`MailSearch.People`, `OutlookPeople.Gather`). Not offered while picking a person for a
  `from:`/`to:` filter: there you're filtering, not writing.
- **Do it from the list.** Typed as what you want, run on Enter, as Windows Search's new inline actions: turn dark
  mode, night light or Bluetooth on or off; mute; dim the screen; do not disturb; minimize all windows; snap two
  apps side by side. Most are one setting or one system call; they'd join the commands there are (Lock, Sleep,
  Shut Down). Each should say its current state ("Dark mode: On"), as Start Launcher with Windows does.

## Finding

- **Forgive typos in names.** Letters in order already find a name with letters dropped ("ntpd", "utlook"); add a
  wrong letter or an extra one ("outlok", "outllook"), as Windows Search now does for apps. A score below the
  current ones in `Matcher` (an edit distance of one or two, on names of some length), so it never outranks a real
  match. Test-first.
- **Synonyms for apps and commands.** Settings' pages are found by Windows' own keywords ("wifi" → Network &
  internet); apps and commands have none ("calculator" → Calculator works, "calc" → Calculator works, but "browser"
  finds nothing).
- **System places by name.** This PC, Recycle Bin, Network, Quick access: shell folders that aren't apps or files
  on disk, so the launcher can't find them now. Opened as File Explorer opens them (`shell:` names).

## Showing

- **Recent searches, with nothing typed.** Windows Search's home now leads with them. Here the empty search lists
  your most-used apps; recent searches (what you typed, then picked) could head that list.
- **More to tell similar files apart.** When names clash, a detail on the right: when it changed, or its size. A
  preview of a document or photo is Windows' plan; the launcher already shows images' and videos' thumbnails.

Source for the Windows Search items: the Windows Insider posts of 2026-07-13 ("Improving Windows Search Box, with
less clutter and more control") and 2026-10-07 ("From searching to doing").
