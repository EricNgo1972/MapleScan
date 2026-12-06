using MapleScan.Settings;

namespace MapleScan.UI;

public static class WindowPlacementManager
{
    public static void Attach(Form form, AppSettings settings, string key, Action<AppSettings> save)
    {
        Restore(form, settings, key);

        form.FormClosing += (_, _) =>
        {
            Save(form, settings, key);
            save(settings);
        };
    }

    private static void Restore(Form form, AppSettings settings, string key)
    {
        if (!settings.WindowPlacements.TryGetValue(key, out var placement)) return;
        if (placement.Width <= 0 || placement.Height <= 0) return;

        var bounds = new Rectangle(placement.X, placement.Y, placement.Width, placement.Height);
        if (!IntersectsAnyScreen(bounds)) return;

        form.StartPosition = FormStartPosition.Manual;
        form.Location = bounds.Location;
        form.Size = bounds.Size;

        if (placement.Maximized)
            form.WindowState = FormWindowState.Maximized;
    }

    private static void Save(Form form, AppSettings settings, string key)
    {
        var bounds = form.WindowState == FormWindowState.Normal
            ? form.Bounds
            : form.RestoreBounds;

        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        settings.WindowPlacements[key] = new WindowPlacement
        {
            X = bounds.X,
            Y = bounds.Y,
            Width = bounds.Width,
            Height = bounds.Height,
            Maximized = form.WindowState == FormWindowState.Maximized,
        };
    }

    private static bool IntersectsAnyScreen(Rectangle bounds) =>
        Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(bounds));
}
