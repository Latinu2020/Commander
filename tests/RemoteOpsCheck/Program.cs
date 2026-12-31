using Commander;

// Verifică RemoteOps cu un server fals, în memorie. Cod de ieșire 0 = OK.
int failed = 0;
void Check(bool ok, string what) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) failed++; }
bool Refused(Action a) { try { a(); return false; } catch (IOException) { return true; } }

string root = Path.Combine(Path.GetTempPath(), "RemoteOpsCheck-" + Guid.NewGuid().ToString("N"));
string P(params string[] parts) => Path.Combine([root, .. parts]);
void Put(string path, string text) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text); }
bool Down(FakeFs fs, string remote, bool dir, string local, bool overwrite) =>
    RemoteOps.DownloadPath(fs, remote, dir, local, overwrite, _ => { }, CancellationToken.None);
bool Up(FakeFs fs, string local, string remote, bool overwrite) =>
    RemoteOps.UploadPath(fs, local, remote, overwrite, _ => { }, CancellationToken.None);

try
{
    // descărcare: fișierul sărit e primul, ca să se vadă că restul se copiază și că rezultatul rămâne false
    var fs = new FakeFs { Files = { ["/d/sub/a.txt"] = "new", ["/d/sub/b.txt"] = "b", ["/d/z.txt"] = "z" } };
    Put(P("d", "sub", "a.txt"), "old");
    Check(!Down(fs, "/d", true, P("d"), false), "download: skip in subfolder => incomplete");
    Check(File.ReadAllText(P("d", "sub", "a.txt")) == "old", "download: skipped file untouched");
    Check(File.Exists(P("d", "sub", "b.txt")) && File.Exists(P("d", "z.txt")), "download: other files still copied");
    Check(!Down(fs, "/d/z.txt", false, P("d", "z.txt"), false), "download: skipped file => incomplete");
    Check(Down(fs, "/d", true, P("d"), true), "download: overwrite => complete");
    Check(File.ReadAllText(P("d", "sub", "a.txt")) == "new", "download: overwritten");

    // urcare
    Put(P("u", "sub", "a.txt"), "new"); Put(P("u", "sub", "b.txt"), "b");
    fs = new FakeFs { Files = { ["/u/sub/a.txt"] = "old" } };
    Check(!Up(fs, P("u"), "/u", false), "upload: skip in subfolder => incomplete");
    Check(fs.Files["/u/sub/a.txt"] == "old" && fs.Files["/u/sub/b.txt"] == "b", "upload: skipped untouched, rest copied");
    Check(!Up(fs, P("u", "sub", "a.txt"), "/u/sub/a.txt", false), "upload: skipped file => incomplete");
    Check(Up(fs, P("u"), "/u", true) && fs.Files["/u/sub/a.txt"] == "new", "upload: overwrite => complete");

    // nume nesigure
    foreach (var bad in new[] { @"..\..\evil.exe", @"C:\x", "C:x", "../x", "/x", "a/b", "a.txt:ads", "..", ".", ".. ", "", "a\0b" })
        Check(Refused(() => RemoteOps.LocalPath(root, bad)), $"refused: \"{bad.Replace("\0", "\\0")}\"");
    if (OperatingSystem.IsWindows()) Check(Refused(() => RemoteOps.LocalPath(root, "NUL")), "refused: NUL");
    foreach (var good in new[] { "a.txt", ".bashrc", "a..b", "Acme Inc.", "șțăîâ (1).txt" })
        Check(RemoteOps.LocalPath(root, good) == Path.Combine(root, good), $"accepted: \"{good}\"");

    fs = new FakeFs { Files = { [@"/e/..\..\evil.exe"] = "x" } };
    Check(Refused(() => Down(fs, "/e", true, P("e"), true)) && fs.Downloads == 0, "download: unsafe nested name refused before writing");
}
finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
Console.WriteLine(failed == 0 ? "OK" : $"{failed} FAILED");
return failed == 0 ? 0 : 1;

sealed class FakeFs : IRemoteFs
{
    public SortedDictionary<string, string> Files { get; } = new(StringComparer.Ordinal);
    public int Downloads;
    public string Display => "fake";
    public string HomeDir() => "/";
    public List<RemoteEntry> List(string path) => Files.Keys
        .Where(k => k.StartsWith(path + "/"))
        .Select(k => k[(path.Length + 1)..].Split('/'))
        .Select(p => new RemoteEntry(p[0], p.Length > 1, 0, default)).Distinct().ToList();
    public bool Exists(string path) => Files.Keys.Any(k => k == path || k.StartsWith(path + "/"));
    public void Download(string remote, string local) { Downloads++; File.WriteAllText(local, Files[remote]); }
    public void Upload(string local, string remote) => Files[remote] = File.ReadAllText(local);
    public void MakeDir(string path) { }
    public void DeleteFile(string path) => Files.Remove(path);
    public void DeleteEmptyDir(string path) { }
    public void Rename(string from, string to) => throw new NotSupportedException();
    public void Dispose() { }
}
