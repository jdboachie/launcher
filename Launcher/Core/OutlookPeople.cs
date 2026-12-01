namespace Launcher;

/// <summary>Someone you've had email from or sent email to: their name, address, how many emails, and the latest.</summary>
public sealed record Person(string Name, string Address, int Emails, DateTime Last);

/// <summary>An email's people, as the index has them: who sent it and who it went to, names and addresses side by side.</summary>
public sealed record MailPeople(string[] FromNames, string[] FromAddresses, string[] ToNames, string[] ToAddresses, DateTime When);

/// <summary>
/// The people in Outlook's mail, gathered from who sent and received the emails the index finds. Windows keeps no
/// other list of them that another program may read (Outlook's own address book is only open to code inside
/// Outlook), and the people you email are the ones you'd look for. They're the choices for a "from:" or "to:" filter.
/// </summary>
public static class OutlookPeople
{
    /// <summary>
    /// The people in <paramref name="emails"/> that <paramref name="query"/> finds (every word typed starting a word
    /// of their name or address), best first: those whose name has every word before those found by address alone,
    /// then those with the most emails, then most lately. With a <paramref name="role"/>, only those on that side of
    /// the emails: for "from:", who sent them; for "to:", who they went to. You (<paramref name="me"/>) are on nearly
    /// every email, so you're among them only once you type your name ("from:jude", for what you sent). No one
    /// without an internet address is (a mail system's internal one can't be written to or searched by).
    /// </summary>
    public static List<Person> Gather(IEnumerable<MailPeople> emails, string query, string? me, MailRole? role = null)
    {
        var words = OutlookMail.Words(query);
        // You're on nearly every email: left out until your name's typed.
        if (words.Count > 0) me = null;
        var byAddress = new Dictionary<string, (string Name, string Address, int Emails, DateTime Last)>(StringComparer.OrdinalIgnoreCase);
        foreach (var email in emails)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var from = role == MailRole.To ? Enumerable.Empty<(string Name, string Address)>() : Pairs(email.FromNames, email.FromAddresses);
            var to = role == MailRole.From ? Enumerable.Empty<(string Name, string Address)>() : Pairs(email.ToNames, email.ToAddresses);
            foreach (var (name, address) in from.Concat(to))
            {
                if (!address.Contains('@') || string.Equals(address, me, StringComparison.OrdinalIgnoreCase) || !seen.Add(address)) continue;
                if (byAddress.TryGetValue(address, out var known))
                    // The newest email's name for them wins: names get corrected more than they go stale.
                    byAddress[address] = (email.When > known.Last && name.Length > 0 ? name : known.Name, known.Address,
                        known.Emails + 1, email.When > known.Last ? email.When : known.Last);
                else
                    byAddress[address] = (name.Length > 0 ? name : address, address, 1, email.When);
            }
        }

        return byAddress.Values
            .Select(p => (Person: new Person(p.Name, p.Address, p.Emails, p.Last), Found: Found(words, p.Name, p.Address)))
            .Where(p => p.Found > 0)
            .OrderByDescending(p => p.Found)
            .ThenByDescending(p => p.Person.Emails)
            .ThenByDescending(p => p.Person.Last)
            .Select(p => p.Person)
            .ToList();
    }

    private static IEnumerable<(string Name, string Address)> Pairs(string[] names, string[] addresses) =>
        addresses.Select((address, i) => (i < names.Length ? names[i].Trim() : "", address.Trim()));

    /// <summary>2 if every word typed starts a word of the name, 1 if of the name or address, 0 if not; 2 when nothing's typed.</summary>
    private static int Found(List<string> words, string name, string address)
    {
        if (words.Count == 0) return 2;
        var inName = OutlookMail.Words(name);
        var inAddress = OutlookMail.Words(address);
        bool Starts(List<string> of, string w) => of.Any(x => x.StartsWith(w, StringComparison.CurrentCultureIgnoreCase));
        if (words.All(w => Starts(inName, w))) return 2;
        return words.All(w => Starts(inName, w) || Starts(inAddress, w)) ? 1 : 0;
    }
}
