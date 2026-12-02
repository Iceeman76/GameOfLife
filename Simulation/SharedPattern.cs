using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace GameOfLife.Simulation;

[Flags]
internal enum SharedSettings
{
    None = 0,
    ShowGrid = 1,
    AutoGrow = 4,
    AutoExplode = 8,
    ExplodeEdgeGliders = 16,
    CellTrails = 32,
    ExplosionFire = 64
}

internal sealed record SharedPattern(LifeBoard Board, int Speed, SharedSettings Settings)
{
    public const string Prefix = "#life=";
    private const int MaximumEncodedLength = 12_000;
    private const int MaximumContentLength = 2 * 1024 * 1024;

    public string Encode()
    {
        var content = Encoding.UTF8.GetBytes(FormattableString.Invariant($"1,{Speed},{(int)Settings}\n{RleFile.Save(Board)}"));

        if (content.Length > MaximumContentLength)
        {
            throw new FormatException("This pattern is too large for a link. Use Save .rle or Copy RLE.");
        }

        using var buffer = new MemoryStream();

        using (var compressor = new DeflateStream(buffer, CompressionLevel.Fastest, true))
        {
            compressor.Write(content);
        }

        var encoded = Convert.ToBase64String(buffer.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        if (encoded.Length > MaximumEncodedLength)
        {
            throw new FormatException("This pattern is too large for a link. Use Save .rle or Copy RLE.");
        }

        return Prefix + encoded;
    }

    public static SharedPattern Decode(string fragment)
    {
        var encoded = fragment[Prefix.Length..];

        if (encoded.Length is 0 or > MaximumEncodedLength)
        {
            throw new FormatException("Invalid or oversized pattern link.");
        }

        var base64 = encoded.Replace('-', '+').Replace('_', '/');
        var bytes = Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '='));
        using var compressed = new MemoryStream(bytes);
        using var decompressor = new DeflateStream(compressed, CompressionMode.Decompress);
        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int read;

        while ((read = decompressor.Read(chunk)) > 0)
        {
            if (buffer.Length + read > MaximumContentLength)
            {
                throw new FormatException("The shared pattern is too large.");
            }

            buffer.Write(chunk, 0, read);
        }

        var content = Encoding.UTF8.GetString(buffer.ToArray());
        var separator = content.IndexOf('\n');

        if (separator < 0 || content[..separator].Split(',') is not ["1", var speedText, var settingsText]
            || int.TryParse(speedText, NumberStyles.None, CultureInfo.InvariantCulture, out var speed) is false || speed is < 1 or > 60
            || int.TryParse(settingsText, NumberStyles.None, CultureInfo.InvariantCulture, out var settings) is false || settings is < 0 or > 127)
        {
            throw new FormatException("The pattern link is invalid or uses an unsupported version.");
        }

        return new SharedPattern(RleFile.Load(content[(separator + 1)..]), speed, (SharedSettings)settings);
    }
}
