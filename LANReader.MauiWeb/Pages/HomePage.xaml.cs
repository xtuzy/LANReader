using LANReader.MauiWeb.Services;
using Microsoft.Maui.Controls;

namespace LANReader.MauiWeb.Pages;

public partial class HomePage : ContentPage
{
    private readonly ReaderApiClient _api;
    private bool _loaded;

    public HomePage(ReaderApiClient api)
    {
        InitializeComponent();
        _api = api;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        await LoadServerIpAsync();
    }

    private async Task LoadServerIpAsync()
    {
        try
        {
            var ip = await _api.GetServerIpAsync();
            ServerAddressLabel.Text = $"局域网访问地址: http://{ip}:5000";
        }
        catch (Exception ex)
        {
            ServerAddressLabel.Text = $"局域网访问地址获取失败：{ex.Message}";
        }
    }

    private async void OnEnterLibraryClicked(object? sender, EventArgs e)
    {
        await Navigation.PushAsync(new LibraryPage(_api));
    }
}
