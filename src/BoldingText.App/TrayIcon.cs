using System.Drawing;
using System.Windows.Forms;
using BoldingText.App.Interop;
using BoldingText.Core;

namespace BoldingText.App;

/// <summary>
/// The symbol in the notification area with its menu. Uses Windows Forms, which is part of the same .NET runtime as WPF;
/// WPF has nothing of its own for this.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Icon _on = DrawIcon(Color.FromArgb(0x1F, 0x5F, 0xBF));
    private readonly Icon _off = DrawIcon(Color.FromArgb(0x70, 0x70, 0x70));
    private readonly ToolStripMenuItem _enabled;
    private readonly ToolStripMenuItem _region;
    private readonly ContextMenuStrip _menu = new();
    private readonly NotifyIcon _icon;

    public TrayIcon(Action toggle, Action toggleRegion, Action showSettings, Action quit)
    {
        _enabled = new ToolStripMenuItem("Emphasis on", null, (_, _) => toggle());
        _region = new ToolStripMenuItem(string.Empty, null, (_, _) => toggleRegion());
        _menu.Items.Add(_enabled);
        _menu.Items.Add(_region);
        _menu.Items.Add(new ToolStripMenuItem("Settings…", null, (_, _) => showSettings()));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("Quit", null, (_, _) => quit()));
        _icon = new NotifyIcon { ContextMenuStrip = _menu };
        _icon.DoubleClick += (_, _) => showSettings();
        Update(isEnabled: false, hasRegion: false);
        _icon.Visible = true;
    }

    public void Update(bool isEnabled, bool hasRegion)
    {
        _region.Text = hasRegion ? "Lift the selected area" : "Select an area…";
        _enabled.Checked = isEnabled;
        _icon.Icon = isEnabled ? _on : _off;
        _icon.Text = $"{ProductInfo.DisplayName}: {(isEnabled ? "on" : "off")}";
    }

    public void Dispose()
    {
        // Otherwise the symbol stays until the mouse moves over it.
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        _on.Dispose();
        _off.Dispose();
    }

    /// <summary>A bold and a normal letter on a coloured square.</summary>
    private static Icon DrawIcon(Color color)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var bold = new Font("Segoe UI", 22, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var normal = new Font("Segoe UI", 20, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            graphics.Clear(color);
            graphics.DrawString("B", bold, Brushes.White, -2, 0);
            graphics.DrawString("t", normal, Brushes.White, 15, 2);
        }

        // The icon made from the handle does not own it, so it is copied and the handle freed.
        var handle = bitmap.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(handle);
        }
    }
}
