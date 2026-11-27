namespace PasswordManager.Application.Abstractions;

public sealed record CredentialInput(string ServiceName, string Username, string Password, string? ServiceAddress = null);
public sealed record CredentialView(Guid Id, string ServiceName, string Username, string Password, string? ServiceAddress);
public sealed record CredentialSummary(Guid Id, string ServiceName);

public interface ICredentialService
{
    Guid AddCredential(CredentialInput input);
    CredentialView GetCredential(Guid id);
    void UpdateCredential(Guid id, CredentialInput input);
    void DeleteCredential(Guid id);
    IReadOnlyList<CredentialSummary> ListCredentials(Guid? categoryId = null);
    // Adds an association; null removes all category associations for the credential.
    void AssignCategory(Guid credentialId, Guid? categoryId);
}
