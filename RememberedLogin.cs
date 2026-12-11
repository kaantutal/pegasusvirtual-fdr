using System.Security.Cryptography;
using System.Text.Json;

namespace PegasusFDR;

internal sealed record SavedLogin(string Identity, string Password);

internal static class RememberedLogin
{
    private static readonly string PathName = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PegasusFDR", "remember-login.bin");

    internal static SavedLogin? Load()
    {
        byte[]? plaintext = null;
        try
        {
            if (!File.Exists(PathName) || new FileInfo(PathName).Length > 65536) return null;
            plaintext = ProtectedData.Unprotect(File.ReadAllBytes(PathName), null, DataProtectionScope.CurrentUser);
            var saved = JsonSerializer.Deserialize<SavedLogin>(plaintext);
            return saved is not null && !string.IsNullOrWhiteSpace(saved.Identity)
                && saved.Identity.Length <= 190 && !string.IsNullOrEmpty(saved.Password)
                && saved.Password.Length <= 256 ? saved : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.Security.SecurityException)
        { return null; }
        finally { if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext); }
    }

    internal static bool Save(string identity, string password)
    {
        byte[]? plaintext = null;
        string? temporary = null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
            plaintext = JsonSerializer.SerializeToUtf8Bytes(new SavedLogin(identity, password));
            var encrypted = ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser);
            temporary = PathName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllBytes(temporary, encrypted);
            File.Move(temporary, PathName, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or System.Security.SecurityException)
        { return false; }
        finally
        {
            if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext);
            if (temporary is not null) { try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }

    internal static bool Forget()
    {
        try { File.Delete(PathName); return true; }
        catch (DirectoryNotFoundException) { return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }
}
