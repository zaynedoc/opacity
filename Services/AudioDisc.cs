using System.Security.Cryptography;
using System.Text;

namespace Opal;

internal sealed record DiscTrack(int Number, int Start, int Sectors)
{
    public const int BytesPerSector = 2352;
    public double Seconds => Sectors / 75d;
}

internal sealed record AudioDisc(string Id, DiscTrack[] Tracks)
{
    // Windows supplies absolute minute/second/frame addresses including the 150-sector lead-in.
    public static AudioDisc Parse(ReadOnlySpan<byte> toc)
    {
        if (toc.Length < 4 || toc[2] != 1 || toc[3] is 0 or > 99 ||
            toc.Length < 4 + 8 * (toc[3] + 1))
            throw new InvalidDataException("No readable audio CD found.");
        int count = toc[3];
        var offsets = new int[count + 1];
        for (int i = 0; i <= count; i++)
        {
            var t = toc.Slice(4 + 8 * i, 8);
            if (t[2] != (i == count ? 0xaa : i + 1) || t[6] >= 60 || t[7] >= 75)
                throw new InvalidDataException("Invalid CD track address.");
            int offset = (t[5] * 60 + t[6]) * 75 + t[7];
            if (i < count && (t[1] & 4) != 0)
            {
                if (i == 0 || i != count - 1)
                    throw new InvalidDataException("Insert an audio CD. This disc contains unsupported data tracks.");
                // Enhanced CD: exclude the final data session and its intersession gap.
                count = i;
                offset -= 11400;
            }
            if (offset < 150 || (i > 0 && offset <= offsets[i - 1]))
                throw new InvalidDataException("Invalid CD track boundaries.");
            offsets[i] = offset;
        }
        var tracks = Enumerable.Range(0, count).Select(i =>
            new DiscTrack(i + 1, offsets[i] - 150, offsets[i + 1] - offsets[i])).ToArray();
        var input = new StringBuilder($"01{count:X2}{offsets[count]:X8}");
        for (int i = 0; i < 99; i++) input.Append((i < count ? offsets[i] : 0).ToString("X8"));
        var id = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(input.ToString())))
            .Replace('+', '.').Replace('/', '_').Replace('=', '-');
        return new(id, tracks);
    }
}

internal interface IDiscReader
{
    AudioDisc ReadTable();
    void Read(int start, int sectors, byte[] buffer);
}
