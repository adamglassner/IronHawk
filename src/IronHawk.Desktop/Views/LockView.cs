using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IronHawk.Models;
using IronHawk.Services;

namespace IronHawk.Views;

/// <summary>Covers the window while IronHawk is locked with a password.</summary>
public sealed class LockView : Grid
{
    private readonly PasswordBox _password = new() { FontSize = 15, MinHeight = 44, Padding = new Thickness(12, 9, 12, 9) };
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button _unlock;
    private int _failures;
    private DateTime _waitUntil = DateTime.MinValue;

    public LockView()
    {
        SetResourceReference(BackgroundProperty, "Brush.Lock");

        var card = new Border { Width = 420, CornerRadius = new CornerRadius(22), Padding = new Thickness(36, 34, 36, 30), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        card.SetResourceReference(Border.BackgroundProperty, "Brush.LockCard");
        card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 40, ShadowDepth = 10, Direction = 270, Opacity = 0.35 };

        var sp = new StackPanel();
        sp.Children.Add(new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/Assets/ironhawk.png")), Width = 64, Height = 64,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 16),
        }.Also(i => RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality)));
        sp.Children.Add(Ui.Text("IronHawk is locked", size: 24, weight: FontWeights.Bold)
            .Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont"); }));
        sp.Children.Add(Ui.Wrap("Enter your IronHawk password to see your codes.", muted: true)
            .Also(t => { t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 6, 0, 22); }));
        System.Windows.Automation.AutomationProperties.SetName(_password, "IronHawk password");
        _password.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await Unlock(); };
        sp.Children.Add(_password);
        _error.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Danger");
        sp.Children.Add(_error);
        _unlock = Ui.Button(Ic.Unlock, "Unlock", "PrimaryButton", async (_, _) => await Unlock());
        _unlock.HorizontalAlignment = HorizontalAlignment.Stretch;
        _unlock.HorizontalContentAlignment = HorizontalAlignment.Center;
        _unlock.Margin = new Thickness(0, 16, 0, 0);
        _unlock.Padding = new Thickness(14, 11, 14, 11);
        sp.Children.Add(_unlock);
        sp.Children.Add(Ui.Wrap("Forgot it? Nobody can open your accounts without it, not even Bytehawk Studio. Restore a backup on a fresh install instead.", muted: true, size: 12)
            .Also(t => { t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 18, 0, 0); }));
        card.Child = sp;
        Children.Add(card);

        Loaded += (_, _) => Dispatcher.BeginInvoke(() => _password.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    private bool _busy;

    private async Task Unlock()
    {
        if (_busy) return;
        if (DateTime.UtcNow < _waitUntil)
        {
            ShowError($"Wait {Math.Ceiling((_waitUntil - DateTime.UtcNow).TotalSeconds)} seconds before trying again.");
            return;
        }
        string pw = _password.Password;
        if (pw.Length == 0) { ShowError("Type your password."); return; }
        _busy = true;
        _unlock.IsEnabled = false;
        Cursor = Cursors.Wait;
        bool ok = await Task.Run(() => Store.TryUnlock(pw));
        Cursor = null;
        _unlock.IsEnabled = true;
        _busy = false;
        if (ok) return; // MainWindow swaps the lock screen out
        _failures++;
        _password.Clear();
        _password.Focus();
        if (_failures >= 3)
        {
            int wait = Math.Min(60, 5 * (1 << Math.Min(4, _failures - 3)));
            _waitUntil = DateTime.UtcNow.AddSeconds(wait);
            ShowError($"That password isn't right. Wait {wait} seconds before trying again.");
        }
        else ShowError("That password isn't right.");
    }

    private void ShowError(string text)
    {
        _error.Text = text;
        _error.Visibility = Visibility.Visible;
    }
}
