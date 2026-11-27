namespace PasswordManager.Application.Abstractions;
public sealed record SetupResult(bool Success, string? Error = null);
public interface IMasterPasswordService
{
    SetupResult Setup(ReadOnlySpan<char> password, ReadOnlySpan<char> confirm);
}
