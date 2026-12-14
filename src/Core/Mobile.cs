using System.Security.Cryptography;

namespace DroidLink;

public sealed partial class Phone
{
    public async Task<string> RequestMobile(string app, CancellationToken ct)
    {
        if (!ValidApp(app))
            throw new LinkException("Select the target app.");
        await VerifyTransport(ct);
        string nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        string result = await Shell(ct, "am", "start", "-W", "-n", "org.droidlink.mobile/.Control",
            "--es", "challenge", nonce, "--es", "target", app);
        if (result.Contains("Error"))
            throw new LinkException("Install DROIDLINK Mobile first.");
        return nonce;
    }
    public async Task<bool> MobileActive(string nonce, CancellationToken ct)
    {
        await VerifyTransport(ct);
        var result = await Shell(ct, "content", "query", "--uri", "content://org.droidlink.mobile.status/grant");
        return nonce.Length == 32 && result.Trim() == "Row: 0 grant=" + nonce;
    }
}
