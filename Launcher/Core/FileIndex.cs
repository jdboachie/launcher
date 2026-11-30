namespace Launcher;

/// <summary>A file or folder that matched a search.</summary>
public readonly record struct FileHit(string Path, string Name, FileAttributes Attributes, DateTime Modified, double Score)
{
    public bool IsFolder => (Attributes & FileAttributes.Directory) != 0;
}

/// <summary>
/// The names of the files and folders under the folders being searched, held in memory so a search never touches
/// the disk. Every name is also kept lowercased, end to end in one buffer, so a search starts with a single
/// vectorised scan of that buffer for the typed word and only scores the names it lands in.
/// Safe to search on one thread while another applies changes. Built whole by <see cref="FileIndexBuilder"/>
/// (a crawl), then kept current one change at a time (a file watcher).
/// </summary>
public sealed class FileIndex
{
    /// <summary>
    /// Recently changed files rank a little higher, by up to this much (in a day), fading over a month: enough to
    /// order files that match as well, never enough to lift one above a better match.
    /// </summary>
    public const double MaxRecencyBonus = 5;

    /// <summary>
    /// A file scores this much less than an app or command that matches as well, so the app wins a tie ("Code" the
    /// app over a "Code" folder), even against a file changed today. Only a tie: a file that matches better (a
    /// shorter name the query starts) ranks above the app, as files and apps share one scale.
    /// </summary>
    public const double FilePenalty = MaxRecencyBonus;

    private readonly object _gate = new();
    private Data _data;
    private int _version;

    // The last search's matches: typing more only narrows them, so the next search looks at those alone.
    private string _lastQuery = "";
    private int _lastVersion = -1;
    private int[] _lastMatches = [];
    private int _lastMatchCount;
    private int[] _spare = []; // The other buffer: each search writes its matches here, then the two swap.

    public FileIndex() => _data = new Data();

    private FileIndex(Data data) => _data = data;

    /// <summary>How many files and folders are in the index.</summary>
    public int Count
    {
        get
        {
            lock (_gate) return _data.Live;
        }
    }

    /// <summary>Swaps in a freshly built index.</summary>
    public void Replace(FileIndexBuilder built)
    {
        lock (_gate)
        {
            _data = built.Build();
            _version++;
        }
    }

    /// <summary>Adds everything a crawl of one folder found (a folder moved in), assumed not to be in the index yet.</summary>
    public void Merge(FileIndexBuilder built)
    {
        var from = built.Build();
        lock (_gate)
        {
            var data = _data;
            for (var i = 0; i < from.Count; i++)
                if (from.Names[i] is { } name)
                    data.Append(data.FolderId(from.Folders[from.Parents[i]]), name, from.Attributes[i], new DateTime(from.Modified[i], DateTimeKind.Utc));
            _version++;
        }
    }

    /// <summary>Adds a file or folder, or updates its time if it's already there.</summary>
    public void Add(string path, bool isFolder, DateTime modified, FileAttributes attributes = 0)
    {
        attributes = WithKind(attributes, isFolder);
        var (folder, name) = Split(path);
        if (name.Length == 0) return;
        lock (_gate)
        {
            var data = _data;
            var parent = data.FolderId(folder);
            var at = data.Find(parent, name);
            if (at >= 0)
            {
                data.Modified[at] = Ticks(modified);
                data.Attributes[at] = attributes;
            }
            else
            {
                data.Append(parent, name, attributes, modified);
                _version++;
            }
        }
    }

    /// <summary>Removes a file, or a folder and everything in it.</summary>
    public void Remove(string path)
    {
        path = Path.TrimEndingDirectorySeparator(path);
        var (folder, name) = Split(path);
        lock (_gate)
        {
            var data = _data;
            if (data.FolderIds.TryGetValue(folder, out var parent))
            {
                var at = data.Find(parent, name);
                if (at >= 0) data.Delete(at);
            }
            var under = data.FoldersUnder(path);
            if (under.Count > 0)
                for (var i = 0; i < data.Count; i++)
                    if (data.Names[i] is not null && under.Contains(data.Parents[i])) data.Delete(i);
            data.CompactIfSparse();
            _version++;
        }
    }

