using Opal;

internal static class LinuxProfileChecks
{
    // Pass the entire synthetic --prepare-release output from Windows, copied
    // to an ext4 sandbox. Use a disposable, unprivileged account.
    public static async Task Run(string fixture, string dir)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
        static void Check(bool ok, string text)
        {
            if (!ok) throw new InvalidDataException(text);
            Console.WriteLine("OK " + text);
        }

        string src = Path.Combine(fixture, "library"), audio = Path.Combine(fixture, "archive");
        var original = new Library(src, portable: false);
        var before = original.Load().OrderBy(s => s.Id).ToArray();
        if (before.Length != 5000 || before.Sum(s => s.Plays) != 15000 || before.Count(s => !s.Missing) != 100)
            throw new InvalidDataException("Expected the Windows release fixture.");
        var first = before[0].Path;
        var roots = new Dictionary<string, string> { [first[..first.LastIndexOf('\\')]] = audio };
        Directory.CreateDirectory(dir);
        string Folder(string name) => Path.Combine(dir, name);
        Csv.Export(Folder("expected.csv"), before);
        for (int pass = 0; pass < 2; pass++)
        {
            string dest = Folder("target" + pass);
            using var review = new Library.Transfer(src, dest, roots);
            var approved = review.Tracks.Where(p => p.Problem == null).Select(p => p.Id).ToHashSet();
            Check(approved.Count == 100 && review.Intervals == 10000, "dry run retains all Windows snapshots");
            review.Publish(approved);
            var db = new Library(dest);
            var after = db.Load().OrderBy(s => s.Id).ToArray();
            Csv.Export(Folder("actual.csv"), after);
            Check(File.ReadAllBytes(Folder("expected.csv")).SequenceEqual(File.ReadAllBytes(Folder("actual.csv")))
                && before.Select(s => s.Id).SequenceEqual(after.Select(s => s.Id))
                && Mix.Read(original).Single().Keys.SequenceEqual(Mix.Read(db).Single().Keys),
                "Windows to Arch CSV, identity, availability and playlist order");
            db.Import("", false, audio, _ => { });
            var rescanned = db.Load();
            Check(rescanned.Count == 5000 && rescanned.Sum(s => s.Plays) == 15000 &&
                rescanned.Count(s => !s.Missing) == 100 && db.Links().Count == 0,
                "reviewed mount rescan preserves IDs and counts without moves");
        }

        var files = Directory.CreateDirectory(Folder("media")).FullName;
        var paths = new[] { "Same.wav", "same.wav", " Café.wav", "Café.wav", "Cafe\u0301.wav" }
            .Select(name => Path.Combine(files, name)).ToArray();
        foreach (var file in paths) SilentFixture.WriteSilence(file, 2);
        var local = new Library(Folder("native"));
        local.Import("", false, files, _ => { });
        var rows = local.Load();
        Check(rows.Count == paths.Length && rows.Select(s => s.Path).ToHashSet().SetEquals(paths),
            "case, whitespace and Unicode normalization remain distinct on disk");
        File.Move(paths[0], paths[0] + ".off");
        Check((await Availability.Missing(rows.ToArray(), default)).SetEquals([paths[0]]), "case-specific removal");
        File.Move(paths[0] + ".off", paths[0]);
        File.SetUnixFileMode(files, UnixFileMode.None);
        try
        {
            Check((await Availability.Missing(rows.ToArray(), default)).Count == paths.Length,
                "permission denial leaves tracks offline");
        }
        finally { File.SetUnixFileMode(files, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
        local.Import("", false, files, _ => { });
        Check(local.Load().Select(s => s.Id).ToHashSet().SetEquals(rows.Select(s => s.Id)),
            "access restored without duplicate tracks");
    }
}
