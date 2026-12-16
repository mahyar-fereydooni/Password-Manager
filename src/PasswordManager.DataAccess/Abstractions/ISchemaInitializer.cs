namespace PasswordManager.DataAccess.Abstractions;

public interface ISchemaInitializer
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
}
