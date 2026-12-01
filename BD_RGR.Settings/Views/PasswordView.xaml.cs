using System.Windows;
using System.Windows.Controls;

namespace BD_RGR.Views;

public partial class PasswordView : UserControl
{
    private readonly Func<string, string, string, Task> _changePassword;

    public PasswordView(Func<string, string, string, Task> changePassword)
    {
        _changePassword = changePassword;
        InitializeComponent();
    }

    private async void ChangePassword_Click(object sender, RoutedEventArgs e) =>
        await _changePassword(CurrentPasswordInput.Password, NewPasswordInput.Password, RepeatNewPasswordInput.Password);

    private void PasswordForm_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false)
        {
            CurrentPasswordInput?.Clear();
            NewPasswordInput?.Clear();
            RepeatNewPasswordInput?.Clear();
        }
    }
}
