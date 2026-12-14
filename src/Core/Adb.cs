using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace DroidLink;

public sealed record Device(string Serial, string State, string Model, string Transport)
{
    public override string ToString() => $"{Model}  ·  {Serial}  ·  {State}";
}
public class LinkException(string message) : Exception(message);
public sealed class DeniedException(string message) : LinkException(message);

public sealed partial class Adb(string? executable = null)
{
    public string Executable { get; } = executable ?? Resolve("adb");
    public static string Resolve(string command)
    {
        var name = OperatingSystem.IsWindows() ? command + ".exe" : command;
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).AsEnumerable();
        if (command == "adb")
        {
            string? sdk = Environment.GetEnvironmentVariable("ANDROID_HOME") ?? Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
            sdk ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk");
            dirs = dirs.Prepend(Path.Combine(sdk, "platform-tools"));
        }
        foreach (var dir in dirs.Where(Path.IsPathFullyQualified))
        {
            var candidate = Path.Combine(dir, name);
            if (File.Exists(candidate))
                return candidate;
        }
        throw new LinkException($"Missing {name}. Install it and select its absolute path.");
    }
    internal static async Task<byte[]> Run(string executable, IEnumerable<string> args, CancellationToken ct,
        int seconds = 15, string? input = null, int cap = 16 * 1024 * 1024)
    {
        ct.ThrowIfCancellationRequested();
        if (!Path.IsPathFullyQualified(executable) || !File.Exists(executable))
            throw new LinkException("Executable missing.");
        var psi = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            RedirectStandardError = true
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        using var process = new Process { StartInfo = psi };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
        var token = deadline.Token;
        process.Start();
        using var stop = token.Register(() => { try { process.Kill(true); } catch (Exception) { } });
        try
        {
            var error = ReadError(process.StandardError, token);
            if (input != null)
                await process.StandardInput.WriteLineAsync(input.AsMemory(), token);
            process.StandardInput.Close();
            var buffer = new byte[32768];
            using var output = new MemoryStream();
            int n;
            while ((n = await process.StandardOutput.BaseStream.ReadAsync(buffer, token)) != 0)
            {
                if (output.Length + n > cap)
                    throw new LinkException("Android output exceeded size limit.");
                output.Write(buffer, 0, n);
            }
            await process.WaitForExitAsync(token);
            var reason = await error;
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
            {
                string detail = reason + " " + Encoding.UTF8.GetString(output.GetBuffer(), 0, (int)Math.Min(output.Length, 4096));
                var code = Regex.Match(detail, @"INSTALL_[A-Z_]+|unauthorized|offline|device not found|Permission denied|more than one device|no devices/emulators found|not allowed", RegexOptions.IgnoreCase).Value;
                throw new LinkException(code.Length > 0 ? code : "Android command failed. Check connection, permissions and device state.");
            }
            return output.ToArray();
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            ct.ThrowIfCancellationRequested();
            throw new LinkException("Android command timed out.");
        }
        finally { if (!process.HasExited) try { process.Kill(true); } catch (InvalidOperationException) { } }
    }
    static async Task<string> ReadError(StreamReader reader, CancellationToken ct)
    {
        var buffer = new char[2048];
        var output = new StringBuilder();
        int read;
        // Continue draining the child while keeping only the part used for diagnostics.
        while ((read = await reader.ReadAsync(buffer.AsMemory(), ct)) != 0)
            if (output.Length < 8192)
                output.Append(buffer, 0, Math.Min(read, 8192 - output.Length));
        return output.ToString();
    }
    internal async Task<string> Host(CancellationToken ct, params string[] args) =>
        Encoding.UTF8.GetString(await Run(Executable, args, ct)).Trim();
    public static IReadOnlyList<Device> ParseDevices(string text)
    {
        var list = new List<Device>();
        foreach (var line in text.Split('\n'))
        {
            var a = Regex.Split(line.Trim(), @"\s+");
            if (a.Length < 2 || a[0] == "List" || !Regex.IsMatch(a[0], @"\A[a-zA-Z0-9._:\[\]%-]{1,192}\z") ||
                a[1] is not ("device" or "offline" or "unauthorized" or "recovery" or "bootloader"))
                continue;
            string Field(string key) => a.FirstOrDefault(x => x.StartsWith(key + ":", StringComparison.Ordinal))?[(key.Length + 1)..] ?? "";
            var transport = a.Count(x => x.StartsWith("transport_id:", StringComparison.Ordinal)) == 1 ? Field("transport_id") : "";
            list.Add(new(a[0], a[1], Field("model").Replace('_', ' ') is { Length: > 0 } m ? m : "Android", transport));
        }
        return list;
    }
    public async Task<IReadOnlyList<Device>> Devices(CancellationToken ct = default) => ParseDevices(await Host(ct, "devices", "-l"));
    public static Device? ReturningDevice(Device previous, IEnumerable<Device> found)
    {
        // A LAN address can be reassigned. Restore only a unique USB serial or emulator in this process.
        if (previous.State != "device" || IsWireless(previous.Serial))
            return null;
        var match = ReadyDevice(previous.Serial, found as IReadOnlyList<Device> ?? found.ToArray());
        return match?.Model == previous.Model ? match : null;
    }
    public static bool PrivateEndpoint(string address)
    {
        if (!IPEndPoint.TryParse(address, out var ep) || ep.AddressFamily != AddressFamily.InterNetwork || ep.ToString() != address || ep.Port < 1024)
            return false;
        var a = ep.Address.GetAddressBytes();
        return a[0] == 10 || a[0] == 192 && a[1] == 168 || a[0] == 172 && a[1] is >= 16 and <= 31;
    }
    public async Task Pair(string address, string pin, CancellationToken ct = default)
    {
        if (!PrivateEndpoint(address) || !Regex.IsMatch(pin, @"\A[0-9]{6}\z"))
            throw new LinkException("Use private IPv4:port and the six-digit pairing code.");
        var msg = Encoding.UTF8.GetString(await Run(Executable, ["pair", address], ct, 25, pin));
        ct.ThrowIfCancellationRequested();
        // ADB writes its PIN prompt to stdout even when the code is supplied on stdin.
        if (!Regex.IsMatch(msg.Trim(), @"\A(?:Enter pairing code:\s*)?Successfully paired to " +
            Regex.Escape(address) + @"(?: \[guid=[a-zA-Z0-9._-]{1,192}\])?\z", RegexOptions.CultureInvariant))
            throw new LinkException("Pairing failed. Check code and pairing port.");
    }
    public async Task Connect(string address, CancellationToken ct = default)
    {
        if (!PrivateEndpoint(address))
            throw new LinkException("Use private IPv4:port.");
        var reply = await Host(ct, "connect", address);
        if (reply != "connected to " + address && reply != "already connected to " + address)
            throw new LinkException("Check the connection port on the Wireless debugging page.");
        await ConfirmWireless(address, ct);
    }
    public async Task<Phone> Select(string serial, CancellationToken ct = default)
    {
        var d = ReadyDevice(serial, await Devices(ct));
        if (d == null)
            throw new LinkException(IsWireless(serial) ? WirelessNotReady :
                "Device missing, unauthorized or offline. Accept USB debugging and reconnect.");
        return new Phone(this, d);
    }
}
