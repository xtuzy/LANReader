using System.Collections.ObjectModel;
using LANReader.MauiWeb.Models;
using LANReader.MauiWeb.Services;
using Microsoft.Maui.Controls;

namespace LANReader.MauiWeb.Pages;

public partial class ReaderPage : ContentPage
{
    private readonly ReaderApiClient _api;
    private readonly int _bookId;
    private readonly long _cacheKey = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private bool _outlinesLoaded;
    private List<OutlineItem> _outlines = [];

    private readonly ObservableCollection<CommentItem> _comments = [];

    private int _currentPage = 1;
    private int _totalPages;
    private int _editingCommentId;
    private int? _editingCommentPage;

    private bool _initialized;
    private bool _suppressDarkModeEvent;
    private bool _addCommentLoading;
    private bool _loadingMoreTop;
    private bool _loadingMoreBottom;

    public ReaderPage(ReaderApiClient api, int bookId, string bookTitle)
    {
        InitializeComponent();
        _api = api;
        _bookId = bookId;
        Title = string.IsNullOrWhiteSpace(bookTitle) ? $"书籍 #{bookId}" : bookTitle;

        BindableLayout.SetItemsSource(CommentListLayout, _comments);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        await InitializeReaderAsync();
    }

    private async Task InitializeReaderAsync()
    {
        try
        {
            _totalPages = await _api.GetPageCountAsync(_bookId);
            _currentPage = await _api.GetLastPageAsync(_bookId);
            ClampCurrentPage();
            TotalPagesLabel.Text = $"/ {_totalPages}";

            var enabledDark = await _api.GetEnabledDarkAsync(_bookId, _currentPage);
            _suppressDarkModeEvent = true;
            DarkModeSwitch.IsToggled = enabledDark;
            _suppressDarkModeEvent = false;

            UpdatePageView(resetScroll: false);
            await LoadCommentsAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("加载失败", ex.Message, "确定");
        }
    }

    private void ClampCurrentPage()
    {
        if (_currentPage < 1)
        {
            _currentPage = 1;
        }

        if (_totalPages > 0 && _currentPage > _totalPages)
        {
            _currentPage = _totalPages;
        }
    }

    private void UpdatePageView(bool resetScroll)
    {
        PageNumberEntry.Text = _currentPage.ToString();
        var url = _api.GetPageImageUrl(_bookId, _currentPage, _cacheKey);
        PageImage.Source = ImageSource.FromUri(new Uri(url));

        if (resetScroll)
        {
            _ = ReaderScrollView.ScrollToAsync(0, 0, animated: false);
        }
    }

    private void HideAllPanels()
    {
        OutlinePanel.IsVisible = false;
        CommentPanel.IsVisible = false;
        TextPanel.IsVisible = false;
    }

    private async void OnBackClicked(object? sender, EventArgs e)
    {
        await Navigation.PopAsync();
    }

    private void OnPrevPageClicked(object? sender, EventArgs e)
    {
        if (_currentPage > 1)
        {
            _currentPage--;
            UpdatePageView(resetScroll: true);
        }
    }

    private void OnNextPageClicked(object? sender, EventArgs e)
    {
        if (_currentPage < _totalPages)
        {
            _currentPage++;
            UpdatePageView(resetScroll: true);
        }
    }

    private void ApplyEnteredPageNumber()
    {
        if (int.TryParse(PageNumberEntry.Text?.Trim(), out var target))
        {
            _currentPage = target;
            ClampCurrentPage();
            UpdatePageView(resetScroll: true);
        }
        else
        {
            PageNumberEntry.Text = _currentPage.ToString();
        }
    }

    private void OnPageNumberCompleted(object? sender, EventArgs e) => ApplyEnteredPageNumber();

    private void OnPageNumberUnfocused(object? sender, FocusEventArgs e) => ApplyEnteredPageNumber();

    private async void OnDarkModeToggled(object? sender, ToggledEventArgs e)
    {
        if (_suppressDarkModeEvent)
        {
            return;
        }

        try
        {
            var (ok, errorMessage) = await _api.UpdateDarkModeAsync(_bookId, _currentPage, e.Value);
            if (!ok)
            {
                await DisplayAlertAsync("保存失败", errorMessage, "确定");
            }
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("保存失败", ex.Message, "确定");
        }
    }

    private async void OnAddCommentClicked(object? sender, EventArgs e)
    {
        if (_addCommentLoading)
        {
            return;
        }

        var text = CommentEntry.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        _addCommentLoading = true;
        AddCommentButton.IsEnabled = false;
        AddCommentButton.Text = "添加中...";

        try
        {
            var targetPage = _editingCommentPage ?? _currentPage;
            var (ok, errorMessage) = await _api.AddCommentAsync(_bookId, targetPage, _editingCommentId, text);
            if (!ok)
            {
                await DisplayAlertAsync("添加失败", errorMessage, "确定");
                return;
            }

            _editingCommentId = 0;
            _editingCommentPage = null;
            CommentEntry.Text = string.Empty;
            await LoadCommentsAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("添加失败", ex.Message, "确定");
        }
        finally
        {
            _addCommentLoading = false;
            AddCommentButton.IsEnabled = true;
            AddCommentButton.Text = "添加评论";
        }
    }

