using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Markdig.Syntax;

namespace MarkdownReader.Translation;

internal static class StructuredLabels
{
    private const string Node = """[A-Za-z][A-Za-z0-9_]*(?:\["(?<label>[^"\[\]<>\x60\\]*)"\])?""";
    private static readonly Regex Statement = new("^" + Node + "(?:[ \\t]*-->[ \\t]*" + Node + ")*;?$");

    internal static bool Read(FencedCodeBlock block, string source, Action<int, string> add)
    {
        if (block.Parent is not MarkdownDocument || block.Info is not ("priority-bars" or "roadmap" or "mermaid") ||
            block.Lines.Count == 0) return false;
        int start = block.Lines.Lines[0].Slice.Start;
        int end = block.Lines.Lines[block.Lines.Count - 1].Slice.End + 1;
        string body = source[start..end];
        var fields = new List<SourceEdit>();
        if (block.Info == "mermaid")
        {
            bool header = false;
            foreach (Match line in Regex.Matches(body, @"[^\r\n]+"))
            {
                string value = line.Value.Trim();
                if (value.Length == 0) continue;
                if (!header)
                {
                    if (!Regex.IsMatch(value, @"^(?:flowchart|graph) (?:TD|TB|LR|RL|BT);?$")) return false;
                    header = true;
                    continue;
                }
                var statement = Statement.Match(value);
                if (!statement.Success) return false;
                foreach (Capture label in statement.Groups["label"].Captures)
                    fields.Add(new(start + line.Index + line.Value.IndexOf(value, StringComparison.Ordinal) + label.Index, label.Value));
            }
        }
        else
        {
            try
            {
                using var json = JsonDocument.Parse(body);
                if (json.RootElement.ValueKind != JsonValueKind.Array) return false;
                var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool priority = block.Info == "priority-bars";
                foreach (var row in json.RootElement.EnumerateArray())
                {
                    if (row.ValueKind != JsonValueKind.Object) return false;
                    var names = new HashSet<string>();
                    if (row.EnumerateObject().Any(p => !names.Add(p.Name))) return false;
                    string? Field(string name) => row.TryGetProperty(name, out var item) &&
                        item.ValueKind == JsonValueKind.String ? item.GetString()?.Trim() : null;
                    string? key = Field(priority ? "label" : "id");
                    if (string.IsNullOrEmpty(key) || !keys.Add(key)) return false;
                    if (priority)
                    {
                        if (string.IsNullOrEmpty(Field("rating")) || !row.TryGetProperty("level", out var level) ||
                            level.ValueKind != JsonValueKind.Number || !level.TryGetInt32(out int n) || n is < 1 or > 5) return false;
                    }
                    else if (string.IsNullOrEmpty(Field("title")) || string.IsNullOrEmpty(Field("description"))) return false;
                }
                var bytes = Encoding.UTF8.GetBytes(body);
                var reader = new Utf8JsonReader(bytes);
                int previousByte = 0, position = start;
                while (reader.Read())
                {
                    if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 2) continue;
                    bool allowed = priority ? reader.ValueTextEquals("label") :
                        reader.ValueTextEquals("title") || reader.ValueTextEquals("description");
                    if (!allowed || !reader.Read() || reader.ValueIsEscaped) continue;
                    int offset = (int)reader.TokenStartIndex + 1;
                    position += Encoding.UTF8.GetCharCount(bytes.AsSpan(previousByte, offset - previousByte));
                    previousByte = offset;
                    fields.Add(new(position, reader.GetString()!));
                }
            }
            catch (JsonException) { return false; }
        }
        foreach (var field in fields) add(field.Start, field.Text);
        return true;
    }
}
