using System.Globalization;
using System.Text;

namespace JitHub.Git.Status.Internal;

/// <summary>
/// Reads <c>git status --porcelain=v2 -z --branch --show-stash</c>. Each record ends with a
/// null character, and a rename's original path is the record after it. Unknown header lines
/// are skipped so newer Git versions can add them.
/// </summary>
internal static class PorcelainStatusParser
{
    private const string InitialCommit = "(initial)";
    private const string DetachedHead = "(detached)";

    public static GitStatusSnapshot Parse(ReadOnlySpan<byte> output)
    {
        List<string> records = SplitRecords(output);
        string? commitId = null;
        string? headName = null;
        string? upstream = null;
        int? ahead = null;
        int? behind = null;
        int stashCount = 0;
        List<GitStatusEntry> entries = [];

        for (int index = 0; index < records.Count; index++)
        {
            string record = records[index];
            if (record.Length < 2 || record[1] != ' ')
            {
                throw new FormatException("A status record is too short.");
            }

            switch (record[0])
            {
                case '#':
                    ReadHeader(record[2..], ref commitId, ref headName, ref upstream, ref ahead, ref behind, ref stashCount);
                    break;
                case '1':
                    entries.Add(ReadChanged(record));
                    break;
                case '2':
                    if (index + 1 >= records.Count)
                    {
                        throw new FormatException("A rename record has no original path.");
                    }

                    entries.Add(ReadRenamed(record, records[++index]));
                    break;
                case 'u':
                    entries.Add(ReadUnmerged(record));
                    break;
                case '?':
                    entries.Add(new GitStatusEntry(GitStatusEntryKind.Untracked, ReadPath(record[2..]), null, GitChange.None, GitChange.None, null, null));
                    break;
                case '!':
                    entries.Add(new GitStatusEntry(GitStatusEntryKind.Ignored, ReadPath(record[2..]), null, GitChange.None, GitChange.None, null, null));
                    break;
                default:
                    throw new FormatException("A status record has an unknown type.");
            }
        }

        return new GitStatusSnapshot(new GitBranchStatus(commitId, headName, upstream, ahead, behind), stashCount, entries);
    }

    private static List<string> SplitRecords(ReadOnlySpan<byte> output)
    {
        List<string> records = [];
        while (!output.IsEmpty)
        {
            int end = output.IndexOf((byte)0);
            if (end < 0)
            {
                throw new FormatException("The last status record isn't terminated.");
            }

            records.Add(Encoding.UTF8.GetString(output[..end]));
            output = output[(end + 1)..];
        }

        return records;
    }

    private static void ReadHeader(
        string header,
        ref string? commitId,
        ref string? headName,
        ref string? upstream,
        ref int? ahead,
        ref int? behind,
        ref int stashCount)
    {
        int space = header.IndexOf(' ', StringComparison.Ordinal);
        if (space < 0)
        {
            return;
        }

        string name = header[..space];
        string value = header[(space + 1)..];
        switch (name)
        {
            case "branch.oid":
                commitId = value == InitialCommit ? null : value;
                break;
            case "branch.head":
                headName = value == DetachedHead ? null : value;
                break;
            case "branch.upstream":
                upstream = value;
                break;
            case "branch.ab":
                string[] counts = value.Split(' ');
                if (counts.Length != 2 || !counts[0].StartsWith('+') || !counts[1].StartsWith('-'))
                {
                    throw new FormatException("The ahead and behind counts are malformed.");
                }

                ahead = ReadCount(counts[0][1..]);
                behind = ReadCount(counts[1][1..]);
                break;
            case "stash":
                stashCount = ReadCount(value);
                break;
        }
    }

    // 1 <XY> <sub> <mH> <mI> <mW> <hH> <hI> <path>
    private static GitStatusEntry ReadChanged(string record)
    {
        string[] fields = SplitFields(record, 9);
        return new GitStatusEntry(
            GitStatusEntryKind.Changed,
            ReadPath(fields[8]),
            null,
            ReadChange(fields[1][0]),
            ReadChange(fields[1][1]),
            ReadSubmodule(fields[2]),
            fields[7]);
    }

    // 2 <XY> <sub> <mH> <mI> <mW> <hH> <hI> <X><score> <path>, then <origPath>
    private static GitStatusEntry ReadRenamed(string record, string originalPath)
    {
        string[] fields = SplitFields(record, 10);
        return new GitStatusEntry(
            GitStatusEntryKind.RenamedOrCopied,
            ReadPath(fields[9]),
            ReadPath(originalPath),
            ReadChange(fields[1][0]),
            ReadChange(fields[1][1]),
            ReadSubmodule(fields[2]),
            fields[7]);
    }

    // u <XY> <sub> <m1> <m2> <m3> <mW> <h1> <h2> <h3> <path>
    private static GitStatusEntry ReadUnmerged(string record)
    {
        string[] fields = SplitFields(record, 11);
        return new GitStatusEntry(
            GitStatusEntryKind.Unmerged,
            ReadPath(fields[10]),
            null,
            ReadChange(fields[1][0]),
            ReadChange(fields[1][1]),
            ReadSubmodule(fields[2]),
            null);
    }

    private static string[] SplitFields(string record, int count)
    {
        string[] fields = record.Split(' ', count);
        if (fields.Length != count || fields[1].Length != 2)
        {
            throw new FormatException("A status entry has the wrong number of fields.");
        }

        return fields;
    }

    private static string ReadPath(string path) =>
        path.Length == 0 ? throw new FormatException("A status entry has an empty path.") : path;

    private static GitSubmoduleState? ReadSubmodule(string field)
    {
        if (field == "N...")
        {
            return null;
        }

        if (field.Length != 4 || field[0] != 'S')
        {
            throw new FormatException("A submodule state is malformed.");
        }

        return new GitSubmoduleState(
            commitChanged: field[1] == 'C',
            hasTrackedChanges: field[2] == 'M',
            hasUntrackedFiles: field[3] == 'U');
    }

    private static GitChange ReadChange(char code) => code switch
    {
        '.' => GitChange.None,
        'M' => GitChange.Modified,
        'T' => GitChange.TypeChanged,
        'A' => GitChange.Added,
        'D' => GitChange.Deleted,
        'R' => GitChange.Renamed,
        'C' => GitChange.Copied,
        'U' => GitChange.Unmerged,
        _ => throw new FormatException("A status code is unknown."),
    };

    private static int ReadCount(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
            ? value
            : throw new FormatException("A count is malformed.");
}
