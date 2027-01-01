#nullable enable
using System.Text;
using System.Text.RegularExpressions;

namespace Kian.DatabaseMigrator;

// The input is reviewed, embedded repository SQL, not user-supplied SQL.
// GO is a client batch separator; it is not a T-SQL statement.
internal static partial class SqlBatches
{
    [GeneratedRegex(@"^\s*GO\s*(?:--.*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Separator();

    [GeneratedRegex(@"^\s*(?:GO\b|USE\b|:|!!)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Unsupported();

    internal static IReadOnlyList<string> Split(string script)
    {
        var batches = new List<string>();
        var batch = new StringBuilder();
        var state = new LexicalState();
        using var reader = new StringReader(script);
        while (reader.ReadLine() is { } line)
        {
            if (state.IsNormal && Separator().IsMatch(line))
            {
                Flush(batch, batches);
                continue;
            }
            if (state.IsNormal && Unsupported().IsMatch(line))
                throw new InvalidOperationException("Unsupported GO repetition, SQLCMD directive or database switch.");
            state.Scan(line);
            batch.AppendLine(line);
        }
        if (!state.IsNormal)
            throw new InvalidOperationException("Unterminated SQL string, identifier or block comment.");
        Flush(batch, batches);
        return batches;
    }

    private static void Flush(StringBuilder buffer, List<string> batches)
    {
        var text = buffer.ToString();
        if (!string.IsNullOrWhiteSpace(text))
            batches.Add(text);
        buffer.Clear();
    }

    private sealed class LexicalState
    {
        private char _quote;
        private int _commentDepth;
        internal bool IsNormal => _quote == '\0' && _commentDepth == 0;

        internal void Scan(string line)
        {
            var i = 0;
            while (i < line.Length)
            {
                var current = line[i++];
                var next = i < line.Length ? line[i] : '\0';
                if (_commentDepth > 0)
                {
                    if (current == '/' && next == '*') { _commentDepth++; i++; }
                    else if (current == '*' && next == '/') { _commentDepth--; i++; }
                    continue;
                }
                if (_quote != '\0')
                {
                    if (current != _quote) continue;
                    if (next == _quote) { i++; continue; }
                    _quote = '\0';
                    continue;
                }
                if (current == '-' && next == '-') break;
                if (current == '/' && next == '*') { _commentDepth++; i++; continue; }
                if (current is '\'' or '"') _quote = current;
                else if (current == '[') _quote = ']';
            }
        }
    }
}
