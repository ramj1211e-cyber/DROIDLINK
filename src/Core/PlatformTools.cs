using System.IO.Compression;
using System.Security.Cryptography;

namespace DroidLink;

/// <summary>Import a user-supplied, reviewed Windows SDK archive. Never download or execute an unknown ZIP.</summary>
public static class PlatformTools
{
    public const string Revision = "37.0.3";
    public const string WindowsHash = "89D108360A3BF2924D3BEA837239EDACCC22FD6FF5BEFD3787C4348A9FE4F09D";
    public static async Task<string> Import(string path, string directory, CancellationToken ct = default)
    {
        await using var archive = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        if (archive.Length > 64 * 1024 * 1024 || Convert.ToHexString(await SHA256.HashDataAsync(archive, ct)) != WindowsHash)
            throw new DeniedException("Unrecognized Platform Tools ZIP.");
        archive.Position = 0;
        var target = Path.Combine(directory, "android-" + Revision + "-" + Guid.NewGuid().ToString("N"));
        ct.ThrowIfCancellationRequested();
        await Task.Run(() => ZipFile.ExtractToDirectory(archive, target, false), ct);
        var adb = Path.Combine(target, "platform-tools", "adb.exe");
        if (!File.Exists(adb)) throw new LinkException("Missing adb.exe in Platform Tools.");
        ct.ThrowIfCancellationRequested();
        return adb;
    }
}
