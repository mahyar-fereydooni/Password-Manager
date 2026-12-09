namespace PasswordManager.Application.Abstractions;
public sealed record SetupResult(bool Success, string? Error = null);
public sealed record ChangeResult(bool Success, string? Error = null);
public interface IMasterPasswordService
{
    SetupResult Setup(ReadOnlySpan<char> password, ReadOnlySpan<char> confirm);
    ChangeResult Change(ReadOnlySpan<char> current, ReadOnlySpan<char> newPw, ReadOnlySpan<char> confirm);
}
