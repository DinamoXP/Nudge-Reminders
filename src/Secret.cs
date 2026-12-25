using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Reminders
{
    /// <summary>
    /// Encrypts saved passwords and tokens with Windows DPAPI (CryptProtectData), so
    /// data.json never holds them as plain text. Only the same Windows user on the same
    /// PC can decrypt them; on another PC they have to be entered again.
    /// </summary>
    public static class Secret
    {
        private const string Prefix = "dpapi:";
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("NudgeReminders.Channels");

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            try { return Prefix + Convert.ToBase64String(Crypt(Encoding.UTF8.GetBytes(plain), protect: true)); }
            catch (Exception ex) { Logger.Write("Could not encrypt a setting: " + ex.Message); return ""; }
        }

        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored) || !stored.StartsWith(Prefix, StringComparison.Ordinal)) return "";
            try { return Encoding.UTF8.GetString(Crypt(Convert.FromBase64String(stored[Prefix.Length..]), protect: false)); }
            catch (Exception ex) { Logger.Write("Could not decrypt a setting (enter it again): " + ex.Message); return ""; }
        }

        private static byte[] Crypt(byte[] data, bool protect)
        {
            var input = new DATA_BLOB();
            var entropy = new DATA_BLOB();
            var output = new DATA_BLOB();
            try
            {
                input = Blob(data);
                entropy = Blob(Entropy);
                bool ok = protect
                    ? CryptProtectData(ref input, null, ref entropy, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out output);
                if (!ok) throw new InvalidOperationException($"DPAPI error {Marshal.GetLastWin32Error()}");
                var result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, output.cbData);
                return result;
            }
            finally
            {
                if (input.pbData != IntPtr.Zero) Marshal.FreeHGlobal(input.pbData);
                if (entropy.pbData != IntPtr.Zero) Marshal.FreeHGlobal(entropy.pbData);
                if (output.pbData != IntPtr.Zero) LocalFree(output.pbData);
            }
        }

        private static DATA_BLOB Blob(byte[] bytes)
        {
            var b = new DATA_BLOB { cbData = bytes.Length, pbData = Marshal.AllocHGlobal(Math.Max(1, bytes.Length)) };
            Marshal.Copy(bytes, 0, b.pbData, bytes.Length);
            return b;
        }

        private const int CRYPTPROTECT_UI_FORBIDDEN = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct DATA_BLOB
        {
            public int cbData;
            public IntPtr pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref DATA_BLOB pDataIn, string? szDataDescr, ref DATA_BLOB pOptionalEntropy,
            IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

        [DllImport("crypt32.dll", SetLastError = true)]
        private static extern bool CryptUnprotectData(ref DATA_BLOB pDataIn, IntPtr ppszDataDescr, ref DATA_BLOB pOptionalEntropy,
            IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);
    }
}
