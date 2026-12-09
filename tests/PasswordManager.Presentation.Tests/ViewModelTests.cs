using PasswordManager.Application.Abstractions;
using PasswordManager.Domain.Persistence;
using PasswordManager.Presentation.ViewModels;

namespace PasswordManager.Presentation.Tests;

public class ViewModelTests
{
    [Fact]
    public async Task Connection_loss_after_successful_reconnect_has_actionable_message()
    {
        using var f = new Fixture();
        f.Session.State = VaultState.Disconnected;
        var master = new FakeMaster();
        using var model = new MainViewModel(f.Session, f.Runner, new(f.Session, master, f.Runner), f.Vm,
            new(f.Session, master, f.Runner), new InlineDispatcher(), () => { f.Session.Set(VaultState.Locked); return Task.CompletedTask; });
        await model.ReconnectCommand.ExecuteAsync(null);
        Assert.Empty(model.ConnectionMessage);
        f.Session.Set(VaultState.Disconnected);
        Assert.Contains("lost", model.ConnectionMessage); Assert.Contains("retry", model.ConnectionMessage);
    }
    [Fact]
    public void Secret_buffer_wipes_replaced_and_cleared_arrays()
    {
        var buffer = new SecretBuffer(); var first = "first secret".ToCharArray(); var second = "second secret".ToCharArray();
        buffer.Replace(first); buffer.Replace(second); Assert.All(first, c => Assert.Equal('\0', c));
        buffer.Clear(); Assert.All(second, c => Assert.Equal('\0', c)); Assert.Equal(0, buffer.Length);
    }
    [Fact]
    public async Task Unlock_and_setup_consume_and_wipe_inputs_even_on_failure()
    {
        var session = new FakeSession { State = VaultState.NeedsSetup }; var master = new FakeMaster();
        var vm = new UnlockViewModel(session, master, new());
        var password = "master password".ToCharArray(); var confirm = password.ToArray();
        vm.Password.Replace(password); vm.Confirmation.Replace(confirm);
        await vm.SubmitCommand.ExecuteAsync(null);
        Assert.Equal("master password", master.Seen); Assert.All(password, c => Assert.Equal('\0', c)); Assert.All(confirm, c => Assert.Equal('\0', c));
        Assert.Equal(0, vm.Password.Length); Assert.NotEmpty(vm.Message);
        session.State = VaultState.Locked; session.Throw = true;
        password = "master password".ToCharArray(); vm.Password.Replace(password);
        await vm.SubmitCommand.ExecuteAsync(null);
        Assert.All(password, c => Assert.Equal('\0', c)); Assert.Contains("connection", vm.Message);
    }
    [Fact]
    public void Lockout_counts_down_and_enables_submission_at_expiry()
    {
        var session = new FakeSession { State = VaultState.LockedOut, LockoutRemaining = TimeSpan.FromSeconds(12.1) };
        var vm = new UnlockViewModel(session, new FakeMaster(), new());
        Assert.Contains("13 seconds", vm.Countdown); Assert.False(vm.SubmitCommand.CanExecute(null));
        session.LockoutRemaining = TimeSpan.Zero; vm.Refresh(); Assert.True(vm.SubmitCommand.CanExecute(null));
    }
    [Fact]
    public async Task List_only_loads_names_and_selection_loads_details_without_revealing_password()
    {
        using var f = new Fixture(); await f.Vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(0, f.Service.Reads); Assert.Single(f.Vm.Credentials);
        f.Vm.SelectedCredential = f.Vm.Credentials[0]; await f.Vm.ViewCommand.ExecutionTask!;
        Assert.Equal("user", f.Vm.DetailUsername); Assert.Empty(f.Vm.RevealedPassword);
        await f.Vm.RevealCommand.ExecuteAsync(null); Assert.Equal("credential secret", f.Vm.RevealedPassword);
        await f.Vm.RevealCommand.ExecuteAsync(null); Assert.Empty(f.Vm.RevealedPassword);
    }
    [Fact]
    public async Task Delete_requires_confirmation_and_refreshes_only_after_success()
    {
        using var f = new Fixture(); await f.Vm.RefreshCommand.ExecuteAsync(null);
        f.Vm.SelectedCredential = f.Vm.Credentials[0]; await f.Vm.ViewCommand.ExecutionTask!;
        await f.Vm.DeleteCommand.ExecuteAsync(null); Assert.Equal(0, f.Service.Deletes);
        f.Confirmation.Answer = true; await f.Vm.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(1, f.Service.Deletes); Assert.Empty(f.Vm.Credentials); Assert.Contains("deleted", f.Vm.Message);
    }
    [Theory]
    [InlineData(VaultState.Locked)] [InlineData(VaultState.Disconnected)] [InlineData(VaultState.LockedOut)]
    public async Task Leaving_unlocked_clears_all_decrypted_presentation_state(VaultState state)
    {
        using var f = new Fixture(); await f.Vm.RefreshCommand.ExecuteAsync(null);
        f.Vm.SelectedCredential = f.Vm.Credentials[0]; await f.Vm.ViewCommand.ExecutionTask!;
        await f.Vm.EditCommand.ExecuteAsync(null); f.Vm.NewCategoryName = "private category";
        f.Session.Set(state);
        Assert.Empty(f.Vm.Credentials); Assert.Empty(f.Vm.Categories); Assert.Empty(f.Vm.Editor.ServiceName);
        Assert.Empty(f.Vm.DetailUsername); Assert.Empty(f.Vm.RevealedPassword); Assert.Equal(0, f.Vm.Editor.Password.Length);
        Assert.Empty(f.Vm.NewCategoryName); Assert.False(f.Vm.Editor.IsOpen);
    }
    [Fact]
    public async Task Read_completing_after_lock_cannot_restore_sensitive_data()
    {
        using var f = new Fixture(); await f.Vm.RefreshCommand.ExecuteAsync(null);
        f.Service.OnRead = () => f.Session.Set(VaultState.Locked);
        f.Vm.SelectedCredential = f.Vm.Credentials[0]; await f.Vm.ViewCommand.ExecutionTask!;
        Assert.False(f.Vm.HasDetails); Assert.Empty(f.Vm.DetailUsername); Assert.Empty(f.Vm.Credentials);
    }
    [Fact]
    public async Task Editor_rejects_invalid_fields_and_preserves_password_after_failed_save()
    {
        using var f = new Fixture(); f.Vm.AddCommand.Execute(null);
        f.Vm.Editor.Password.Replace("secret".ToCharArray());
        await f.Vm.SaveCommand.ExecuteAsync(null);
        Assert.NotEmpty(f.Vm.Editor.ServiceNameError); Assert.NotEmpty(f.Vm.Editor.UsernameError); Assert.Equal(0, f.Service.Writes);
        f.Vm.Editor.ServiceName = "service"; f.Vm.Editor.Username = "user"; f.Service.FailWrite = true;
        await f.Vm.SaveCommand.ExecuteAsync(null); Assert.True(f.Vm.Editor.IsOpen); Assert.Equal(6, f.Vm.Editor.Password.Length);
        f.Service.FailWrite = false; await f.Vm.SaveCommand.ExecuteAsync(null);
        Assert.False(f.Vm.Editor.IsOpen); Assert.Contains("saved", f.Vm.Message);
    }
    [Fact]
    public async Task Filter_and_assignment_use_selected_category()
    {
        using var f = new Fixture(); await f.Vm.RefreshCommand.ExecuteAsync(null);
        var category = f.Vm.Categories[0]; f.Vm.SelectedCategory = category; await f.Vm.RefreshCommand.ExecutionTask!;
        Assert.Equal(category.Id, f.Service.Filter);
        f.Vm.SelectedCredential = f.Vm.Credentials[0]; await f.Vm.ViewCommand.ExecutionTask!;
        f.Vm.AssignmentCategory = f.Vm.Categories[0]; await f.Vm.AssignCategoryCommand.ExecuteAsync(null);
        Assert.Equal(category.Id, f.Service.Assigned);
    }
    [Fact]
    public async Task Password_change_clears_all_buffers_on_error_and_rejects_locked_initiation()
    {
        var session = new FakeSession(); var master = new FakeMaster(); var vm = new ChangeMasterPasswordViewModel(session, master, new());
        var current = "current secret".ToCharArray(); var next = "next password".ToCharArray(); var confirmation = next.ToArray();
        vm.Current.Replace(current); vm.NewPassword.Replace(next); vm.Confirmation.Replace(confirmation);
        await vm.ChangeCommand.ExecuteAsync(null);
        Assert.All(current.Concat(next).Concat(confirmation), c => Assert.Equal('\0', c)); Assert.False(vm.IsChanging); Assert.NotEmpty(vm.Message);
        session.State = VaultState.Locked; await vm.ChangeCommand.ExecuteAsync(null); Assert.Equal(1, master.Changes);
    }
    [Fact]
    public async Task Operation_runner_rejects_overlapping_context_access_and_recovers_after_failure()
    {
        var runner = new OperationRunner(); using var started = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var first = runner.RunAsync(() => { started.Set(); release.Wait(TimeSpan.FromSeconds(5)); throw new Exception(); });
        Assert.True(started.Wait(TimeSpan.FromSeconds(5))); var ran = false;
        await runner.RunAsync(() => ran = true); Assert.False(ran); release.Set(); await first;
        Assert.False(runner.IsBusy); await runner.RunAsync(() => ran = true); Assert.True(ran);
    }
    [Fact]
    public async Task Search_filters_credentials_and_clear_restores_them()
    {
        using var f = new Fixture(); await f.Vm.RefreshCommand.ExecuteAsync(null);
        Assert.Single(f.Vm.Credentials);
        f.Vm.SearchText = "nonexistent";
        Assert.Empty(f.Vm.Credentials); Assert.Contains("match your search", f.Vm.EmptyMessage);
        f.Vm.ClearSearchCommand.Execute(null);
        Assert.Single(f.Vm.Credentials); Assert.Empty(f.Vm.EmptyMessage);
    }
    [Fact]
    public async Task Copy_password_copies_without_revealing_and_clears_on_lock()
    {
        using var f = new Fixture(); await f.Vm.RefreshCommand.ExecuteAsync(null);
        var item = f.Vm.Credentials[0];
        await f.Vm.CopyPasswordCommand.ExecuteAsync(item);
        Assert.Equal("credential secret", f.Clipboard.GetText());
        Assert.Empty(f.Vm.RevealedPassword);
        Assert.Contains("clears in 20s", f.Vm.Message);
        f.Session.Set(VaultState.Locked);
        Assert.Null(f.Clipboard.GetText());
    }
    [Fact]
    public void Generate_password_populates_strong_secret_buffer()
    {
        var editor = new CredentialEditViewModel();
        editor.Open();
        editor.ServiceName = "GitHub";
        editor.Username = "octocat";
        editor.GeneratePasswordCommand.Execute(null);
        Assert.Equal(20, editor.Password.Length);
        var input = editor.TakeValidatedInput();
        Assert.NotNull(input);
        Assert.Equal(20, input.Password.Length);
    }
    internal sealed class Fixture : IDisposable
    {
        public FakeSession Session = new(); public FakeCredentials Service = new(); public FakeConfirmation Confirmation = new();
        public NullClipboardService Clipboard = new();
        public OperationRunner Runner = new(); public VaultViewModel Vm;
        public Fixture() => Vm = new(Session, Service, new FakeCategories(), Runner, Confirmation, new InlineDispatcher(), Clipboard);
        public void Dispose() => Vm.Dispose();
    }
    internal sealed class InlineDispatcher : IUiDispatcher { public void Post(Action action) => action(); }
    internal sealed class FakeConfirmation : IConfirmationService { public bool Answer; public bool Confirm(string message) => Answer; }
    internal sealed class FakeSession : ISessionService
    {
        public VaultState State { get; set; } = VaultState.Unlocked;
        public TimeSpan LockoutRemaining { get; set; }
        public bool Throw;
        public event EventHandler<VaultState>? StateChanged;
        public void Set(VaultState state) { State = state; StateChanged?.Invoke(this, state); }
        public void Lock() => Set(VaultState.Locked);
        public void RefreshConnection() { }
        public UnlockResult Unlock(ReadOnlySpan<char> masterPassword) { if (Throw) throw new Exception(); Set(VaultState.Unlocked); return new(true); }
        public void NotifyActivity() { }
        public void CheckIdleTimeout() { }
    }
    internal sealed class FakeMaster : IMasterPasswordService
    {
        public string Seen = ""; public int Changes;
        public SetupResult Setup(ReadOnlySpan<char> password, ReadOnlySpan<char> confirm) { Seen = new(password); return new(false, "Passwords do not match."); }
        public ChangeResult Change(ReadOnlySpan<char> current, ReadOnlySpan<char> newPw, ReadOnlySpan<char> confirm) { Changes++; return new(false, "Incorrect current password."); }
    }
    internal sealed class FakeCategories : ICategoryService
    {
        private readonly Category category = new(Guid.NewGuid(), "Personal");
        public Guid CreateCategory(string name) => Guid.NewGuid(); public void DeleteCategory(Guid id) { }
        public IReadOnlyList<Category> ListCategories() => [category];
    }
    internal sealed class FakeCredentials : ICredentialService
    {
        private readonly Guid id = Guid.NewGuid();
        public int Reads, Writes, Deletes; public bool FailWrite; public Guid? Filter, Assigned; public Action? OnRead;
        public Guid AddCredential(CredentialInput input) { if (FailWrite) throw new Exception(); Writes++; return id; }
        public CredentialView GetCredential(Guid key) { Reads++; OnRead?.Invoke(); return new(id, "Example service", "user", "credential secret", "https://example.test"); }
        public void UpdateCredential(Guid key, CredentialInput input) { if (FailWrite) throw new Exception(); Writes++; }
        public void DeleteCredential(Guid key) => Deletes++;
        public IReadOnlyList<CredentialSummary> ListCredentials(Guid? categoryId = null) { Filter = categoryId; return Deletes > 0 ? [] : [new(id, "Example service")]; }
        public void AssignCategory(Guid credentialId, Guid? categoryId) => Assigned = categoryId;
    }
}
