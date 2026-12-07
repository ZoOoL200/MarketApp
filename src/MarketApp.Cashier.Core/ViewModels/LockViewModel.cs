using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MarketApp.Cashier.Core.ViewModels;

/// <summary>
/// Sign-in and the manual lock ("قفل الجهاز"; no automatic lock, Ahmed 2026-12-06). People who used this register
/// are listed to pick from. The design's 4-digit PIN needs server support that does not exist yet, so the
/// account password is asked for instead.
/// </summary>
public sealed partial class LockViewModel(ShellViewModel shell) : ObservableObject
{
    private string AccountsFile => Path.Combine(shell.Context.DataFolder, "accounts.json");
    public ObservableCollection<KnownAccount> Accounts { get; } = [];
    public string BranchLine => shell.Context.Branch is { } b ? $"{b.Name} · {shell.Context.RegisterName}" : shell.Context.RegisterName;
    public string ServerAddress => shell.Context.Api.Address.AbsoluteUri;

    private KnownAccount? selected;
    public KnownAccount? Selected
    {
        get => selected;
        set
        {
            if (!SetProperty(ref selected, value)) return;
            foreach (var a in Accounts) a.IsSelected = a == value;
            if (value is not null) UserName = value.UserName;
            OnPropertyChanged(nameof(IsOtherAccount));
        }
    }
    public bool IsOtherAccount => Selected is null;

    private string userName = "";
    public string UserName { get => userName; set { if (SetProperty(ref userName, value)) OnPropertyChanged(nameof(CanSignIn)); } }
    private string password = "";
    public string Password { get => password; set { if (SetProperty(ref password, value)) OnPropertyChanged(nameof(CanSignIn)); } }
    private bool busy;
    public bool IsBusy { get => busy; private set { SetProperty(ref busy, value); OnPropertyChanged(nameof(CanSignIn)); } }
    private string? error;
    public string? Error { get => error; private set => SetProperty(ref error, value); }
    public bool CanSignIn => !IsBusy && UserName.Trim().Length > 0 && Password.Length > 0;

    public void Prepare()
    {
        Accounts.ReplaceWith(LoadAccounts());
        Selected = Accounts.FirstOrDefault(a => a.UserName == shell.Context.User?.Name) ?? Accounts.FirstOrDefault();
        Password = ""; Error = null;
        OnPropertyChanged(nameof(BranchLine));
    }

    [RelayCommand]
    private void Choose(KnownAccount? account) { Selected = account; Password = ""; Error = null; }

    [RelayCommand]
    private void OtherAccount() { Selected = null; UserName = ""; Password = ""; }

    [RelayCommand]
    public async Task SignInAsync()
    {
        if (!CanSignIn) return;
        IsBusy = true; Error = null;
        try
        {
            await shell.Context.SignInAsync(UserName.Trim(), Password);
            Remember(UserName.Trim());
            Password = "";
            await shell.OnSignedInAsync();
        }
        catch (HttpRequestException e) when (e.StatusCode is null)
        { Error = "تعذر الوصول إلى الخادم. تحقق من الإنترنت وعنوان الخادم."; }
        catch (HttpRequestException e) { Error = e.Message; }
        catch (InvalidOperationException e) { Error = e.Message; }
        catch (TaskCanceledException) { Error = "انتهت مهلة الاتصال بالخادم."; }
        finally { IsBusy = false; }
    }

    private List<KnownAccount> LoadAccounts()
    {
        try { return JsonSerializer.Deserialize<List<KnownAccount>>(File.ReadAllBytes(AccountsFile)) ?? []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    private void Remember(string login)
    {
        var user = shell.Context.User!;
        var list = LoadAccounts().Where(a => !string.Equals(a.UserName, login, StringComparison.OrdinalIgnoreCase)).ToList();
        list.Insert(0, new KnownAccount { UserName = login, Name = user.Name, Role = user.RoleLabel });
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AccountsFile)!);
            File.WriteAllBytes(AccountsFile, JsonSerializer.SerializeToUtf8Bytes(list.Take(8).ToList()));
        }
        catch (IOException) { }
    }
}

public sealed class KnownAccount : ObservableObject
{
    public string UserName { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public string Initial => string.IsNullOrEmpty(Name) ? "؟" : Name[..1];
    private bool selected;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsSelected { get => selected; set => SetProperty(ref selected, value); }
}
