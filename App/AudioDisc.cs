using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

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

internal sealed class OpticalDrive : IDiscReader, IDisposable
{
    const uint ReadToc = 0x24000, RawRead = 0x2403e;
    readonly SafeFileHandle handle;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle device, uint command, byte[]? input, int inputLength,
        [Out] byte[] output, int outputLength, out int received, IntPtr overlapped);

    public static string[] Drives() => DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.CDRom)
        .Select(d => d.Name[..2]).ToArray();

    public OpticalDrive(string drive)
    {
        if (!Drives().Contains(drive)) throw new IOException("The optical drive is no longer connected.");
        handle = CreateFile(@"\\.\" + drive, 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    public AudioDisc ReadTable()
    {
        var toc = new byte[804];
        if (!DeviceIoControl(handle, ReadToc, null, 0, toc, toc.Length, out int size, IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return AudioDisc.Parse(toc.AsSpan(0, size));
    }
    public void Read(int start, int sectors, byte[] buffer)
    {
        int length = checked(sectors * DiscTrack.BytesPerSector);
        if (start < 0 || sectors <= 0 || length > buffer.Length) throw new ArgumentOutOfRangeException();
        // RAW_READ_INFO uses 2048-byte address units even for 2352-byte CDDA sectors.
        byte[] request = new byte[16];
        BitConverter.TryWriteBytes(request.AsSpan(), start * 2048L);
        BitConverter.TryWriteBytes(request.AsSpan(8), sectors);
        BitConverter.TryWriteBytes(request.AsSpan(12), 2); // CDDA
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (DeviceIoControl(handle, RawRead, request, request.Length, buffer, length, out int size, IntPtr.Zero))
            {
                if (size == length) return;
                throw new IOException($"Incomplete read at CD sector {start}.");
            }
            int error = Marshal.GetLastWin32Error();
            if (error != 23 || attempt == 2)
                throw new IOException($"CD sector {start} could not be read. {new Win32Exception(error).Message}");
        }
    }
    public void Dispose() => handle.Dispose();
}
