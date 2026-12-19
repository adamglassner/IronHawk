using System.Reflection;
using System.Windows;
using Microsoft.Win32;
using IronHawk.Services;

namespace IronHawk;

public partial class App : Application
{
    public static AppSettings Settings { get; private set; } = new();

    private static Mutex? _single;
    private static EventWaitHandle? _showSignal;

    public static bool IsDark { get; private set; }

    public static event EventHandler? ThemeChanged;

    /// <summary>"1.0.0", from the &lt;Version&gt; in the .csproj (set by build.ps1 / CI).</summary>
    public static string VersionText { get; } = GetVersion();

    private static string GetVersion()
    {
        var info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrEmpty(info)) return Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
        int plus = info.IndexOf('+');
        return plus > 0 ? info[..plus] : info;
    }

    /// <summary>True for automated runs (--self-test, --screenshots), which use a throwaway folder.</summary>
    public static bool IsAutomated => SelfTest.IsRunning || Screenshots.IsRunning;

    protected override void OnStartup(StartupEventArgs e)
    {
        for (int i = 0; i + 1 < e.Args.Length; i++)
        {
            if (e.Args[i] == "--self-test") SelfTest.OutputFile = e.Args[i + 1];
            if (e.Args[i] == "--screenshots") Screenshots.OutputFolder = e.Args[i + 1];
        }

        if (IsAutomated)
            Store.Folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "IronHawk-test-" + Guid.NewGuid().ToString("N")[..8]);

        // One IronHawk at a time: a second launch brings the running one to the front.
        if (!IsAutomated)
        {
            _single = new Mutex(true, @"Local\IronHawk.SingleInstance", out bool first);
            _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\IronHawk.Show");
            if (!first)
            {
                _showSignal.Set();
                Shutdown();
                return;
            }
            var listener = new Thread(() =>
            {
                while (_showSignal.WaitOne())
                    Current.Dispatcher.BeginInvoke(() => IronHawk.MainWindow.Instance?.BringToFront());
            }) { IsBackground = true, Name = "IronHawk show listener" };
            listener.Start();
        }

        if (SelfTest.IsRunning) SelfTest.StartWatchdog();

        Settings = AppSettings.Load();
        ApplyTheme(Settings.Theme);

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            if (SelfTest.IsRunning)
            {
                SelfTest.RecordUnhandled(args.Exception);
                if (IronHawk.MainWindow.Instance is not { IsLoaded: true }) Current.Shutdown(98);
                return;
            }
            MessageBox.Show("Something went wrong.\n\n" + args.Exception.Message, "IronHawk", MessageBoxButton.OK, MessageBoxImage.Warning);
        };

        SystemEvents.UserPreferenceChanged += (_, args) =>
        {
            if (args.Category == UserPreferenceCategory.General && Settings.Theme == AppTheme.System)
                Current.Dispatcher.Invoke(() => ApplyTheme(AppTheme.System));
        };

        base.OnStartup(e);

        string? loadError = Store.Load();

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        if (loadError != null && !IsAutomated)
            MessageBox.Show(window, loadError, "IronHawk", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SecureClipboard.ClearNow();
        try { _single?.ReleaseMutex(); } catch (ApplicationException) { /* not owned */ }
        base.OnExit(e);
    }

    public static void ApplyTheme(string mode)
    {
        bool dark = mode switch
        {
            AppTheme.Dark => true,
            AppTheme.Light => false,
            _ => SystemTheme.WindowsAppsUseDarkMode(),
        };
        IsDark = dark;
        Current.Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri(dark ? "pack://application:,,,/Themes/Dark.xaml" : "pack://application:,,,/Themes/Light.xaml", UriKind.Absolute),
        };
        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    public static void SetThemePreference(string mode)
    {
        Settings.Theme = mode;
        Settings.Save();
        ApplyTheme(mode);
    }
}
