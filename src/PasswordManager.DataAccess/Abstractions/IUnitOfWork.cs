namespace PasswordManager.DataAccess.Abstractions;

public interface IUnitOfWork : IDisposable
{
    void Begin();

    void Commit();

    void Rollback();
}
