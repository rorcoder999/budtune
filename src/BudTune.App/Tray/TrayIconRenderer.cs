using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using BudTune.Protocol.State;

namespace BudTune.App.Tray;

/// <summary>
/// The tray icon: BudTune's icon with a battery bar along the bottom showing the lower bud. Green above 30 %,
/// amber down to 16 %, red at 15 % and below, grey when the buds are not connected.
/// </summary>
public static class TrayIconRenderer
{
    private const int Size = 32;
    private static Bitmap? _base;

    /// <summary>The level the bar shows: the lower of the two buds, or null when neither is known.</summary>
    public static int? Level(BudState state) =>
        state.Battery is { } b && (b.Left ?? b.Right) is not null
            ? Math.Min(b.Left?.Percent ?? 100, b.Right?.Percent ?? 100)
            : null;

    public static Icon Render(BudState state, string profileName)
    {
        using var bmp = new Bitmap(Size, Size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            g.DrawImage(Base(), 0, 0, Size, Size);

            var level = Level(state);
            var live = state.Connected || state.OnDemand;
            var fill = !live || level is null ? Color.FromArgb(140, 150, 160)
                : level <= LowBatteryAlert.Threshold ? Color.FromArgb(230, 70, 60)
                : level <= 30 ? Color.FromArgb(235, 170, 40)
                : Color.FromArgb(70, 200, 110);
            var bar = new Rectangle(2, Size - 9, Size - 4, 7);
            using var back = new SolidBrush(Color.FromArgb(230, 20, 24, 28));
            g.FillRectangle(back, bar);
            var width = level is { } l ? Math.Max(2, (bar.Width - 2) * l / 100) : bar.Width - 2;
            using var brush = new SolidBrush(fill);
            g.FillRectangle(brush, bar.X + 1, bar.Y + 1, width, bar.Height - 2);
        }
        var handle = bmp.GetHicon();
        try { return (Icon)Icon.FromHandle(handle).Clone(); }
        finally { DestroyIcon(handle); }
    }

    /// <summary>One-line tooltip: profile and battery.</summary>
    public static string ToolTip(BudState state, string profileName)
    {
        static string Pct(Protocol.Messages.BatteryLevel? b) => b is null ? "–" : $"{b.Percent} %{(b.Charging ? " ⚡" : "")}";
        var battery = state.Battery is { } b ? $"L {Pct(b.Left)} · R {Pct(b.Right)} · case {Pct(b.Case)}" : "battery unknown";
        var link = state.Connected ? "" : state.OnDemand ? " (shared with phone)" : " (not connected)";
        return $"BudTune · {profileName}\n{battery}{link}";
    }

    private static Bitmap Base()
    {
        if (_base is not null) return _base;
        var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/budtune.ico"))!.Stream;
        using (stream)
        using (var ico = new Icon(stream, Size, Size))
            _base = ico.ToBitmap();
        return _base;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