    /// <summary>A file or folder renamed or moved. A folder's contents go with it.</summary>
    public void Rename(string oldPath, string newPath, bool isFolder, DateTime modified, FileAttributes attributes = 0)
    {
        attributes = WithKind(attributes, isFolder);
        oldPath = Path.TrimEndingDirectorySeparator(oldPath);
        newPath = Path.TrimEndingDirectorySeparator(newPath);
        var (oldFolder, oldName) = Split(oldPath);
        var (newFolder, newName) = Split(newPath);
        lock (_gate)
        {
            var data = _data;
            var at = data.FolderIds.TryGetValue(oldFolder, out var oldParent) ? data.Find(oldParent, oldName) : -1;
            if (at >= 0)
            {
                // Removed and added again rather than changed in place, so the names stay in order in the buffer.
                if (attributes == WithKind(0, isFolder)) attributes = data.Attributes[at];
                modified = new DateTime(data.Modified[at], DateTimeKind.Utc);
                data.Delete(at);
            }
            data.Append(data.FolderId(newFolder), newName, attributes, modified);
            data.MoveFolders(oldPath, newPath);
            data.CompactIfSparse();
            _version++;
        }
    }

    /// <summary>
    /// The best <paramref name="limit"/> matches for <paramref name="query"/>: every word typed must appear in the
    /// name. <paramref name="bonus"/> adds a score by path (how often it's been opened), looked up for the best few only.
    /// A search overtaken by a newer one (<paramref name="cancel"/>) stops within a few thousand names.
    /// </summary>
    public List<FileHit> Search(string query, int limit, DateTime now, Func<string, double>? bonus = null,
        CancellationToken cancel = default)
    {
        var tokens = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0 || limit <= 0) return [];
        // The rarest-looking word (the longest) rejects the most names in the first, cheapest check.
        var filter = tokens.MaxBy(t => t.Length)!;
        var normalized = string.Join(' ', tokens);
        var nowTicks = Ticks(now);

