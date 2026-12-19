using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace IronHawk.Services;

/// <summary>
/// Copies codes so they stay on this PC: they're kept out of Windows clipboard history and cloud clipboard sync,
/// and cleared after a while (Settings) if nothing else was copied since.
/// </summary>
public static class SecureClipboard
{
    private static readonly DispatcherTimer _timer = new();
    private static string? _copied;

    static SecureClipboard()
    {
        _timer.Tick += (_, _) => { _timer.Stop(); ClearNow(); };
    }

    public static bool Copy(string text)
    {
        var data = new DataObject();
        data.SetText(text);
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(data, true);
                _copied = text;
                _timer.Stop();
                if (App.Settings.ClipboardSeconds > 0)
                {
                    _timer.Interval = TimeSpan.FromSeconds(App.Settings.ClipboardSeconds);
                    _timer.Start();
                }
                return true;
            }
            catch (COMException)
            {
                Thread.Sleep(60); // another app has the clipboard open
            }
        }
        return false;
    }

    /// <summary>Clears the clipboard if it still holds the code IronHawk copied.</summary>
    public static void ClearNow()
    {
        if (_copied == null) return;
        try
        {
            if (Clipboard.ContainsText() && Clipboard.GetText() == _copied) Clipboard.Clear();
        }
        catch (COMException) { }
        catch (ExternalException) { }
        _copied = null;
    }
}
