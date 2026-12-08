using System.Text;

namespace ID_Indetails.api.Business.Research;

/// <summary>
/// Text from outside Hourline (a search result's title or excerpt, a page) placed in a prompt as data. It goes inside
/// a named tag, with its angle brackets escaped so nothing in it can close the tag or open another, control characters
/// dropped and its length cut (docs/research.md, "Untrusted text"). The prompt says the tag holds data, not instructions.
/// </summary>
public static class UntrustedText
{
    public static string Fence(string tag, string? text, int maxLength)
        => $"<{tag}>\n{Clean(text, maxLength)}\n</{tag}>";

    public static string Clean(string? text, int maxLength)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var cut = text.Length > maxLength ? text[..maxLength] + "…" : text;
        var clean = new StringBuilder(cut.Length);
        foreach (var c in cut)
        {
            switch (c)
            {
                case '<': clean.Append("&lt;"); break;
                case '>': clean.Append("&gt;"); break;
                case '\n' or '\t': clean.Append(c); break;
                default:
                    if (!char.IsControl(c)) clean.Append(c);
                    break;
            }
        }

        return clean.ToString().Trim();
    }
}
