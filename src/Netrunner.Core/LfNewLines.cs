namespace Netrunner.Core;

/// <summary>
/// Normalizes the line endings of human-readable JSON artifacts to LF.
/// <see cref="System.Text.Json.Utf8JsonWriter"/> indents with
/// <see cref="System.Environment.NewLine"/>, so the same document serializes
/// to different bytes on Windows than on the Linux hosts whose checksums pin
/// these artifacts. The writer escapes control characters inside JSON strings,
/// so raw carriage returns only appear as structural indentation; dropping
/// them from CRLF pairs restores identical bytes on every platform.
/// </summary>
public static class LfNewLines
{
    public static byte[] Normalize(byte[] utf8Json)
    {
        ArgumentNullException.ThrowIfNull(utf8Json);
        if (Array.IndexOf(utf8Json, (byte)'\r') < 0)
        {
            return utf8Json;
        }

        var normalized = new byte[utf8Json.Length];
        int length = 0;
        for (int index = 0; index < utf8Json.Length; index++)
        {
            byte value = utf8Json[index];
            if (value == (byte)'\r'
                && index + 1 < utf8Json.Length
                && utf8Json[index + 1] == (byte)'\n')
            {
                continue;
            }

            normalized[length++] = value;
        }

        return length == utf8Json.Length ? utf8Json : normalized[..length];
    }

    public static string Normalize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return json.Contains('\r')
            ? json.Replace("\r\n", "\n", StringComparison.Ordinal)
            : json;
    }
}
