namespace Opal;

internal static class SilentFixture
{
    internal static void WriteSilence(string path, int seconds)
    {
        using var file = new BinaryWriter(new FileStream(path, FileMode.CreateNew));
        int length = 44100 * 4 * seconds;
        file.Write("RIFF"u8);
        file.Write(length + 36);
        file.Write("WAVEfmt "u8);
        file.Write(16); file.Write((short)1); file.Write((short)2);
        file.Write(44100); file.Write(44100 * 4); file.Write((short)4); file.Write((short)16);
        file.Write("data"u8);
        file.Write(length);
        file.BaseStream.SetLength(file.BaseStream.Position + length);
    }
}
