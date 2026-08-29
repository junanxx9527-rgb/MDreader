using System;
using System.Drawing;
using System.Windows.Forms;
using MDreader;

public sealed class TestOutlineList : SmoothOutlineList
{
    public void SimulateMouseWheel(int delta)
    {
        OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, 0, 0, delta));
    }
}

public static class FluentControlsContractTest
{
    private static int failures;

    [STAThread]
    public static int Main()
    {
        using (var host = new Panel())
        using (var card = new FluentCardPanel())
        using (var input = new FluentTextBoxHost())
        using (var button = new FluentButton())
        using (var filter = new FluentFilterCheckBox())
        using (var navigationToggle = new NavigationToggleButton())
        using (var outline = new TestOutlineList())
        using (var bitmap = new Bitmap(320, 240))
        {
            int outlineDrawCount = 0;
            host.Size = bitmap.Size;
            host.BackColor = Color.FromArgb(13, 19, 27);
            card.Bounds = new Rectangle(10, 10, 300, 210);
            card.SurfaceColor = Color.FromArgb(16, 24, 34);
            card.CornerRadius = 10;
            input.Bounds = new Rectangle(24, 24, 272, 38);
            input.PlaceholderText = "搜索当前文档…";
            button.Bounds = new Rectangle(24, 74, 130, 38);
            button.Text = "查找";
            filter.Bounds = new Rectangle(24, 126, filter.GetPreferredSize(Size.Empty).Width, 30);
            filter.Text = "大小写";
            navigationToggle.Bounds = new Rectangle(196, 166, 40, 32);
            navigationToggle.DarkMode = true;
            navigationToggle.NavigationVisible = true;
            host.Controls.Add(card);
            host.Controls.Add(navigationToggle);
            outline.Bounds = new Rectangle(250, 10, 60, 210);
            outline.BackColor = host.BackColor;
            outline.ForeColor = Color.FromArgb(222, 230, 240);
            outline.ItemHeight = 30;
            for (int i = 0; i < 20; i++) outline.Items.Add("Heading " + i.ToString());
            outline.DrawItem += delegate { outlineDrawCount++; };
            host.Controls.Add(outline);
            card.Controls.Add(input);
            card.Controls.Add(button);
            card.Controls.Add(filter);
            host.CreateControl();
            host.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));

            Require(card.CornerRadius >= 8, "card radius");
            Require(input.InnerTextBox.BorderStyle == BorderStyle.None, "borderless inner textbox");
            Require(input.MinimumSize.Height >= 38, "input height");
            Require(button.GetPreferredSize(Size.Empty).Height >= 36, "button target height");
            Require(filter.GetPreferredSize(Size.Empty).Width >= TextRenderer.MeasureText(filter.Text, filter.Font).Width + 40, "filter chip text room");
            Require(navigationToggle.NavigationVisible, "navigation toggle active state");
            Require(navigationToggle.AccessibleName == "显示或隐藏导航栏", "navigation toggle accessible name");
            navigationToggle.NavigationVisible = false;
            Require(!navigationToggle.NavigationVisible, "navigation toggle collapsed state");
            Require(outline.Items.Count == 20, "outline item collection");
            Require(outline.ItemHeight == 30, "outline pixel item height");
            Require(outlineDrawCount <= 9, "outline paints only visible rows");
            outline.SelectedIndex = 19;
            Require(outline.SelectedIndex == 19, "outline keyboard selection model");
            Require(outline.TargetScrollOffset > 0, "outline keeps selected item visible");
            outline.SelectedIndex = 0;
            outline.SimulateMouseWheel(-120);
            Require(outline.TargetScrollOffset > outline.ScrollOffset, "outline wheel uses smooth target offset");
            Color scrollbarPixel = bitmap.GetPixel(outline.Right - 7, outline.Top + outline.Height / 2);
            Require(scrollbarPixel.R < 180 && scrollbarPixel.G < 190 && scrollbarPixel.B < 205, "outline scrollbar follows dark theme");
            using (var highDpiFont = new Font(SystemFonts.MessageBoxFont.FontFamily, 12f, FontStyle.Regular, GraphicsUnit.Point))
            {
                filter.Font = highDpiFont;
                filter.Size = new Size(80, 30);
                int textWidth = TextRenderer.MeasureText(filter.Text, filter.Font, Size.Empty, TextFormatFlags.NoPadding).Width;
                Require(textWidth <= filter.ClientSize.Width - 8, "filter label fits high DPI column");
            }
        }

        if (failures > 0)
        {
            Console.WriteLine("Fluent controls contract tests failed: " + failures.ToString());
            return 1;
        }
        Console.WriteLine("Fluent controls contract tests passed.");
        return 0;
    }

    private static void Require(bool condition, string name)
    {
        if (condition) return;
        failures++;
        Console.WriteLine("FAIL " + name);
    }
}
