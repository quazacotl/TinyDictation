using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

internal static class TrayAppearance
{
    internal static readonly Color Accent = Color.FromArgb(130, 195, 230);
    internal static readonly Color Surface = Color.FromArgb(29, 34, 43);
    internal static readonly Color Text = Color.FromArgb(238, 242, 248);
    internal static readonly Color Muted = Color.FromArgb(173, 186, 204);
    internal static readonly Color Border = Color.FromArgb(69, 84, 105);
    private static readonly Color Highlight = Color.FromArgb(51, 72, 96);

    internal static void Style(ContextMenuStrip menu)
    {
        menu.BackColor = Surface;
        menu.ForeColor = Text;
        menu.ShowImageMargin = true;
        menu.HandleCreated += (_, _) => SetCorners(menu.Handle);
        menu.ItemAdded += (_, e) => {
            if (e.Item is ToolStripMenuItem item)
                item.Padding = new Padding(0, menu.LogicalToDeviceUnits(5), 0, menu.LogicalToDeviceUnits(5));
        };
        menu.Renderer = new MenuRenderer();
    }

    internal static void ApplyWindowStyle(Form form)
    {
        const int useImmersiveDarkMode = 20;
        _ = DwmSetWindowAttribute(form.Handle, useImmersiveDarkMode, 1, sizeof(int));
        SetCorners(form.Handle);
    }

    private static void SetCorners(nint handle)
    {
        const int windowCornerPreference = 33;
        _ = DwmSetWindowAttribute(handle, windowCornerPreference, 2, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);

    internal static Button MakeButton(string text, bool primary = false)
    {
        var button = new Button
        {
            Text = text, AutoSize = true, MinimumSize = new Size(90, 36),
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Cursor = Cursors.Hand,
            FlatStyle = FlatStyle.Flat, BackColor = primary ? Accent : Highlight, ForeColor = primary ? Surface : Text
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(165, 215, 245) : Color.FromArgb(60, 84, 111);
        button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(107, 171, 210) : Border;
        RoundCorners(button);
        return button;
    }

    internal static void RoundCorners(Control control)
    {
        control.SizeChanged += (_, _) => UpdateCorners(control);
        UpdateCorners(control);
    }

    private static void UpdateCorners(Control button)
    {
        int diameter = Math.Min(Math.Min(button.Width,button.Height), button.LogicalToDeviceUnits(12));
        if (diameter < 1) return;
        var width = button.Width;
        var height = button.Height;
        using var shape = new GraphicsPath();
        shape.AddArc(0, 0, diameter, diameter, 180, 90);
        shape.AddArc(width - diameter, 0, diameter, diameter, 270, 90);
        shape.AddArc(width - diameter, height - diameter, diameter, diameter, 0, 90);
        shape.AddArc(0, height - diameter, diameter, diameter, 90, 90);
        shape.CloseFigure();
        var previous = button.Region;
        button.Region = new Region(shape);
        previous?.Dispose();
    }

    private sealed class MenuRenderer() : ToolStripProfessionalRenderer(new MenuColors())
    {
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs args)
        {
            using var brush = new SolidBrush(args.Item.Enabled && args.Item.Selected ? Highlight : Surface);
            args.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, args.Item.Size));
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs args)
        {
            var bounds = args.ImageRectangle;
            var centerX = bounds.Left + bounds.Width / 2f;
            var centerY = args.Item.Height / 2f;
            var scale = args.Item.Owner?.DeviceDpi / 96f ?? 1f;
            var state = args.Graphics.Save();
            try
            {
                args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var pen = new Pen(Accent, 1.7f * scale)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                args.Graphics.DrawLines(pen, new PointF[]
                {
                    new(centerX - 4.5f * scale, centerY),
                    new(centerX - 1.3f * scale, centerY + 3.2f * scale),
                    new(centerX + 4.5f * scale, centerY - 3.2f * scale)
                });
            }
            finally
            {
                args.Graphics.Restore(state);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs args)
        {
            var bounds = args.TextRectangle;
            bounds.Y = 0;
            bounds.Height = args.Item.Height;
            var color = args.Item.Font.Bold ? Accent : !args.Item.Enabled ? Muted :
                args.Text != args.Item.Text ? Accent : Text;
            TextRenderer.DrawText(args.Graphics, args.Text, args.TextFont, bounds, color,
                args.TextFormat | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    private sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Surface;
        public override Color MenuBorder => Border;
        public override Color MenuItemSelected => Highlight;
        public override Color MenuItemBorder => Border;
        public override Color ImageMarginGradientBegin => Surface;
        public override Color ImageMarginGradientMiddle => Surface;
        public override Color ImageMarginGradientEnd => Surface;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Surface;
        public override Color CheckBackground => Highlight;
        public override Color CheckSelectedBackground => Highlight;
    }
}
