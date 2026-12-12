namespace HomeControl.Core;

/// <summary>A problem explained in a sentence the user can read. Never put keys or passwords in one.</summary>
public sealed class LedException(string message) : Exception(message)
{
    /// <summary>The message to show for any error.</summary>
    public static string Friendly(Exception e) => e is System.Security.Cryptography.CryptographicException
        ? "The device's reply couldn't be decrypted (wrong key?)."
        : e.Message;
}
