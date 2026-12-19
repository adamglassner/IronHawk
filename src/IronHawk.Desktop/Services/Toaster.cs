namespace IronHawk.Services;

/// <summary>The little message at the bottom right.</summary>
public static class Toaster
{
    public static void Show(string message) => MainWindow.Instance?.ShowToast(message);
}
