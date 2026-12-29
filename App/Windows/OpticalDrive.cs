using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Opal;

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
