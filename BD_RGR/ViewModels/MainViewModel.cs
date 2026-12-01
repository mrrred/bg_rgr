using System.Windows;
using System.Windows.Markup;
using BD_RGR.Models;
using BD_RGR.Services;

namespace BD_RGR.ViewModels;

public sealed class MainViewModel : ViewModel, IDisposable
{
    private readonly AuthApiClient _accounts;
    private readonly Action<string, AuthNotice?> _returnToSignIn;
    private readonly WorkspaceModules _modules;
    private WorkspacePage? _page;
    private MenuEntry? _activeEntry;
    private bool _isAccountBusy;
    private bool _navigating;
    private AuthNotice? _accountNotice;

    public MainViewModel(Session session, AuthApiClient accounts, ProfileSettings preferences, WorkspaceItem[] menu,
        Action<string, AuthNotice?> returnToSignIn)
    {
        Session = session;
        _accounts = accounts;
        _returnToSignIn = returnToSignIn;
        _modules = new(new(accounts, session, preferences, EndSession, UpdatePageState, ChangePasswordAsync));
        BackToMenu = new Command(() => _activeEntry?.Parent?.Activate.Execute(null));
        Menu = MenuEntry.Create(menu, Activate);
        Translation.Current.LanguageChanged += OnLanguageChanged;
    }

    public Session Session { get; }
    public Command BackToMenu { get; }
    public IReadOnlyList<MenuEntry> Menu { get; }
    public string TitleKey => _page?.TitleKey?.Invoke() ?? _activeEntry?.TitleKey ?? "AppName";
    public IReadOnlyList<MenuEntry> PageChoices => _activeEntry?.Children ?? [];
    public FrameworkElement? WorkspaceContent => _page?.View;
    public bool HasWorkspaceContent => _page is not null;
    public bool HasPageChoices => PageChoices.Count > 0;
    public bool ShowsPasswordChange => _activeEntry?.Item.Handler == "ChangePassword";
    public bool HasParentPage => _activeEntry?.Parent is { IsSidebarGroup: false };
    public bool CanNavigate => !_isAccountBusy && !_navigating && (_page?.CanLeave?.Invoke() ?? true);
    public XmlLanguage UiLanguage => XmlLanguage.GetLanguage(Translation.Current.Culture.Name);
    public bool CanUseAccountActions => CanNavigate;
    public bool HasAccountNotice => AccountNotice is not null;
    public bool HasSidebarNotice => HasAccountNotice && !ShowsPasswordChange;

    public AuthNotice? AccountNotice
    {
        get => _accountNotice;
        private set
        {
            if (Set(ref _accountNotice, value))
            {
                Notify(nameof(HasAccountNotice));
                Notify(nameof(HasSidebarNotice));
            }
        }
    }

    internal Task OpenFirstAsync()
    {
        var first = Menu.SelectMany(root => root.Descendants()).FirstOrDefault(entry => entry.Item.Kind == "resource")
            ?? Menu.FirstOrDefault();
        if (first is not null)
            return ActivateAsync(first);
        AccountNotice = new("OperationDenied");
        return Task.CompletedTask;
    }

    public Task SignOutAsync() => RunAccountActionAsync(() => _accounts.SignOutAsync(Session), null);

    public Task ChangePasswordAsync(string currentPassword, string newPassword, string repeatedPassword)
    {
        if (!ShowsPasswordChange || _isAccountBusy)
            return Task.CompletedTask;

        if (string.IsNullOrWhiteSpace(currentPassword))
            AccountNotice = new("InvalidCurrentPassword");
        else if (string.IsNullOrWhiteSpace(newPassword))
            AccountNotice = new("RequiredNewPassword");
        else if (newPassword != repeatedPassword)
            AccountNotice = new("PasswordMismatch");
        else
            return RunAccountActionAsync(
                () => _accounts.ChangePasswordAsync(Session, currentPassword, newPassword, repeatedPassword),
                new AuthNotice("PasswordChanged"));

        return Task.CompletedTask;
    }

    private async Task RunAccountActionAsync(Func<Task> action, AuthNotice? success)
    {
        if (!CanNavigate)
            return;

        _isAccountBusy = true;
        UpdatePageState();
        AccountNotice = new("AuthWorking");
        try
        {
            await action();
            _returnToSignIn(Session.Username, success);
        }
        catch (AuthApiException error)
        {
            if (error.Notice.Key == "SessionExpired")
                EndSession(error.Notice);
            else
                AccountNotice = error.Notice;
        }
        finally
        {
            _isAccountBusy = false;
            UpdatePageState();
        }
    }

    private async void Activate(MenuEntry item) => await ActivateAsync(item);

    private async Task ActivateAsync(MenuEntry entry)
    {
        if (!CanNavigate || entry == _activeEntry)
            return;

        WorkspacePage? page;
        try
        {
            page = entry.IsGroup ? null : _modules.Open(entry.Item);
        }
        catch (AuthApiException error)
        {
            AccountNotice = error.Notice;
            return;
        }

        _navigating = true;
        _page?.Leave?.Invoke();
        SetActivePath(_activeEntry, false);
        _activeEntry = entry;
        _page = page;
        SetActivePath(entry, true);
        AccountNotice = null;
        Notify(nameof(WorkspaceContent));
        Notify(nameof(PageChoices));
        Notify(nameof(HasWorkspaceContent));
        Notify(nameof(HasPageChoices));
        Notify(nameof(HasParentPage));
        Notify(nameof(ShowsPasswordChange));
        UpdatePageState();
        try
        {
            if (page?.Enter is { } enter)
                await enter();
        }
        finally
        {
            _navigating = false;
            UpdatePageState();
        }
    }

    private static void SetActivePath(MenuEntry? entry, bool active)
    {
        for (; entry is not null; entry = entry.Parent)
            entry.IsActive = active;
    }

    private void EndSession(AuthNotice notice) => _returnToSignIn(Session.Username, notice);

    private void UpdatePageState()
    {
        Notify(nameof(TitleKey));
        Notify(nameof(CanNavigate));
        Notify(nameof(CanUseAccountActions));
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => Notify(nameof(UiLanguage));

    public void Dispose()
    {
        Translation.Current.LanguageChanged -= OnLanguageChanged;
        _page?.Leave?.Invoke();
        _modules.Dispose();
    }
}
