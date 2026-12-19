using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using IronHawk.Core;
using IronHawk.Models;
using IronHawk.Services;
using IronHawk.Views;

namespace IronHawk;

public partial class MainWindow : Window
{
    public static MainWindow? Instance { get; private set; }

    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(2.6) };
    private readonly DispatcherTimer _idleTimer = new() { Interval = TimeSpan.FromSeconds(15) };

    /// <summary>What's typed in the sidebar search box.</summary>
    public string Search => SearchBox.Text.Trim();

    public MainWindow()
    {
        InitializeComponent();
        Instance = this;
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); HideToast(); };

        NavList.ItemsSource = ModuleCatalog.Sidebar;
        App.ThemeChanged += OnThemeChanged;
        Store.Changed += OnStoreChanged;
        Store.LockChanged += OnLockChanged;

        if (!App.IsAutomated)
        {
            _idleTimer.Tick += IdleTick;
            _idleTimer.Start();
            Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;
            RestorePlacement();
        }
        SourceInitialized += (_, _) => SystemTheme.ApplyTitleBar(this, App.IsDark);

        Loaded += async (_, _) =>
        {
            if (SelfTest.IsRunning) { Application.Current.Shutdown(await SelfTest.RunAsync(this)); return; }
            if (Screenshots.IsRunning) { Application.Current.Shutdown(await Screenshots.RunAsync(this)); return; }
        };

        UpdateThemeButton();
        GoTo("codes");
        UpdateLock();
    }

    // ----- Navigation -----

    private string? _currentKey;
    private bool _selecting;

    public string? CurrentKey => _currentKey;

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_selecting) return;
        if (sender is FrameworkElement { DataContext: ModuleInfo module } && module.Key != _currentKey)
            Show(module);
    }

    public void GoTo(string key, bool force = false)
    {
        var module = ModuleCatalog.Find(key) ?? ModuleCatalog.Codes;
        _selecting = true;
        try
        {
            if (module == ModuleCatalog.Settings)
                foreach (var m in ModuleCatalog.Sidebar) m.IsSelected = false;
            else
                module.IsSelected = true;
        }
        finally { _selecting = false; }
        if (force || _currentKey != module.Key) Show(module);
    }

    private void Show(ModuleInfo module)
    {
        _currentKey = module.Key;
        FrameworkElement page = module.Key switch
        {
            "backup" => new BackupView(),
            "settings" => new SettingsView(),
            _ => new CodesView(),
        };
        SetPage(page);
        SettingsButton.SetResourceReference(BackgroundProperty, module.Key == "settings" ? "Brush.SidebarSelected" : "Brush.Transparent");
    }

    public object? CurrentPage => PageHost.Content is ScrollViewer { Content: ContentControl { Content: var inner } } ? inner : PageHost.Content;

    private void SetPage(FrameworkElement page)
    {
        var host = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(40, 32, 40, 36),
            Focusable = false,
            Content = new ContentControl { MaxWidth = 1180, Content = page, Focusable = false },
        };
        PageHost.Content = host;
        if (App.IsAutomated) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        host.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        PageShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
    }

    private void OnStoreChanged(object? sender, EventArgs e)
    {
        UpdateStatus();
        if (CurrentPage is CodesView codes) codes.Rebuild();
    }

    private void UpdateStatus()
    {
        int n = Store.Accounts.Count;
        string count = n == 1 ? "1 account" : $"{n} accounts";
        StatusText.Text = Store.HasPassword
            ? $"{count}, encrypted with your IronHawk password. Never sent anywhere."
            : $"{count}, encrypted for your Windows account. Never sent anywhere.";
        LockButton.Visibility = Store.HasPassword ? Visibility.Visible : Visibility.Collapsed;
    }

    // ----- Search -----

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (CurrentPage is CodesView codes) codes.Rebuild();
        else if (SearchBox.Text.Length > 0) GoTo("codes");
    }

    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    public void ClearSearch() => SearchBox.Text = "";

    // ----- Adding -----

    private void Add_Click(object sender, RoutedEventArgs e) => AddAccount();

    /// <summary>Opens Add account, optionally starting with a screen scan.</summary>
    public void AddAccount(bool scanFirst = false)
    {
        if (Store.IsLocked) return;
        var dialog = new AddAccountDialog(scanFirst);
        if (dialog.ShowDialog() == true && dialog.Result is { } account)
        {
            Store.Add(account);
            ClearSearch();
            GoTo("codes", force: true);
            Toaster.Show($"Added {account.Title}. Enter its code on the site to finish turning on two-step sign-in.");
        }
    }

    // ----- Auto-lock -----

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

    private static TimeSpan IdleTime()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
        return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.dwTime));
    }

    private void IdleTick(object? sender, EventArgs e)
    {
        int minutes = App.Settings.AutoLockMinutes;
        if (Store.HasPassword && !Store.IsLocked && minutes > 0 && IdleTime() >= TimeSpan.FromMinutes(minutes))
            Store.Lock();
    }

    private void OnSessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (!App.Settings.LockWithWindows) return;
        if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionLock or Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect or Microsoft.Win32.SessionSwitchReason.RemoteDisconnect)
            Dispatcher.BeginInvoke(new Action(Store.Lock));
    }

    private void OnPowerModeChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Suspend && App.Settings.LockWithWindows)
            Dispatcher.BeginInvoke(new Action(Store.Lock));
    }

    // ----- Lock screen -----

    private void OnLockChanged(object? sender, EventArgs e) => UpdateLock();

    private void UpdateLock()
    {
        if (Store.IsLocked)
        {
            foreach (Window w in OwnedWindows) w.Close();
            LockHost.Content = new LockView();
            LockHost.Visibility = Visibility.Visible;
            if (!App.IsAutomated) LockHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        }
        else if (LockHost.Content != null)
        {
            LockHost.Content = null;
            LockHost.Visibility = Visibility.Collapsed;
            ClearSearch();
            GoTo("codes", force: true);
        }
        UpdateStatus();
    }

    public void SetDimmed(bool on) => DimOverlay.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

    // ----- Sidebar buttons -----

    private void Lock_Click(object sender, RoutedEventArgs e) => Store.Lock();
    private void Settings_Click(object sender, RoutedEventArgs e) => GoTo("settings");
    private void Theme_Click(object sender, RoutedEventArgs e) => App.SetThemePreference(App.IsDark ? AppTheme.Light : AppTheme.Dark);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (!Store.IsLocked && Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.N: AddAccount(); e.Handled = true; break;
                case Key.F: FocusSearch(); e.Handled = true; break;
                case Key.L when Store.HasPassword: Store.Lock(); e.Handled = true; break;
                case Key.OemComma: GoTo("settings"); e.Handled = true; break;
            }
        }
        else if (e.Key == Key.Escape && SearchBox.IsKeyboardFocused && SearchBox.Text.Length > 0)
        {
            ClearSearch();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        UpdateThemeButton();
        SystemTheme.ApplyTitleBar(this, App.IsDark);
    }

    private void UpdateThemeButton()
    {
        ThemeGlyph.Text = App.IsDark ? Ic.Sun : Ic.Moon;
        ThemeLabel.Text = App.IsDark ? "Light mode" : "Dark mode";
        ThemeButton.ToolTip = App.IsDark ? "Switch to light mode" : "Switch to dark mode";
    }

    // ----- Toast -----

    public void ShowToast(string message)
    {
        ToastText.Text = message;
        Toast.Visibility = Visibility.Visible;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        ToastShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void HideToast()
    {
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) => { if (Toast.Opacity == 0) Toast.Visibility = Visibility.Collapsed; };
        Toast.BeginAnimation(OpacityProperty, fade);
    }

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    // ----- Window placement -----

    private void RestorePlacement()
    {
        var s = App.Settings;
        if (s.WindowWidth is double w && s.WindowHeight is double h && s.WindowLeft is double l && s.WindowTop is double t)
        {
            if (l + 100 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth && t >= SystemParameters.VirtualScreenTop - 10 &&
                l + w > SystemParameters.VirtualScreenLeft + 100 && t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = l; Top = t; Width = Math.Max(w, MinWidth); Height = Math.Max(h, MinHeight);
            }
        }
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!App.IsAutomated)
        {
            var s = App.Settings;
            var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            s.WindowLeft = r.Left; s.WindowTop = r.Top; s.WindowWidth = r.Width; s.WindowHeight = r.Height;
            s.WindowMaximized = WindowState == WindowState.Maximized;
            s.Save();
        }
        SecureClipboard.ClearNow();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        App.ThemeChanged -= OnThemeChanged;
        Store.Changed -= OnStoreChanged;
        Store.LockChanged -= OnLockChanged;
        _idleTimer.Stop();
        Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
        Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        base.OnClosed(e);
        Application.Current.Shutdown();
    }
}
