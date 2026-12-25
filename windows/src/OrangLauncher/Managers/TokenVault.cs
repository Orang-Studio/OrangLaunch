using System.Security.Cryptography;
using System.Text;
namespace OrangLauncher.Managers
{
    // only the same Windows user can read these back
    public static class TokenVault
    {
        private const string Prefix = "dpapi:";
        public static bool IsProtected(string? value) => string.IsNullOrEmpty(value) || value!.StartsWith(Prefix, StringComparison.Ordinal);
        public static string? Protect(string? token)
        {
            if (IsProtected(token)) return token;
            return Prefix + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(token!), null, DataProtectionScope.CurrentUser));
        }
        public static string? Unprotect(string? stored)
        {
            if (string.IsNullOrEmpty(stored) || !IsProtected(stored)) return stored;
            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored![Prefix.Length..]), null, DataProtectionScope.CurrentUser));
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                return null;
            }
        }
    }
}
