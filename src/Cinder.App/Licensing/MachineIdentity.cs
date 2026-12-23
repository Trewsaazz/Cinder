using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace Cinder.App.Licensing;

// Identifies this PC to the licensing server: a hash of the Windows MachineGuid, so the server never
// sees the raw value and reinstalling Cinder gives the same id (one trial per PC).
public static class MachineIdentity
{
    public static string Compute()
    {
        // The 64-bit view: a 32-bit process would otherwise be redirected to another key.
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
        var guid = key?.GetValue("MachineGuid") as string;
        if (string.IsNullOrWhiteSpace(guid))
            throw new InvalidOperationException("This PC has no MachineGuid.");
        return Hash(guid);
    }

    internal static string Hash(string machineGuid) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("cinder:" + machineGuid.Trim().ToLowerInvariant())));
}