    private async void OnToggleOutlinePanelClicked(object? sender, EventArgs e)
    {
        var show = !OutlinePanel.IsVisible;
        HideAllPanels();
        OutlinePanel.IsVisible = show;

        if (!show || _outlinesLoaded)
        {
            return;
        }

        try
        {
            _outlines = await _api.GetOutlinesAsync(_bookId);
            OutlineCollectionView.ItemsSource = _outlines;
            _outlinesLoaded = true;
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("目录加载失败", ex.Message, "确定");
        }
    }

    private void OnOutlineItemTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is OutlineItem item && item.Page <= _totalPages)
        {
            _currentPage = item.Page;
            ClampCurrentPage();
            OutlinePanel.IsVisible = false;
            UpdatePageView(resetScroll: true);
        }
    }

    private async void OnToggleCommentPanelClicked(object? sender, EventArgs e)
    {
        var show = !CommentPanel.IsVisible;
        HideAllPanels();
        CommentPanel.IsVisible = show;

        if (!show)
        {
            return;
        }

        await LoadCommentsAsync();
        await RefreshCommentPaginationFlagsAsync();
    }

    private void OnCommentItemTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is CommentItem item)
        {
            _editingCommentId = item.Id;
            _editingCommentPage = item.Page;
            CommentEntry.Text = item.Comment;
            CommentPanel.IsVisible = false;
        }
    }

    private async Task LoadCommentsAsync(int mode = 0, int top = 0, int bottom = 0)
    {
        try
        {
            var items = await _api.GetCommentsAsync(_bookId, _currentPage, mode, top, bottom);
            _comments.Clear();
            foreach (var item in items)
            {
                _comments.Add(item);
            }

            CommentToggleButton.Text = $"评论[{_comments.Count}]";
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("评论加载失败", ex.Message, "确定");
        }
    }

    private async Task RefreshCommentPaginationFlagsAsync()
    {
        var firstPage = _comments.Count > 0 ? _comments[0].Page : _currentPage;
        var lastPage = _comments.Count > 0 ? _comments[^1].Page : _currentPage;

        try
        {
            LoadMoreTopButton.IsVisible = await _api.HasMoreBeforeAsync(_bookId, firstPage);
            LoadMoreBottomButton.IsVisible = await _api.HasMoreAfterAsync(_bookId, lastPage);
        }
        catch
        {
            LoadMoreTopButton.IsVisible = false;
            LoadMoreBottomButton.IsVisible = false;
        }
    }

    private async void OnLoadMoreTopClicked(object? sender, EventArgs e)
    {
        if (_loadingMoreTop)
        {
            return;
        }

        _loadingMoreTop = true;
        try
        {
            await RefreshCommentPaginationFlagsAsync();
            if (!LoadMoreTopButton.IsVisible)
            {
                return;
            }

            var top = _comments.Count > 0 ? _comments[0].Page : 0;
            var bottom = _comments.Count > 0 ? _comments[^1].Page : 0;
            await LoadCommentsAsync(mode: -1, top: top, bottom: bottom);
            await RefreshCommentPaginationFlagsAsync();
        }
        finally
        {
            _loadingMoreTop = false;
        }
    }

    private async void OnLoadMoreBottomClicked(object? sender, EventArgs e)
    {
        if (_loadingMoreBottom)
        {
            return;
        }

        _loadingMoreBottom = true;
        try
        {
            await RefreshCommentPaginationFlagsAsync();
            if (!LoadMoreBottomButton.IsVisible)
            {
                return;
            }

            var top = _comments.Count > 0 ? _comments[0].Page : 0;
            var bottom = _comments.Count > 0 ? _comments[^1].Page : 0;
            await LoadCommentsAsync(mode: 1, top: top, bottom: bottom);
            await RefreshCommentPaginationFlagsAsync();
        }
        finally
        {
            _loadingMoreBottom = false;
        }
    }

    private async void OnToggleTextPanelClicked(object? sender, EventArgs e)
    {
        var show = !TextPanel.IsVisible;
        HideAllPanels();
        TextPanel.IsVisible = show;

        if (!show)
        {
            return;
        }

        try
        {
            PageTextLabel.Text = await _api.GetPageTextAsync(_bookId, _currentPage);
        }
        catch (Exception ex)
        {
            PageTextLabel.Text = $"文本加载失败：{ex.Message}";
        }
    }
}
