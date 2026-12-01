using System.Windows;
using BD_RGR.ViewModels;

namespace BD_RGR;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private async void SignOut_Click(object sender, RoutedEventArgs e) =>
        await ((MainViewModel)DataContext).SignOutAsync();

}
