using PasswordManager.Application;
using PasswordManager.Application.Abstractions;
using PasswordManager.DataAccess.Abstractions;
using PasswordManager.Domain.Persistence;

namespace PasswordManager.Tests;

public class CategoryServiceTests
{
    [Fact]
    public void Validates_names_and_rejects_case_insensitive_duplicates()
    {
        var repo = new Categories();
        var service = new CategoryService(repo, new Work(), new Session());
        var id = service.CreateCategory("Example");
        service.CreateCategory(new string('x', 50));
        Assert.Throws<ArgumentException>(() => service.CreateCategory(""));
        Assert.Throws<ArgumentException>(() => service.CreateCategory(new string('x', 51)));
        Assert.Contains("already exists", Assert.Throws<ArgumentException>(() => service.CreateCategory("eXAMPLE")).Message);
        Assert.Equal(2, service.ListCategories().Count);
        service.DeleteCategory(id);
        Assert.Single(service.ListCategories());
    }

    [Fact]
    public void Locked_session_rejects_all_category_access()
    {
        var session = new Session { State = VaultState.Locked };
        var service = new CategoryService(new Categories(), new Work(), session);
        Assert.Throws<InvalidOperationException>(() => service.CreateCategory("name"));
        Assert.Throws<InvalidOperationException>(() => service.DeleteCategory(Guid.NewGuid()));
        Assert.Throws<InvalidOperationException>(() => service.ListCategories());
    }

    [Fact]
    public void Failed_write_rolls_back_and_surfaces_the_error()
    {
        var work = new Work { FailCommit = true };
        var service = new CategoryService(new Categories(), work, new Session());
        Assert.Throws<InvalidOperationException>(() => service.CreateCategory("name"));
        Assert.True(work.RolledBack);
    }

    private sealed class Categories : ICategoryRepository
    {
        private readonly List<Category> categories = [];
        public Guid Insert(Category category) { var id = Guid.NewGuid(); categories.Add(category with { Id = id }); return id; }
        public bool ExistsByNormalizedName(string normalized) => categories.Any(c => c.Name.ToLowerInvariant() == normalized);
        public void Delete(Guid id) => categories.RemoveAll(c => c.Id == id);
        public IReadOnlyList<Category> List() => categories.ToList();
    }
    private sealed class Work : IUnitOfWork
    {
        public bool FailCommit { get; init; }
        public bool RolledBack { get; private set; }
        public void Begin() { }
        public void Commit() { if (FailCommit) throw new InvalidOperationException(); }
        public void Rollback() => RolledBack = true;
        public void Dispose() { }
    }
    private sealed class Session : ISessionService
    {
        public VaultState State { get; set; } = VaultState.Unlocked;
        public event EventHandler<VaultState>? StateChanged { add { } remove { } }
        public void RefreshConnection() { }
        public UnlockResult Unlock(ReadOnlySpan<char> password) => throw new NotSupportedException();
        public void Lock() => State = VaultState.Locked;
        public void NotifyActivity() { }
        public void CheckIdleTimeout() { }
    }
}
