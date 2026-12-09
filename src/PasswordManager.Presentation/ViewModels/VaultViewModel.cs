using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PasswordManager.Application.Abstractions;
using PasswordManager.Domain.Persistence;

namespace PasswordManager.Presentation.ViewModels;

public sealed partial class VaultViewModel : ObservableObject, IDisposable
{
    private readonly ISessionService session;
    private readonly ICredentialService credentials;
    private readonly ICategoryService categories;
    private readonly OperationRunner runner;
    private readonly IConfirmationService confirmation;
    private readonly IUiDispatcher dispatcher;
    private readonly IClipboardService clipboard;
    private readonly List<CredentialSummary> allCredentials = [];
    private CancellationTokenSource? clipboardClearCts;
    private string? lastCopiedSecret;
    private bool clearing;
    private int generation;
    public VaultViewModel(ISessionService session, ICredentialService credentials, ICategoryService categories,
        OperationRunner runner, IConfirmationService confirmation, IUiDispatcher dispatcher, IClipboardService? clipboard = null)
    {
        this.session = session; this.credentials = credentials; this.categories = categories;
        this.runner = runner; this.confirmation = confirmation; this.dispatcher = dispatcher;
        this.clipboard = clipboard ?? new NullClipboardService();
        session.StateChanged += StateChanged;
    }
    public ObservableCollection<CredentialSummary> Credentials { get; } = [];
    public ObservableCollection<Category> Categories { get; } = [];
    public CredentialEditViewModel Editor { get; } = new();
    [ObservableProperty] private CredentialSummary? selectedCredential;
    [ObservableProperty] private Category? selectedCategory;
    [ObservableProperty] private Category? assignmentCategory;
    [ObservableProperty] private string newCategoryName = "";
    [ObservableProperty] private string searchText = "";
    [ObservableProperty] private string message = "";
    [ObservableProperty] private string detailServiceName = "";
    [ObservableProperty] private string detailUsername = "";
    [ObservableProperty] private string detailAddress = "";
    [ObservableProperty] private string revealedPassword = "";
    [ObservableProperty] private bool hasDetails;
    public bool HasSearchText => !string.IsNullOrEmpty(SearchText);
    public bool HasDetailAddress => !string.IsNullOrWhiteSpace(DetailAddress);
    public bool IsPasswordRevealed => RevealedPassword.Length > 0;
    public string EmptyMessage => Credentials.Count == 0
        ? (HasSearchText ? "No credentials match your search." : "No credentials here. Add a credential or choose another category.")
        : "";

