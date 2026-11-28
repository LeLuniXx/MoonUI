using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MoonUI.Core.Interop;
using MoonUI.Services;
using MoonUI.ViewModels;

namespace MoonUI.Views.Windows;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _clockTimer;
    private SpriteWindow? _spriteWindow;
    private SnowOverlayWindow? _snowOverlayWindow;

    private bool _ignoreNextClipboardEvent;
    private Point _dragStartPoint;
    private CancellationTokenSource? _searchCts;

    private SpriteDisplayMode CurrentSpriteMode { get; set; } = SpriteDisplayMode.InIsland;
    private CroppedBitmap[] _cachedIslandFrames = [];
    private int _islandSpriteCurrentFrame;
    private readonly DispatcherTimer _islandSpriteTimer;

    private readonly DispatcherTimer _countdownTimer;

    private const double BaseCollapsedWidth = 235;
    private const double BaseCollapsedHeight = 42;
    private const double BaseExpandedBarWidth = 520;
    private const double BaseExpandedBarOnlyHeight = 58;
    private const double BaseExpandedWithTimerHeight = 124;
    private const double BaseExpandedWithResultsHeight = 260;

    public MainWindowViewModel ViewModel { get; }

    public MainWindow() : this(new MainWindowViewModel())
    {
    }

    public MainWindow(MainWindowViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = ViewModel;

        InitializeComponent();

        UpdateClock();
        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => UpdateClock();
        _clockTimer.Start();

        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _countdownTimer.Tick += CountdownTimer_Tick;

        LoadIslandSpriteFrames();

        _islandSpriteTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _islandSpriteTimer.Tick += IslandSpriteTimer_Tick;

        StashService.StashUpdated += () => Dispatcher.Invoke(RefreshStashList);

        _ = SystemSearchService.InitializeAsync();
    }

    #region Window Lifecycle & Interop

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        SettingsService.Load();
        var saved = SettingsService.Current;

        ApplyDesignTweaks(saved.Opacity, saved.CornerRadius, saved.BgHex, saved.BorderHex, save: false);
        SetSpriteDisplayMode(saved.SpriteMode, save: false);
        ApplyIslandScale(saved.IslandScale, animate: false);
        SetSnowOverlayEnabled(saved.EnableSnowOverlay, save: false);

        CenterIslandAtTop();
        RefreshStashList();

        var windowHandle = new WindowInteropHelper(this).Handle;
        if (windowHandle != IntPtr.Zero)
        {
            NativeMethods.AddClipboardFormatListener(windowHandle);
            HwndSource.FromHwnd(windowHandle)?.AddHook(WndProc);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        var windowHandle = new WindowInteropHelper(this).Handle;
        if (windowHandle != IntPtr.Zero)
        {
            NativeMethods.RemoveClipboardFormatListener(windowHandle);
        }

        SystemSearchService.Dispose();

        _clockTimer.Stop();
        _countdownTimer.Stop();
        _islandSpriteTimer.Stop();
        _spriteWindow?.Close();
        _snowOverlayWindow?.Close();

        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr windowHandle, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WmClipboardUpdate && SettingsService.Current.AutoCaptureClipboard)
        {
            if (_ignoreNextClipboardEvent)
            {
                _ignoreNextClipboardEvent = false;
                return IntPtr.Zero;
            }

            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    foreach (string? file in Clipboard.GetFileDropList())
                    {
                        if (!string.IsNullOrEmpty(file))
                        {
                            StashService.AddFile(file);
                        }
                    }
                }
                else if (Clipboard.ContainsText())
                {
                    StashService.AddText(Clipboard.GetText());
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Clipboard-Fehler: {ex.Message}");
            }
        }

        return IntPtr.Zero;
    }

    #endregion

    #region Clock & Island Sprite

    private void UpdateClock() => ClockTextBlock.Text = DateTime.Now.ToString("HH:mm");

    private void LoadIslandSpriteFrames()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/MoonUI;component/Assets/sprite.png", UriKind.Absolute);
            var sheet = new BitmapImage();
            sheet.BeginInit();
            sheet.UriSource = uri;
            sheet.CacheOption = BitmapCacheOption.OnLoad;
            sheet.EndInit();
            sheet.Freeze();

            int frameSize = sheet.PixelWidth;
            int totalFrames = Math.Max(1, sheet.PixelHeight / frameSize);
            _cachedIslandFrames = new CroppedBitmap[totalFrames];

            for (int i = 0; i < totalFrames; i++)
            {
                var frame = new CroppedBitmap(sheet, new Int32Rect(0, i * frameSize, frameSize, frameSize));
                frame.Freeze();
                _cachedIslandFrames[i] = frame;
            }

            if (_cachedIslandFrames.Length > 0)
            {
                IslandSpriteImage.Source = _cachedIslandFrames[0];
                IslandSpriteImage.Visibility = Visibility.Visible;

                if (_cachedIslandFrames.Length > 1)
                {
                    _islandSpriteTimer.Start();
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Sprite Ladefehler: {ex.Message}");
        }
    }

    private void IslandSpriteTimer_Tick(object? sender, EventArgs e)
    {
        if (_cachedIslandFrames.Length <= 1) return;
        _islandSpriteCurrentFrame = (_islandSpriteCurrentFrame + 1) % _cachedIslandFrames.Length;
        IslandSpriteImage.Source = _cachedIslandFrames[_islandSpriteCurrentFrame];
    }

    public void SetSpriteDisplayMode(SpriteDisplayMode mode, bool save = true)
    {
        CurrentSpriteMode = mode;

        if (save)
        {
            SettingsService.Current.SpriteMode = mode;
            SettingsService.Save();
        }

        switch (mode)
        {
            case SpriteDisplayMode.Disabled:
                _spriteWindow?.SetActiveState(false);
                _islandSpriteTimer.Stop();
                IslandSpriteImage.Visibility = Visibility.Collapsed;
                break;
            case SpriteDisplayMode.FloatingWindow:
                _islandSpriteTimer.Stop();
                IslandSpriteImage.Visibility = Visibility.Collapsed;
                _spriteWindow ??= new SpriteWindow();
                _spriteWindow.SetActiveState(true);
                break;
            case SpriteDisplayMode.InIsland:
                _spriteWindow?.SetActiveState(false);
                IslandSpriteImage.Visibility = Visibility.Visible;
                if (_cachedIslandFrames.Length > 1) _islandSpriteTimer.Start();
                break;
        }

        if (!ViewModel.IsExpanded) AnimateIslandSize(GetCurrentCollapsedWidth(), GetCurrentCollapsedHeight());
    }

    #endregion

    #region Layout, Sizing & Animations

    private void CenterIslandAtTop()
    {
        double screenWidth = SystemParameters.PrimaryScreenWidth;
        Left = (screenWidth - Width) / 2;
        Top = 0;
    }

    private double GetCurrentCollapsedWidth()
    {
        double scale = SettingsService.Current.IslandScale;
        double width = BaseCollapsedWidth * scale;

        if (CurrentSpriteMode == SpriteDisplayMode.InIsland) width += (34 * scale);
        if (ViewModel.IsTimerRunning || (ViewModel.RemainingTime.TotalSeconds < ViewModel.TimerMinutes * 60 && ViewModel.RemainingTime.TotalSeconds > 0))
        {
            width += (70 * scale);
        }
        return width;
    }

    private double GetCurrentCollapsedHeight() => BaseCollapsedHeight * SettingsService.Current.IslandScale;

    public void ApplyIslandScale(double scale, bool animate = true)
    {
        if (IslandBorder != null)
        {
            IslandBorder.LayoutTransform = new ScaleTransform(scale, scale);
        }

        if (ViewModel.IsExpanded)
        {
            double expW = BaseExpandedBarWidth * scale;

            double expH = ViewModel.ActiveDrawer switch
            {
                IslandDrawerMode.Timer => BaseExpandedWithTimerHeight * scale,
                IslandDrawerMode.Results or IslandDrawerMode.Stash => BaseExpandedWithResultsHeight * scale,
                _ => BaseExpandedBarOnlyHeight * scale
            };

            if (animate) AnimateIslandSize(expW, expH);
            else { Width = expW; Height = expH; CenterIslandAtTop(); }
        }
        else
        {
            double colW = GetCurrentCollapsedWidth();
            double colH = GetCurrentCollapsedHeight();
            if (animate) AnimateIslandSize(colW, colH);
            else { Width = colW; Height = colH; CenterIslandAtTop(); }
        }
    }

    private void AnimateIslandSize(double targetWidth, double targetHeight, Action? onCompleted = null)
    {
        BeginAnimation(WidthProperty, null);
        BeginAnimation(HeightProperty, null);
        BeginAnimation(LeftProperty, null);

        var duration = TimeSpan.FromMilliseconds(180);
        var easing = new ExponentialEase { Exponent = 6, EasingMode = EasingMode.EaseOut };

        double currentWidth = double.IsNaN(Width) || Width <= 0 ? targetWidth : Width;
        double currentHeight = double.IsNaN(Height) || Height <= 0 ? targetHeight : Height;

        var widthAnim = new DoubleAnimation(currentWidth, targetWidth, duration) { EasingFunction = easing, FillBehavior = FillBehavior.Stop };
        var heightAnim = new DoubleAnimation(currentHeight, targetHeight, duration) { EasingFunction = easing, FillBehavior = FillBehavior.Stop };

        double screenWidth = SystemParameters.PrimaryScreenWidth;
        double targetLeft = (screenWidth - targetWidth) / 2;
        double currentLeft = double.IsNaN(Left) ? (screenWidth - currentWidth) / 2 : Left;
        var leftAnim = new DoubleAnimation(currentLeft, targetLeft, duration) { EasingFunction = easing, FillBehavior = FillBehavior.Stop };

        heightAnim.Completed += (_, _) =>
        {
            Width = targetWidth;
            Height = targetHeight;
            Left = targetLeft;
            onCompleted?.Invoke();
        };

        BeginAnimation(WidthProperty, widthAnim);
        BeginAnimation(HeightProperty, heightAnim);
        BeginAnimation(LeftProperty, leftAnim);
    }

    private void SetDrawerMode(IslandDrawerMode mode)
    {
        ViewModel.ActiveDrawer = ViewModel.ActiveDrawer == mode ? IslandDrawerMode.None : mode;

        TimerPanel.Visibility = Visibility.Collapsed;
        ResultsListBox.Visibility = Visibility.Collapsed;
        StashPanel.Visibility = Visibility.Collapsed;

        double scale = SettingsService.Current.IslandScale;
        double expW = BaseExpandedBarWidth * scale;

        switch (ViewModel.ActiveDrawer)
        {
            case IslandDrawerMode.Results:
                ResultsListBox.Visibility = Visibility.Visible;
                AnimateIslandSize(expW, BaseExpandedWithResultsHeight * scale);
                break;
            case IslandDrawerMode.Stash:
                StashPanel.Visibility = Visibility.Visible;
                AnimateIslandSize(expW, BaseExpandedWithResultsHeight * scale);
                break;
            case IslandDrawerMode.Timer:
                TimerPanel.Visibility = Visibility.Visible;
                AnimateIslandSize(expW, BaseExpandedWithTimerHeight * scale);
                break;
            default:
                AnimateIslandSize(expW, BaseExpandedBarOnlyHeight * scale, () =>
                {
                    if (ViewModel.ActiveDrawer == IslandDrawerMode.None) ResultsListBox.ItemsSource = null;
                });
                break;
        }
    }

    private void IslandBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is TextBox || e.OriginalSource is ListBox || e.OriginalSource is Button) return;
        if (ViewModel.IsExpanded && ExpandedView.IsMouseOver) return;

        ViewModel.IsExpanded = !ViewModel.IsExpanded;
        double scale = SettingsService.Current.IslandScale;

        if (ViewModel.IsExpanded)
        {
            ViewModel.ActiveDrawer = IslandDrawerMode.None;
            ResultsListBox.Visibility = Visibility.Collapsed;
            TimerPanel.Visibility = Visibility.Collapsed;
            StashPanel.Visibility = Visibility.Collapsed;
            CollapsedView.Visibility = Visibility.Collapsed;
            ExpandedView.Visibility = Visibility.Visible;

            AnimateIslandSize(BaseExpandedBarWidth * scale, BaseExpandedBarOnlyHeight * scale, () => SearchTextBox.Focus());
        }
        else
        {
            CollapseIsland();
        }
    }

    private void CollapseIsland()
    {
        _searchCts?.Cancel();
        ViewModel.IsExpanded = false;
        ViewModel.ActiveDrawer = IslandDrawerMode.None;
        ResultsListBox.Visibility = Visibility.Collapsed;
        TimerPanel.Visibility = Visibility.Collapsed;
        StashPanel.Visibility = Visibility.Collapsed;
        ResultsListBox.ItemsSource = null;
        SearchTextBox.Text = string.Empty;

        ExpandedView.Visibility = Visibility.Collapsed;
        CollapsedView.Visibility = Visibility.Visible;

        AnimateIslandSize(GetCurrentCollapsedWidth(), GetCurrentCollapsedHeight());
    }

    #endregion

    #region Stash & Clipboard Drag/Drop

    private void RefreshStashList()
    {
        StashListBox.ItemsSource = null;
        StashListBox.ItemsSource = StashService.GetRecent(3);
    }

    private void StashIconButton_Click(object sender, RoutedEventArgs e)
    {
        RefreshStashList();
        SetDrawerMode(IslandDrawerMode.Stash);
    }

    private void ClearStashButton_Click(object sender, RoutedEventArgs e) => StashService.ClearAll();

    private void DeleteStashItemButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: StashItem item })
        {
            StashService.RemoveItem(item);
        }
    }

    private void StashListBox_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is Button) return;

        if (StashListBox.SelectedItem is StashItem item)
        {
            if (item.Type == StashItemType.Text)
            {
                _ignoreNextClipboardEvent = true;
                Clipboard.SetText(item.Content);
                CollapseIsland();
            }
            else if (item.Type == StashItemType.File)
            {
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = item.Content, UseShellExecute = true });
                    CollapseIsland();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Datei konnte nicht geöffnet werden: {ex.Message}");
                }
            }
        }
    }

    private void StashListBox_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _dragStartPoint = e.GetPosition(null);
            return;
        }

        Vector diff = _dragStartPoint - e.GetPosition(null);

        if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
        {
            if (StashListBox.SelectedItem is StashItem item)
            {
                var dataObj = new DataObject();
                if (item.Type == StashItemType.File && (File.Exists(item.Content) || Directory.Exists(item.Content)))
                {
                    dataObj.SetFileDropList(new StringCollection { item.Content });
                    DragDrop.DoDragDrop(StashListBox, dataObj, DragDropEffects.Copy);
                }
                else if (item.Type == StashItemType.Text)
                {
                    dataObj.SetData(DataFormats.UnicodeText, item.Content);
                    DragDrop.DoDragDrop(StashListBox, dataObj, DragDropEffects.Copy);
                }
            }
        }
    }

    private void Window_PreviewDragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText))
        {
            e.Effects = DragDropEffects.Copy;

            if (!ViewModel.IsExpanded)
            {
                ViewModel.IsExpanded = true;
                CollapsedView.Visibility = Visibility.Collapsed;
                ExpandedView.Visibility = Visibility.Visible;
            }
            SetDrawerMode(IslandDrawerMode.Stash);
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Window_PreviewDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (string file in files)
            {
                StashService.AddFile(file);
            }
        }
        else if (e.Data.GetDataPresent(DataFormats.UnicodeText) && e.Data.GetData(DataFormats.UnicodeText) is string text)
        {
            StashService.AddText(text);
        }

        SetDrawerMode(IslandDrawerMode.Stash);
        e.Handled = true;
    }

    #endregion

    #region Timer Feature

    private void TimerIconButton_Click(object sender, RoutedEventArgs e) => SetDrawerMode(IslandDrawerMode.Timer);

    private void TimerMinusButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsTimerRunning || ViewModel.TimerMinutes <= 1) return;
        ViewModel.TimerMinutes--;
        UpdateTimerUi();
    }

    private void TimerPlusButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsTimerRunning || ViewModel.TimerMinutes >= 180) return;
        ViewModel.TimerMinutes++;
        UpdateTimerUi();
    }

    private void TimerStartStopButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsTimerRunning)
        {
            ViewModel.IsTimerRunning = false;
            _countdownTimer.Stop();
            TimerStartStopButton.Content = "Weiter";
            TimerStartStopButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF2ECC71"));
        }
        else
        {
            if (ViewModel.RemainingTime.TotalSeconds <= 0)
            {
                ViewModel.SetRemainingTime(TimeSpan.FromMinutes(ViewModel.TimerMinutes));
            }
            ViewModel.IsTimerRunning = true;
            _countdownTimer.Start();
            TimerStartStopButton.Content = "Stop";
            TimerStartStopButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFE74C3C"));
            ViewModel.ShowCollapsedTimer = true;
            CollapsedTimerPanel.Visibility = Visibility.Visible;
            UpdateTimerUi();
        }
    }

    private void TimerResetButton_Click(object sender, RoutedEventArgs e)
    {
        _countdownTimer.Stop();
        ViewModel.ResetTimerState();
        TimerStartStopButton.Content = "Start";
        TimerStartStopButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF3A3F3A"));
        CollapsedTimerPanel.Visibility = Visibility.Collapsed;
        UpdateTimerUi();
    }

    private void CountdownTimer_Tick(object? sender, EventArgs e)
    {
        if (ViewModel.RemainingTime.TotalSeconds > 1)
        {
            ViewModel.SetRemainingTime(ViewModel.RemainingTime.Subtract(TimeSpan.FromSeconds(1)));
            UpdateTimerUi();
        }
        else
        {
            _countdownTimer.Stop();
            ViewModel.IsTimerRunning = false;
            ViewModel.ShowCollapsedTimer = false;
            ViewModel.SetRemainingTime(TimeSpan.Zero);
            UpdateTimerUi();
            TimerStartStopButton.Content = "Start";
            TimerStartStopButton.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF3A3F3A"));
            CollapsedTimerPanel.Visibility = Visibility.Collapsed;

            SystemSounds.Exclamation.Play();
            if (!ViewModel.IsExpanded) AnimateIslandSize(GetCurrentCollapsedWidth(), GetCurrentCollapsedHeight());
        }
    }

    private void UpdateTimerUi()
    {
        string formatted = MainWindowViewModel.FormatTime(ViewModel.RemainingTime);
        ViewModel.TimerDisplay = formatted;
        TimerDisplayText.Text = formatted;
        CollapsedTimerText.Text = formatted;
    }

    #endregion

    #region Search

    private async void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            _searchCts?.Cancel();
            string query = SearchTextBox.Text.Trim();
            ViewModel.SearchText = query;

            if (string.IsNullOrEmpty(query))
            {
                if (ViewModel.ActiveDrawer == IslandDrawerMode.Results) SetDrawerMode(IslandDrawerMode.None);
                return;
            }

            _searchCts = new CancellationTokenSource();
            var token = _searchCts.Token;

            try
            {
                await Task.Delay(60, token);

                var results = await Task.Run(() => SystemSearchService.Query(query, token), token);

                if (token.IsCancellationRequested) return;

                ResultsListBox.ItemsSource = results;
                if (results.Count > 0) ResultsListBox.SelectedIndex = 0;

                if (ViewModel.ActiveDrawer != IslandDrawerMode.Results)
                {
                    SetDrawerMode(IslandDrawerMode.Results);
                }
            }
            catch (TaskCanceledException) { }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Suchfehler: {ex.Message}");
        }
    }

    private void SearchTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                if (ResultsListBox.SelectedItem is SearchResultItem selected) OpenResultItem(selected);
                else if (ResultsListBox.Items.Count > 0 && ResultsListBox.Items[0] is SearchResultItem first) OpenResultItem(first);
                e.Handled = true;
                break;
            case Key.Down when ResultsListBox.Items.Count > 0:
                if (ResultsListBox.SelectedIndex + 1 < ResultsListBox.Items.Count)
                {
                    ResultsListBox.SelectedIndex++;
                    ResultsListBox.ScrollIntoView(ResultsListBox.SelectedItem);
                }
                e.Handled = true;
                break;
            case Key.Up when ResultsListBox.Items.Count > 0:
                if (ResultsListBox.SelectedIndex - 1 >= 0)
                {
                    ResultsListBox.SelectedIndex--;
                    ResultsListBox.ScrollIntoView(ResultsListBox.SelectedItem);
                }
                e.Handled = true;
                break;
            case Key.Escape:
                CollapseIsland();
                e.Handled = true;
                break;
        }
    }

    private void OpenResultItem(SearchResultItem item)
    {
        if (item.Kind == SearchItemKind.Calendar) return;

        try
        {
            if (item.Kind == SearchItemKind.Calculator)
            {
                _ignoreNextClipboardEvent = true;
                Clipboard.SetText(item.Path);
                CollapseIsland();
                return;
            }

            if (item.Kind == SearchItemKind.Url)
            {
                Process.Start(new ProcessStartInfo { FileName = item.Path, UseShellExecute = true });
                CollapseIsland();
                return;
            }

            if (item.Kind == SearchItemKind.System)
            {
                ExecuteSystemCommand(item.Path);
                CollapseIsland();
                return;
            }

            FrecencyService.RecordLaunch(item.Path);
            Process.Start(new ProcessStartInfo { FileName = item.Path, UseShellExecute = true });
            CollapseIsland();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Aktion konnte nicht ausgeführt werden: {ex.Message}");
        }
    }

    private static void ExecuteSystemCommand(string cmd)
    {
        try
        {
            switch (cmd)
            {
                case "cmd:lock":
                    NativeMethods.LockWorkStation();
                    break;
                case "cmd:restart":
                    Process.Start(new ProcessStartInfo { FileName = "shutdown", Arguments = "/r /t 0", CreateNoWindow = true, UseShellExecute = false });
                    break;
                case "cmd:shutdown":
                    Process.Start(new ProcessStartInfo { FileName = "shutdown", Arguments = "/s /t 0", CreateNoWindow = true, UseShellExecute = false });
                    break;
                case "cmd:trash":
                    Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "shell:RecycleBinFolder", UseShellExecute = true });
                    break;
                case "cmd:emptytrash":
                    NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null, 0);
                    break;
                case "cmd:taskmgr":
                    Process.Start(new ProcessStartInfo { FileName = "taskmgr.exe", UseShellExecute = true });
                    break;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Systembefehl-Fehler ({cmd}): {ex.Message}");
        }
    }

    private void ResultsListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ResultsListBox.SelectedItem is SearchResultItem item) OpenResultItem(item);
    }

    #endregion

    #region Snow Overlay & Settings

    public void SetSnowOverlayEnabled(bool enabled, bool save = true)
    {
        if (save)
        {
            SettingsService.Current.EnableSnowOverlay = enabled;
            SettingsService.Save();
        }

        if (enabled)
        {
            _snowOverlayWindow ??= new SnowOverlayWindow();
            _snowOverlayWindow.SetEnabled(true);
        }
        else
        {
            _snowOverlayWindow?.SetEnabled(false);
        }
    }

    public void ApplyDesignTweaks(double opacity, double cornerRadius, string bgHex, string borderHex, bool save = true)
    {
        try
        {
            var bgColor = (Color)ColorConverter.ConvertFromString(bgHex);
            bgColor.A = (byte)(opacity * 255);
            IslandBorder.Background = new SolidColorBrush(bgColor);

            var borderColor = (Color)ColorConverter.ConvertFromString(borderHex);
            IslandBorder.BorderBrush = new SolidColorBrush(borderColor);
            IslandBorder.CornerRadius = new CornerRadius(0, 0, cornerRadius, cornerRadius);

            if (save)
            {
                SettingsService.Current.Opacity = opacity;
                SettingsService.Current.CornerRadius = cornerRadius;
                SettingsService.Current.BgHex = bgHex;
                SettingsService.Current.BorderHex = borderHex;
                SettingsService.Save();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Design-Fehler: {ex.Message}");
        }
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            new SettingsWindow { Owner = this }.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Einstellungen konnten nicht geöffnet werden: {ex.Message}");
        }
    }

    #endregion
}