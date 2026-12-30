using System.Collections.ObjectModel;
using LANReader.MauiWeb.Models;
using LANReader.MauiWeb.Services;
using Microsoft.Maui.Controls;

namespace LANReader.MauiWeb.Pages;

public partial class LibraryPage : ContentPage
{
    private readonly ReaderApiClient _api;
    private readonly ObservableCollection<BookInfo> _books = [];
    private bool _loading;

    public LibraryPage(ReaderApiClient api)
    {
        InitializeComponent();
        _api = api;
        BindableLayout.SetItemsSource(BookListLayout, _books);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadBooksAsync();
    }

    private async Task LoadBooksAsync()
    {
        try
        {
            var books = await _api.GetBooksAsync();
            _books.Clear();
            foreach (var book in books)
            {
                _books.Add(book);
            }
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("加载失败", ex.Message, "确定");
        }
    }

    private async void OnAddBookClicked(object? sender, EventArgs e)
    {
        if (_loading)
        {
            return;
        }

        var filePath = FilePathEntry.Text?.Trim();
        if (string.IsNullOrEmpty(filePath))
        {
            return;
        }

        _loading = true;
        AddBookButton.IsEnabled = false;
        AddBookButton.Text = "添加中...";

        try
        {
            var (ok, errorMessage) = await _api.AddBookAsync(filePath);
            if (!ok)
            {
                await DisplayAlertAsync("添加失败", errorMessage, "确定");
                return;
            }

            FilePathEntry.Text = string.Empty;
            await LoadBooksAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("添加失败", ex.Message, "确定");
        }
        finally
        {
            _loading = false;
            AddBookButton.IsEnabled = true;
            AddBookButton.Text = "添加书籍";
        }
    }

    private async void OnBookTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is BookInfo book)
        {
            await Navigation.PushAsync(new ReaderPage(_api, book.Id, book.Name));
        }
    }
}