    private void StateChanged(object? sender, VaultState state)
    {
        // Invalidate pending reads immediately, even before their dispatcher continuation runs.
        Interlocked.Increment(ref generation);
        dispatcher.Post(() => { if (state != VaultState.Unlocked) Clear(); });
    }
    private bool CanUse(int version) => session.State == VaultState.Unlocked && version == generation;
    private bool Ready => session.State == VaultState.Unlocked && !runner.IsBusy;
    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasSearchText));
        if (!clearing) ApplyFilter();
    }
    partial void OnDetailAddressChanged(string value) => OnPropertyChanged(nameof(HasDetailAddress));
    partial void OnRevealedPasswordChanged(string value) => OnPropertyChanged(nameof(IsPasswordRevealed));
    partial void OnSelectedCategoryChanged(Category? value)
    {
        if (!clearing) { Editor.Clear(); RefreshCommand.Execute(null); }
    }
    partial void OnSelectedCredentialChanged(CredentialSummary? value)
    {
        ClearDetails(); Editor.Clear();
        if (!clearing && value is not null) ViewCommand.Execute(null);
    }
    public void Clear()
    {
        clearing = true;
        try
        {
            ClearClipboardIfOwned();
            SelectedCredential = null; SelectedCategory = null; AssignmentCategory = null;
            allCredentials.Clear(); Credentials.Clear(); Categories.Clear(); Editor.Clear(); ClearDetails();
            NewCategoryName = SearchText = Message = "";
            OnPropertyChanged(nameof(HasSearchText));
            OnPropertyChanged(nameof(EmptyMessage));
        }
        finally { clearing = false; }
    }
    private void ApplyFilter()
    {
        var previousId = SelectedCredential?.Id;
        var query = SearchText.Trim();
        var filtered = string.IsNullOrEmpty(query)
            ? allCredentials
            : allCredentials.Where(c => c.ServiceName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        clearing = true;
        try
        {
            Credentials.Clear();
            foreach (var item in filtered) Credentials.Add(item);
            if (previousId is { } id)
            {
                var match = Credentials.FirstOrDefault(x => x.Id == id);
                if (match is not null) SelectedCredential = match;
                else { SelectedCredential = null; ClearDetails(); }
            }
            OnPropertyChanged(nameof(EmptyMessage));
        }
        finally { clearing = false; }
    }
    private void ClearDetails() { DetailServiceName = DetailUsername = DetailAddress = RevealedPassword = ""; HasDetails = false; }
    private void Error(Exception ex) { if (session.State == VaultState.Unlocked) Message = ex is ArgumentException || ex.InnerException is PasswordManager.Domain.Encryption.IntegrityException ? ex.Message : "The operation could not be completed. Check your connection or unlock the vault again."; }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (!Ready) return;
        var version = generation; var categoryId = SelectedCategory?.Id;
        IReadOnlyList<CredentialSummary> list = []; IReadOnlyList<Category> categoryList = [];
        ClearDetails(); Editor.Clear();
        await runner.RunAsync(() => { list = credentials.ListCredentials(categoryId); categoryList = categories.ListCategories(); }, () =>
        {
            if (!CanUse(version)) return;
            clearing = true;
            try
            {
                SelectedCredential = null;
                allCredentials.Clear();
                allCredentials.AddRange(list);
                Categories.Clear(); foreach (var item in categoryList) Categories.Add(item);
                SelectedCategory = Categories.FirstOrDefault(x => x.Id == categoryId);
                AssignmentCategory = null;
                ApplyFilter();
            }
            finally { clearing = false; }
        }, Error);
    }
    [RelayCommand]
    private async Task ViewAsync()
    {
        if (!Ready || SelectedCredential is not { } selected) return;
        var version = generation; CredentialView? result = null;
        await runner.RunAsync(() => result = credentials.GetCredential(selected.Id), () =>
        {
            if (!CanUse(version) || SelectedCredential?.Id != selected.Id) return;
            DetailServiceName = result!.ServiceName; DetailUsername = result.Username; DetailAddress = result.ServiceAddress ?? ""; HasDetails = true;
        }, Error);
    }
    [RelayCommand] private void Add() { if (Ready) { ClearDetails(); Editor.Open(); Message = ""; } }
    [RelayCommand] private void CancelEdit() { if (!runner.IsBusy) Editor.Clear(); }
    [RelayCommand]
    private async Task EditAsync()
    {
        if (!Ready || SelectedCredential is not { } selected) return;
        var version = generation; CredentialView? result = null;
        await runner.RunAsync(() => result = credentials.GetCredential(selected.Id), () =>
        {
            if (CanUse(version)) { ClearDetails(); Editor.Open(result); }
        }, Error);
    }
    [RelayCommand]
    private async Task RevealAsync()
    {
        if (!Ready || SelectedCredential is not { } selected) return;
        if (RevealedPassword.Length > 0) { RevealedPassword = ""; return; }
        var version = generation; CredentialView? result = null;
        await runner.RunAsync(() => result = credentials.GetCredential(selected.Id), () =>
        { if (CanUse(version) && SelectedCredential?.Id == selected.Id) RevealedPassword = result!.Password; }, Error);
    }
    [RelayCommand]
    private async Task SaveAsync()
    {
        if (!Ready || !Editor.IsOpen) return;
        var input = Editor.TakeValidatedInput(); if (input is null) return;
        var id = Editor.Id; var saved = false; var version = generation;
        await runner.RunAsync(() => { if (id is { } existing) credentials.UpdateCredential(existing, input); else credentials.AddCredential(input); },
            () => { saved = true; Editor.Clear(); }, ex => { if (CanUse(version)) Editor.Password.Replace(input.Password.ToCharArray()); Error(ex); });
        if (saved && session.State == VaultState.Unlocked) { await RefreshAsync(); Message = "Credential saved."; }
    }
    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (!Ready || SelectedCredential is not { } selected) return;
        if (!confirmation.Confirm("Delete this credential permanently? This cannot be undone.")) return;
        if (!Ready) return;
        var deleted = false;
        await runner.RunAsync(() => credentials.DeleteCredential(selected.Id), () => deleted = true, Error);
        if (deleted && session.State == VaultState.Unlocked) { await RefreshAsync(); Message = "Credential deleted."; }
    }
    [RelayCommand] private void AllCategories() { if (Ready) SelectedCategory = null; }
    [RelayCommand]
    private async Task CreateCategoryAsync()
    {
        if (!Ready) return;
        var name = NewCategoryName; var saved = false;
        await runner.RunAsync(() => categories.CreateCategory(name), () => { saved = true; NewCategoryName = ""; }, Error);
        if (saved) await RefreshAsync();
    }
    [RelayCommand]
    private async Task DeleteCategoryAsync()
    {
        if (!Ready || SelectedCategory is not { } category) return;
        if (!confirmation.Confirm("Delete this category? Its credentials will be kept.")) return;
        if (!Ready) return;
        var deleted = false;
        await runner.RunAsync(() => categories.DeleteCategory(category.Id), () => deleted = true, Error);
        if (deleted) { clearing = true; SelectedCategory = null; clearing = false; await RefreshAsync(); }
    }
    [RelayCommand]
    private async Task AssignCategoryAsync()
    {
        if (!Ready || SelectedCredential is not { } credential || AssignmentCategory is not { } category) return;
        await runner.RunAsync(() => credentials.AssignCategory(credential.Id, category.Id), () => Message = "Category assigned.", Error);
        await RefreshAsync();
    }
    [RelayCommand]
    private async Task ClearCategoriesAsync()
    {
        if (!Ready || SelectedCredential is not { } credential) return;
        await runner.RunAsync(() => credentials.AssignCategory(credential.Id, null), () => Message = "Category assignments removed.", Error);
        await RefreshAsync();
    }
    [RelayCommand]
    private void ClearSearch() => SearchText = "";

    [RelayCommand]
    private void DismissMessage() => Message = "";

    [RelayCommand]
    private void HidePassword()
    {
        if (RevealedPassword.Length > 0) RevealedPassword = "";
    }

    [RelayCommand]
    private void CopyUsername()
    {
        if (!Ready || string.IsNullOrEmpty(DetailUsername)) return;
        CopyToClipboard(DetailUsername, trackForAutoClear: false);
        Message = "Username copied to clipboard.";
    }

    [RelayCommand]
    private void CopyAddress()
    {
        if (!Ready || string.IsNullOrWhiteSpace(DetailAddress)) return;
        CopyToClipboard(DetailAddress, trackForAutoClear: false);
        Message = "Service address copied to clipboard.";
    }

    [RelayCommand]
    private async Task CopyPasswordAsync(CredentialSummary? target = null)
    {
        var item = target ?? SelectedCredential;
        if (!Ready || item is null) return;

        if (SelectedCredential?.Id == item.Id && RevealedPassword.Length > 0)
        {
            CopyToClipboard(RevealedPassword, trackForAutoClear: true);
            Message = $"Password for {item.ServiceName} copied. Clipboard clears in 20s.";
            return;
        }

        var version = generation;
        CredentialView? result = null;
        await runner.RunAsync(() => result = credentials.GetCredential(item.Id), () =>
        {
            if (!CanUse(version) || result is null) return;
            CopyToClipboard(result.Password, trackForAutoClear: true);
            Message = $"Password for {item.ServiceName} copied. Clipboard clears in 20s.";
        }, Error);
    }

    private void CopyToClipboard(string value, bool trackForAutoClear)
    {
        clipboardClearCts?.Cancel();
        clipboardClearCts?.Dispose();
        clipboardClearCts = null;

        clipboard.SetText(value);
        if (!trackForAutoClear)
        {
            lastCopiedSecret = null;
            return;
        }

        lastCopiedSecret = value;
        var cts = new CancellationTokenSource();
        clipboardClearCts = cts;
        _ = ClearClipboardAfterDelayAsync(cts.Token);
    }

    private async Task ClearClipboardAfterDelayAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), token);
            dispatcher.Post(() =>
            {
                if (!token.IsCancellationRequested) ClearClipboardIfOwned();
            });
        }
        catch (OperationCanceledException) { }
    }

    private void ClearClipboardIfOwned()
    {
        clipboardClearCts?.Cancel();
        clipboardClearCts?.Dispose();
        clipboardClearCts = null;
        if (lastCopiedSecret is not null)
        {
            if (clipboard.GetText() == lastCopiedSecret) clipboard.Clear();
            lastCopiedSecret = null;
        }
    }

    public void Dispose() { session.StateChanged -= StateChanged; Clear(); }
}