        lock (_gate)
        {
            var data = _data;
            var narrowing = _lastVersion == _version && _lastQuery.Length > 0 &&
                            normalized.StartsWith(_lastQuery, StringComparison.Ordinal);
            var candidates = narrowing ? _lastMatches : null;
            var total = narrowing ? _lastMatchCount : data.Count;

            var matches = _spare.Length >= total ? _spare : new int[Math.Max(256, total)];
            var count = 0;
            // The best few by score so far, worst on top, so a better one replaces it.
            var best = new PriorityQueue<int, double>();
            var keep = limit * 3;

            // A name with the longest word at <position> (in its lowercased form).
            void Consider(int i, int position)
            {
                var name = data.Names[i];
                if (name is null) return;
                var lower = data.LowerName(i);
                foreach (var token in tokens)
                    if (!ReferenceEquals(token, filter) && !lower.Contains(token, StringComparison.Ordinal)) return;
                matches[count++] = i;
                // Once the best few are in, a name that can't beat the worst of them isn't worth scoring.
                var worst = double.MinValue;
                var full = best.Count == keep && best.TryPeek(out _, out worst);
                if (full && FileMatch.BestPossible(tokens.Length, position) + MaxRecencyBonus <= worst) return;
                var match = FileMatch.Score(tokens, name, lower);
                if (match <= 0) return; // In it, but not a match (one letter, not where the name starts).
                var score = match + Recency(data.Modified[i], nowTicks);
                if (!full) best.Enqueue(i, score);
                else if (score > worst) best.EnqueueDequeue(i, score);
            }

            if (candidates is not null)
            {
                for (var c = 0; c < total; c++)
                {
                    if ((c & 0xFFF) == 0) cancel.ThrowIfCancellationRequested();
                    var position = data.LowerName(candidates[c]).IndexOf(filter, StringComparison.Ordinal);
                    if (position >= 0) Consider(candidates[c], position);
                }
            }
            else
            {
                // One scan of all the names for the word; each hit is in the name whose text starts at or before it.
                var buffer = data.Lower.AsSpan(0, data.LowerLength);
                var at = 0;
                var steps = 0;
                while (at < buffer.Length)
                {
                    if ((++steps & 0xFFF) == 0) cancel.ThrowIfCancellationRequested();
                    var found = buffer[at..].IndexOf(filter, StringComparison.Ordinal);
                    if (found < 0) break;
                    var entry = data.EntryAt(at + found);
                    Consider(entry, at + found - data.Offsets[entry]);
                    at = data.EndOf(entry); // On to the next name: one hit per name is enough.
                }
            }

            _lastQuery = normalized;
            _lastVersion = _version;
            _spare = _lastMatches;
            _lastMatches = matches;
            _lastMatchCount = count;

            var hits = new List<FileHit>(best.Count);
            while (best.TryDequeue(out var i, out var score))
            {
                var path = data.PathOf(i);
                hits.Add(new FileHit(path, data.Names[i]!, data.Attributes[i], new DateTime(data.Modified[i], DateTimeKind.Utc),
                    score + (bonus?.Invoke(path) ?? 0) - FilePenalty));
            }
            return hits
                .OrderByDescending(h => h.Score)
                .ThenBy(h => h.Name.Length)
                .ThenBy(h => h.Name, StringComparer.CurrentCultureIgnoreCase)
                .Take(limit)
                .ToList();
        }
    }

    /// <summary>
    /// The icons the indexed files and folders show (<see cref="FileIconKey"/>), to have them ready before any is
    /// searched for: every kind there is, then the paths of those with an icon of their own, most recently changed
    /// first, at most <paramref name="maxOwn"/> of them.
    /// </summary>
    public List<string> IconKeys(int maxOwn)
    {
        var kinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seen = kinds.GetAlternateLookup<ReadOnlySpan<char>>();
        var own = new List<(long Modified, string Path)>();
        lock (_gate)
        {
            var data = _data;
            for (var i = 0; i < data.Count; i++)
            {
                if (data.Names[i] is not { } name) continue;
                var attributes = data.Attributes[i];
                if (FileIconKey.HasOwn(name, attributes))
                {
                    own.Add((data.Modified[i], data.PathOf(i)));
                    continue;
                }
                // Most names are of a kind already seen: look it up without making a string.
                var kind = (attributes & FileAttributes.Directory) != 0 ? FileIconKey.Folder.AsSpan() : Path.GetExtension(name.AsSpan());
                if (kind.IsEmpty) kind = ".";
                if (!seen.Contains(kind)) kinds.Add(FileIconKey.Kind(name, attributes));
            }
        }
        own.Sort((a, b) => b.Modified.CompareTo(a.Modified));
        return [.. kinds, .. own.Take(maxOwn).Select(o => o.Path)];
    }

    /// <summary>The bonus for being changed (or opened) lately: up to <see cref="MaxRecencyBonus"/>, gone after 30 days.</summary>
    public static double Recency(DateTime modified, DateTime now) => Recency(Ticks(modified), Ticks(now));

    private static double Recency(long modified, long nowTicks)
    {
        var days = (nowTicks - modified) / (double)TimeSpan.TicksPerDay;
        return days is < 0 or > 30 ? 0 : MaxRecencyBonus * (1 - days / 30);
    }

    /// <summary>The attributes, with Directory set or not to say which this is.</summary>
    internal static FileAttributes WithKind(FileAttributes attributes, bool isFolder) =>
        isFolder ? attributes | FileAttributes.Directory : attributes & ~FileAttributes.Directory;

    /// <summary>Times are kept as UTC ticks: comparing them is then plain arithmetic.</summary>
    private static long Ticks(DateTime time) => time.Kind == DateTimeKind.Unspecified ? time.Ticks : time.ToUniversalTime().Ticks;

    private static (string Folder, string Name) Split(string path)
    {
        path = Path.TrimEndingDirectorySeparator(path);
        return (Path.GetDirectoryName(path) ?? "", Path.GetFileName(path));
    }

    // ---- The cache on disk: folders, then entries, read back as they were written ----

    private const int CacheVersion = 3;

    public void Save(string path)
    {
        Data data;
        lock (_gate) data = _data.Compacted();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        using (var writer = new BinaryWriter(File.Create(temporary)))
        {
            writer.Write(CacheVersion);
            writer.Write(data.Folders.Count);
            foreach (var folder in data.Folders) writer.Write(folder);
            writer.Write(data.Count);
            for (var i = 0; i < data.Count; i++)
            {
                writer.Write(data.Parents[i]);
                writer.Write((int)data.Attributes[i]);
                writer.Write(data.Modified[i]);
                writer.Write(data.Names[i]!);
            }
        }
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>The index as last saved, or an empty one if there's none or it can't be read.</summary>
    public static FileIndex Load(string path)
    {
        try
        {
            using var reader = new BinaryReader(File.OpenRead(path));
            if (reader.ReadInt32() != CacheVersion) return new FileIndex();
            var data = new Data();
            var folders = reader.ReadInt32();
            for (var i = 0; i < folders; i++) data.FolderId(reader.ReadString());
            var count = reader.ReadInt32();
            data.Reserve(count);
            for (var i = 0; i < count; i++)
            {
                var parent = reader.ReadInt32();
                var attributes = (FileAttributes)reader.ReadInt32();
                var modified = reader.ReadInt64();
                var name = reader.ReadString();
                if ((uint)parent < (uint)folders) data.Append(parent, name, attributes, new DateTime(modified, DateTimeKind.Utc));
            }
            return new FileIndex(data);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or EndOfStreamException or FormatException)
        {
            return new FileIndex();
        }
    }

    /// <summary>The index's storage: one entry per file or folder in parallel arrays, each pointing at its folder's path.</summary>
    internal sealed class Data
    {
        public readonly List<string> Folders = [];
        public readonly Dictionary<string, int> FolderIds = new(StringComparer.OrdinalIgnoreCase);
        public string?[] Names = new string?[256];
        public int[] Parents = new int[256];
        public long[] Modified = new long[256];
        /// <summary>As the crawl found them: which are folders, and what picking an icon needs (customised folders, online-only files).</summary>
        public FileAttributes[] Attributes = new FileAttributes[256];
        public int Count;
        public int Live;

        /// <summary>Every name lowercased, each followed by a null, in entry order; <see cref="Offsets"/> says where each starts.</summary>
        public char[] Lower = new char[4096];
        public int LowerLength;
        public int[] Offsets = new int[256];

        public int FolderId(string path)
        {
            if (FolderIds.TryGetValue(path, out var id)) return id;
            id = Folders.Count;
            Folders.Add(path);
            FolderIds[path] = id;
            return id;
        }

        public int FolderId(ReadOnlySpan<char> path) =>
            FolderIds.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(path, out var id) ? id : FolderId(path.ToString());

        public void Reserve(int count)
        {
            if (count <= Names.Length) return;
            Array.Resize(ref Names, count);
            Array.Resize(ref Parents, count);
            Array.Resize(ref Modified, count);
            Array.Resize(ref Attributes, count);
            Array.Resize(ref Offsets, count);
        }

        public void Append(int parent, string name, FileAttributes attributes, DateTime modified)
        {
            if (Count == Names.Length) Reserve(Count * 2);
            Names[Count] = name;
            Parents[Count] = parent;
            Modified[Count] = Ticks(modified);
            Attributes[Count] = attributes;
            Offsets[Count] = LowerLength;
            if (LowerLength + name.Length + 1 > Lower.Length) Array.Resize(ref Lower, Math.Max(Lower.Length * 2, LowerLength + name.Length + 1));
            LowerLength += name.AsSpan().ToLowerInvariant(Lower.AsSpan(LowerLength));
            Lower[LowerLength++] = '\0';
            Count++;
            Live++;
        }

        public ReadOnlySpan<char> LowerName(int at) => Lower.AsSpan(Offsets[at], (at + 1 < Count ? Offsets[at + 1] : LowerLength) - Offsets[at] - 1);

        /// <summary>The entry whose name covers position <paramref name="at"/> in <see cref="Lower"/>.</summary>
        public int EntryAt(int at)
        {
            var found = Array.BinarySearch(Offsets, 0, Count, at);
            return found >= 0 ? found : ~found - 1;
        }

        /// <summary>Where the name after <paramref name="at"/>'s starts in <see cref="Lower"/>.</summary>
        public int EndOf(int at) => at + 1 < Count ? Offsets[at + 1] : LowerLength;

        public int Find(int parent, string name)
        {
            for (var i = 0; i < Count; i++)
                if (Parents[i] == parent && string.Equals(Names[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        public void Delete(int at)
        {
            if (Names[at] is null) return;
            Names[at] = null;
            Live--;
        }

        public string PathOf(int at) => Path.Join(Folders[Parents[at]], Names[at]);

        /// <summary>The ids of <paramref name="path"/> and every folder in it.</summary>
        public HashSet<int> FoldersUnder(string path)
        {
            var ids = new HashSet<int>();
            for (var id = 0; id < Folders.Count; id++)
                if (IsSameOrUnder(Folders[id], path)) ids.Add(id);
            return ids;
        }

        public void MoveFolders(string oldPath, string newPath)
        {
            for (var id = 0; id < Folders.Count; id++)
            {
                var folder = Folders[id];
                if (!IsSameOrUnder(folder, oldPath)) continue;
                var moved = newPath + folder[oldPath.Length..];
                FolderIds.Remove(folder);
                Folders[id] = moved;
                FolderIds[moved] = id;
            }
        }

        /// <summary>Deleted entries are left as gaps; once they're a quarter of the index, close them up.</summary>
        public void CompactIfSparse()
        {
            if (Count - Live > Math.Max(1024, Count / 4)) Compact();
        }

        public Data Compacted()
        {
            var copy = new Data();
            foreach (var folder in Folders) copy.FolderId(folder);
            copy.Reserve(Live);
            for (var i = 0; i < Count; i++)
                if (Names[i] is { } name) copy.Append(Parents[i], name, Attributes[i], new DateTime(Modified[i], DateTimeKind.Utc));
            return copy;
        }

        private void Compact()
        {
            var copy = Compacted();
            (Names, Parents, Modified, Attributes, Offsets, Lower) = (copy.Names, copy.Parents, copy.Modified, copy.Attributes, copy.Offsets, copy.Lower);
            (Count, Live, LowerLength) = (copy.Count, copy.Live, copy.LowerLength);
        }

        private static bool IsSameOrUnder(string folder, string path) =>
            folder.StartsWith(path, StringComparison.OrdinalIgnoreCase) &&
            (folder.Length == path.Length || folder[path.Length] == Path.DirectorySeparatorChar);
    }
}

/// <summary>Collects a crawl's files and folders, for <see cref="FileIndex.Replace"/>.</summary>
public sealed class FileIndexBuilder
{
    private readonly FileIndex.Data _data = new();

    public int Count => _data.Live;

    /// <summary>Adds a file or folder found in <paramref name="folder"/> (a span, so a crawl needn't make a string per folder).</summary>
    public void Add(ReadOnlySpan<char> folder, string name, bool isFolder, DateTime modified, FileAttributes attributes = 0) =>
        _data.Append(_data.FolderId(folder), name, FileIndex.WithKind(attributes, isFolder), modified);

    internal FileIndex.Data Build() => _data;
}
