using LANReader.MauiWeb.Pages;
using LANReader.MauiWeb.Services;
using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace LANReader.MauiWeb;

public partial class App : Application
{
    private readonly ReaderApiClient _api;

    public App(ReaderApiClient api)
    {
        InitializeComponent();
        _api = api;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var navigationPage = new NavigationPage(new HomePage(_api))
        {
            BarBackgroundColor = Color.FromArgb("#F8FAFC"),
            BarTextColor = Color.FromArgb("#0F172A")
        };
        navigationPage.SetAppThemeColor(NavigationPage.BarBackgroundColorProperty, Color.FromArgb("#F8FAFC"), Color.FromArgb("#1F2937"));
        navigationPage.SetAppThemeColor(NavigationPage.BarTextColorProperty, Color.FromArgb("#0F172A"), Color.FromArgb("#F8FAFC"));
        
        return new Window(navigationPage)
        {
            Title = "LAN Reader"
        };
    }
}
