using System.Globalization;

namespace DroidLink;

public sealed partial class Adb
{
    const string WirelessNotReady = "Wi-Fi device not ready. Check the current address and port, then reconnect and select it again.";

    public static bool IsWireless(string serial) =>
        serial.Contains(':') || serial.Contains("._adb-tls-connect._tcp", StringComparison.OrdinalIgnoreCase) ||
        serial.Contains("._adb-tls-pairing._tcp", StringComparison.OrdinalIgnoreCase) ||
        serial.Contains("._adb._tcp", StringComparison.OrdinalIgnoreCase);

    // A row must identify exactly one usable transport. Never choose by model, IP alone or discovery name.
    public static Device? ReadyDevice(string serial, IReadOnlyList<Device> found)
    {
        var rows = found.Where(d => d.Serial == serial).Take(2).ToArray();
        if (rows is not [{ State: "device" } match] ||
            !long.TryParse(match.Transport, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
            id <= 0 || match.Transport != id.ToString(CultureInfo.InvariantCulture) ||
            found.Count(d => d.Transport == match.Transport) != 1)
            return null;
        return match;
    }

    async Task ConfirmWireless(string address, CancellationToken ct)
    {
        // A positive host reply may precede the transport becoming ready. Observe only;
        // never replay pair/connect, select a device or create a session here.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (attempt > 0) await Task.Delay(350, limit.Token);
                var found = await Devices(limit.Token);
                limit.Token.ThrowIfCancellationRequested();
                if (ReadyDevice(address, found) != null)
                    return;
                var rows = found.Where(d => d.Serial == address).Take(2).ToArray();
                if (rows is [{ State: "unauthorized" }])
                    throw new LinkException("Wi-Fi authorization required. Verify the computer on Android before reconnecting.");
                if (rows is not ([] or [{ State: "offline" }]))
                    break;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && limit.IsCancellationRequested) { }
        ct.ThrowIfCancellationRequested();
        throw new LinkException(WirelessNotReady);
    }
}
