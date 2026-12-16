namespace PasswordManager.Domain.Encryption;

public sealed class IntegrityException : Exception
{
    private const string DefaultMessage =
        "Authenticated decryption failed its integrity check; the data could not be decrypted.";

    public IntegrityException()
        : base(DefaultMessage)
    {
    }

    public IntegrityException(string message)
        : base(message)
    {
    }

    public IntegrityException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
