using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MDreader
{
    public class NavigationToggleButton : Control
    {
        private bool navigationVisible = true;
        private bool darkMode;
        private bool hovered;
        private bool pressed;

        public bool NavigationVisible
        {
            get { return navigationVisible; }
            set { navigationVisible = value; Invalidate(); }
        }

        public bool DarkMode
        {
            get { return darkMode; }
            set { darkMode = value; Invalidate(); }
        }

        public NavigationToggleButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = true;
            Size = new Size(40, 32);
            AccessibleName = "显示或隐藏导航栏";
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color parentBack = Parent == null ? (darkMode ? Color.FromArgb(13, 19, 27) : Color.FromArgb(238, 242, 246)) : Parent.BackColor;
            e.Graphics.Clear(parentBack);
            Rectangle surface = new Rectangle(2, 2, Math.Max(1, Width - 5), Math.Max(1, Height - 5));
            Color activeSurface = darkMode ? Color.FromArgb(15, 31, 49) : Color.FromArgb(224, 237, 250);
            Color hoverSurface = darkMode ? Color.FromArgb(28, 39, 52) : Color.FromArgb(224, 230, 237);
            if (navigationVisible || hovered || Focused)
            {
                Color fill = navigationVisible ? activeSurface : hoverSurface;
                if (pressed) fill = FluentGeometry.Blend(fill, Color.Black, darkMode ? 0.22f : 0.08f);
                using (GraphicsPath path = FluentGeometry.RoundedRectangle(surface, 6))
                using (SolidBrush brush = new SolidBrush(fill)) e.Graphics.FillPath(brush, path);
            }

            Color glyph = navigationVisible
                ? (darkMode ? Color.FromArgb(75, 151, 231) : Color.FromArgb(37, 111, 184))
                : (darkMode ? Color.FromArgb(132, 137, 143) : Color.FromArgb(105, 111, 119));
            Rectangle icon = new Rectangle((Width - 24) / 2, (Height - 22) / 2, 23, 21);
            using (GraphicsPath iconPath = FluentGeometry.RoundedRectangle(icon, 4))
            using (Pen pen = new Pen(glyph, 1.8f))
            {
                e.Graphics.DrawPath(pen, iconPath);
                e.Graphics.DrawLine(pen, icon.Left + 7, icon.Top + 3, icon.Left + 7, icon.Bottom - 3);
            }
        }
    }

    public class FluentWorkspaceTree : TreeView
    {
        private const int TVS_NOHSCROLL = 0x8000;
        private bool darkMode;

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string pszSubIdList);

        public bool DarkMode
        {
            get { return darkMode; }
            set
            {
                if (darkMode == value) return;
                darkMode = value;
                ApplyNativeTheme();
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.Style |= TVS_NOHSCROLL;
                return parameters;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyNativeTheme();
        }

        private void ApplyNativeTheme()
        {
            if (!IsHandleCreated) return;
            try
            {
                SetWindowTheme(Handle, darkMode ? "DarkMode_Explorer" : "Explorer", null);
                Invalidate(true);
            }
            catch
            {
            }
        }
    }

    public class SmoothOutlineList : Control
    {
        private readonly ArrayList items = new ArrayList();
        private readonly Timer scrollTimer;
        private double scrollOffset;
        private double targetScrollOffset;
        private int selectedIndex = -1;
        private int itemHeight = 32;
        private bool updating;
        private bool draggingThumb;
        private int thumbDragStartY;
        private double thumbDragStartOffset;

        public event DrawItemEventHandler DrawItem;
        public event EventHandler SelectedIndexChanged;

        public IList Items { get { return items; } }

        public int ItemHeight
        {
            get { return itemHeight; }
            set
            {
                itemHeight = Math.Max(18, value);
                ClampScrollOffsets();
                Invalidate();
            }
        }

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                int next = value;
                if (next < -1) next = -1;
                if (next >= items.Count) next = items.Count - 1;
                if (selectedIndex == next) return;
                selectedIndex = next;
                EnsureSelectedItemVisible();
                Invalidate();
                EventHandler handler = SelectedIndexChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        internal double ScrollOffset { get { return scrollOffset; } }
        internal double TargetScrollOffset { get { return targetScrollOffset; } }

        public SmoothOutlineList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.Selectable, true);
            TabStop = true;

            scrollTimer = new Timer();
            scrollTimer.Interval = 15;
            scrollTimer.Tick += OnScrollAnimationTick;
        }

        public void BeginUpdate()
        {
            updating = true;
        }

        public void EndUpdate()
        {
            updating = false;
            if (selectedIndex >= items.Count) selectedIndex = items.Count - 1;
            ClampScrollOffsets();
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && scrollTimer != null) scrollTimer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.Clear(BackColor);
            if (items.Count == 0 || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

            int contentWidth = Math.Max(1, ClientSize.Width - (NeedsScrollBar ? 14 : 0));
            int first = Math.Max(0, (int)Math.Floor(scrollOffset / ItemHeight));
            int top = (int)Math.Round(first * ItemHeight - scrollOffset);
            int bottom = ClientSize.Height;
            DrawItemEventHandler handler = DrawItem;
            for (int index = first; index < items.Count && top < bottom; index++, top += ItemHeight)
            {
                Rectangle bounds = new Rectangle(0, top, contentWidth, ItemHeight);
                DrawItemState state = index == selectedIndex ? DrawItemState.Selected : DrawItemState.None;
                if (Focused && index == selectedIndex) state |= DrawItemState.Focus;
                if (handler != null)
                {
                    handler(this, new DrawItemEventArgs(e.Graphics, Font, bounds, index, state, ForeColor, BackColor));
                }
                else
                {
                    TextRenderer.DrawText(e.Graphics, Convert.ToString(items[index]), Font, bounds, ForeColor,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }

            DrawScrollBar(e.Graphics);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!NeedsScrollBar || e.Delta == 0) return;

            double wheelItems = e.Delta / 120.0 * 3.0;
            targetScrollOffset = ClampOffset(targetScrollOffset - wheelItems * ItemHeight);
            StartScrollAnimation();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Button == MouseButtons.Left && NeedsScrollBar && e.X >= ClientSize.Width - 16)
            {
                Rectangle thumb = GetThumbRectangle();
                if (thumb.Contains(e.Location))
                {
                    draggingThumb = true;
                    thumbDragStartY = e.Y;
                    thumbDragStartOffset = scrollOffset;
                    Capture = true;
                }
                else
                {
                    double page = Math.Max(ItemHeight, ClientSize.Height - ItemHeight);
                    SetScrollOffset(scrollOffset + (e.Y < thumb.Top ? -page : page));
                }
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                int index = (int)Math.Floor((e.Y + scrollOffset) / ItemHeight);
                if (index >= 0 && index < items.Count) SelectedIndex = index;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (draggingThumb)
            {
                Rectangle track = GetScrollTrackRectangle();
                Rectangle thumb = GetThumbRectangle();
                int movable = Math.Max(1, track.Height - thumb.Height);
                double next = thumbDragStartOffset + (e.Y - thumbDragStartY) * MaxScrollOffset / movable;
                SetScrollOffset(next);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (draggingThumb)
            {
                draggingThumb = false;
                Capture = false;
            }
            base.OnMouseUp(e);
        }

        protected override void OnResize(EventArgs e)
        {
            ClampScrollOffsets();
            base.OnResize(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            draggingThumb = false;
            Capture = false;
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Up || key == Keys.Down || key == Keys.PageUp || key == Keys.PageDown ||
                key == Keys.Home || key == Keys.End) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (items.Count == 0)
            {
                base.OnKeyDown(e);
                return;
            }

            int next = selectedIndex < 0 ? 0 : selectedIndex;
            int pageItems = Math.Max(1, ClientSize.Height / ItemHeight - 1);
            if (e.KeyCode == Keys.Up) next--;
            else if (e.KeyCode == Keys.Down) next++;
            else if (e.KeyCode == Keys.PageUp) next -= pageItems;
            else if (e.KeyCode == Keys.PageDown) next += pageItems;
            else if (e.KeyCode == Keys.Home) next = 0;
            else if (e.KeyCode == Keys.End) next = items.Count - 1;
            else
            {
                base.OnKeyDown(e);
                return;
            }

            SelectedIndex = Math.Max(0, Math.Min(items.Count - 1, next));
            e.Handled = true;
            e.SuppressKeyPress = true;
        }

        private bool NeedsScrollBar
        {
            get { return MaxScrollOffset > 0.5; }
        }

        private double MaxScrollOffset
        {
            get { return Math.Max(0, items.Count * ItemHeight - ClientSize.Height); }
        }

        private double ClampOffset(double value)
        {
            return Math.Max(0, Math.Min(MaxScrollOffset, value));
        }

        private void ClampScrollOffsets()
        {
            scrollOffset = ClampOffset(scrollOffset);
            targetScrollOffset = ClampOffset(targetScrollOffset);
        }

        private void SetScrollOffset(double value)
        {
            scrollTimer.Stop();
            scrollOffset = targetScrollOffset = ClampOffset(value);
            Invalidate();
        }

        private void StartScrollAnimation()
        {
            if (Math.Abs(targetScrollOffset - scrollOffset) < 0.5)
            {
                scrollOffset = targetScrollOffset;
                Invalidate();
                return;
            }
            if (!scrollTimer.Enabled) scrollTimer.Start();
        }

        private void OnScrollAnimationTick(object sender, EventArgs e)
        {
            double remaining = targetScrollOffset - scrollOffset;
            if (Math.Abs(remaining) < 0.5)
            {
                scrollOffset = targetScrollOffset;
                scrollTimer.Stop();
            }
            else
            {
                scrollOffset += remaining * 0.32;
            }
            Invalidate();
        }

        private void EnsureSelectedItemVisible()
        {
            if (selectedIndex < 0) return;
            double itemTop = selectedIndex * ItemHeight;
            double itemBottom = itemTop + ItemHeight;
            double next = targetScrollOffset;
            if (itemTop < next) next = itemTop;
            else if (itemBottom > next + ClientSize.Height) next = itemBottom - ClientSize.Height;
            targetScrollOffset = ClampOffset(next);
            if (!updating) StartScrollAnimation();
        }

        private Rectangle GetScrollTrackRectangle()
        {
            return new Rectangle(Math.Max(0, ClientSize.Width - 10), 8, 4, Math.Max(1, ClientSize.Height - 16));
        }

        private Rectangle GetThumbRectangle()
        {
            Rectangle track = GetScrollTrackRectangle();
            double contentHeight = Math.Max(ClientSize.Height, items.Count * ItemHeight);
            int thumbHeight = Math.Max(34, (int)Math.Round(track.Height * ClientSize.Height / contentHeight));
            thumbHeight = Math.Min(track.Height, thumbHeight);
            int movable = Math.Max(0, track.Height - thumbHeight);
            int top = track.Top + (MaxScrollOffset <= 0 ? 0 : (int)Math.Round(movable * scrollOffset / MaxScrollOffset));
            return new Rectangle(track.Left, top, track.Width, thumbHeight);
        }

        private void DrawScrollBar(Graphics graphics)
        {
            if (!NeedsScrollBar) return;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle track = GetScrollTrackRectangle();
            Rectangle thumb = GetThumbRectangle();
            Color trackColor = FluentGeometry.Blend(BackColor, ForeColor, 0.08f);
            Color thumbColor = FluentGeometry.Blend(BackColor, ForeColor, draggingThumb ? 0.52f : 0.32f);
            using (GraphicsPath trackPath = FluentGeometry.RoundedRectangle(track, 2))
            using (GraphicsPath thumbPath = FluentGeometry.RoundedRectangle(thumb, 2))
            using (var trackBrush = new SolidBrush(trackColor))
            using (var thumbBrush = new SolidBrush(thumbColor))
            {
                graphics.FillPath(trackBrush, trackPath);
                graphics.FillPath(thumbBrush, thumbPath);
            }
        }
    }

    public static class FluentGeometry
    {
        public static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            int diameter = Math.Max(0, Math.Min(Math.Min(bounds.Width, bounds.Height), radius * 2));
            if (diameter <= 1)
            {
                path.AddRectangle(bounds);
                return path;
            }

            var arc = new Rectangle(bounds.Left, bounds.Top, diameter, diameter);
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Color Blend(Color from, Color to, float amount)
        {
            amount = Math.Max(0f, Math.Min(1f, amount));
            return Color.FromArgb(
                from.A + (int)((to.A - from.A) * amount),
                from.R + (int)((to.R - from.R) * amount),
                from.G + (int)((to.G - from.G) * amount),
                from.B + (int)((to.B - from.B) * amount));
        }
    }

    public class FluentCardPanel : Panel
    {
        private Color surfaceColor = Color.White;
        private Color borderColor = Color.FromArgb(220, 226, 234);
        private int cornerRadius = 10;

        public Color SurfaceColor
        {
            get { return surfaceColor; }
            set { surfaceColor = value; Invalidate(); }
        }

        public Color BorderColor
        {
            get { return borderColor; }
            set { borderColor = value; Invalidate(); }
        }

        public int CornerRadius
        {
            get { return cornerRadius; }
            set { cornerRadius = Math.Max(0, value); Invalidate(); }
        }

        public FluentCardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentBack = Parent == null ? SystemColors.Control : Parent.BackColor;
            e.Graphics.Clear(parentBack);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (GraphicsPath path = FluentGeometry.RoundedRectangle(bounds, CornerRadius))
            using (var brush = new SolidBrush(SurfaceColor))
            using (var pen = new Pen(BorderColor))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    public class FluentTextBoxHost : UserControl
    {
        private const int EM_SETCUEBANNER = 0x1501;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private Color surfaceColor = Color.White;
        private Color borderColor = Color.FromArgb(203, 213, 225);
        private Color focusBorderColor = Color.FromArgb(15, 118, 110);
        private int cornerRadius = 8;
        private string placeholderText = string.Empty;

        public TextBox InnerTextBox { get; private set; }

        public Color SurfaceColor
        {
            get { return surfaceColor; }
            set
            {
                surfaceColor = value;
                InnerTextBox.BackColor = value;
                Invalidate();
            }
        }

        public Color TextColor
        {
            get { return InnerTextBox.ForeColor; }
            set { InnerTextBox.ForeColor = value; }
        }

        public Color BorderColor
        {
            get { return borderColor; }
            set { borderColor = value; Invalidate(); }
        }

        public Color FocusBorderColor
        {
            get { return focusBorderColor; }
            set { focusBorderColor = value; Invalidate(); }
        }

        public int CornerRadius
        {
            get { return cornerRadius; }
            set { cornerRadius = Math.Max(0, value); Invalidate(); }
        }

        public string PlaceholderText
        {
            get { return placeholderText; }
            set
            {
                placeholderText = value ?? string.Empty;
                ApplyPlaceholder();
            }
        }

        public FluentTextBoxHost()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            TabStop = false;
            MinimumSize = new Size(80, 38);

            InnerTextBox = new TextBox();
            InnerTextBox.BorderStyle = BorderStyle.None;
            InnerTextBox.BackColor = SurfaceColor;
            InnerTextBox.ForeColor = Color.FromArgb(20, 28, 38);
            InnerTextBox.HandleCreated += delegate { ApplyPlaceholder(); };
            InnerTextBox.GotFocus += delegate { Invalidate(); };
            InnerTextBox.LostFocus += delegate { Invalidate(); };
            Controls.Add(InnerTextBox);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int horizontalPadding = 12;
            int height = InnerTextBox.PreferredHeight;
            int top = Math.Max(2, (ClientSize.Height - height) / 2);
            InnerTextBox.SetBounds(horizontalPadding, top,
                Math.Max(1, ClientSize.Width - horizontalPadding * 2), height);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentBack = Parent == null ? SystemColors.Control : Parent.BackColor;
            e.Graphics.Clear(parentBack);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            using (GraphicsPath path = FluentGeometry.RoundedRectangle(bounds, CornerRadius))
            using (var brush = new SolidBrush(SurfaceColor))
            using (var pen = new Pen(InnerTextBox.Focused ? FocusBorderColor : BorderColor, InnerTextBox.Focused ? 1.7f : 1f))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
        }

        private void ApplyPlaceholder()
        {
            if (!InnerTextBox.IsHandleCreated) return;
            SendMessage(InnerTextBox.Handle, EM_SETCUEBANNER, (IntPtr)1, PlaceholderText);
        }
    }

    public class FluentButton : Button
    {
        private bool hovered;
        private bool pressed;
        private Color surfaceColor = Color.White;
        private Color hoverColor = Color.FromArgb(244, 247, 250);
        private Color pressedColor = Color.FromArgb(235, 240, 245);
        private Color borderColor = Color.FromArgb(203, 213, 225);
        private Color textColor = Color.FromArgb(31, 42, 55);
        private Color focusColor = Color.FromArgb(15, 118, 110);
        private int cornerRadius = 8;

        public bool IsPrimary { get; set; }
        public Color SurfaceColor { get { return surfaceColor; } set { surfaceColor = value; Invalidate(); } }
        public Color HoverColor { get { return hoverColor; } set { hoverColor = value; Invalidate(); } }
        public Color PressedColor { get { return pressedColor; } set { pressedColor = value; Invalidate(); } }
        public Color BorderColor { get { return borderColor; } set { borderColor = value; Invalidate(); } }
        public Color TextColor { get { return textColor; } set { textColor = value; Invalidate(); } }
        public Color FocusColor { get { return focusColor; } set { focusColor = value; Invalidate(); } }
        public int CornerRadius { get { return cornerRadius; } set { cornerRadius = Math.Max(0, value); Invalidate(); } }

        public FluentButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
            MinimumSize = new Size(66, 36);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size text = TextRenderer.MeasureText(Text ?? string.Empty, Font);
            return new Size(Math.Max(MinimumSize.Width, text.Width + 28), Math.Max(MinimumSize.Height, text.Height + 16));
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent) { if (mevent.Button == MouseButtons.Left) pressed = true; Invalidate(); base.OnMouseDown(mevent); }
        protected override void OnMouseUp(MouseEventArgs mevent) { pressed = false; Invalidate(); base.OnMouseUp(mevent); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { pressed = false; Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            pevent.Graphics.Clear(Parent == null ? BackColor : Parent.BackColor);
            pevent.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            Color fill = pressed ? PressedColor : hovered ? HoverColor : SurfaceColor;
            if (!Enabled) fill = FluentGeometry.Blend(fill, BackColor, 0.45f);

            using (GraphicsPath path = FluentGeometry.RoundedRectangle(bounds, CornerRadius))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(Focused ? FocusColor : BorderColor, Focused ? 1.6f : 1f))
            {
                pevent.Graphics.FillPath(brush, path);
                pevent.Graphics.DrawPath(pen, path);
            }

            TextRenderer.DrawText(pevent.Graphics, Text, Font, ClientRectangle,
                Enabled ? TextColor : FluentGeometry.Blend(TextColor, fill, 0.55f),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    public class FluentFilterCheckBox : CheckBox
    {
        private bool hovered;
        private Color surfaceColor = Color.Transparent;
        private Color hoverColor = Color.FromArgb(240, 244, 248);
        private Color checkedColor = Color.FromArgb(220, 239, 236);
        private Color borderColor = Color.FromArgb(203, 213, 225);
        private Color accentColor = Color.FromArgb(15, 118, 110);
        private Color textColor = Color.FromArgb(49, 60, 74);

        public Color SurfaceColor { get { return surfaceColor; } set { surfaceColor = value; Invalidate(); } }
        public Color HoverColor { get { return hoverColor; } set { hoverColor = value; Invalidate(); } }
        public Color CheckedColor { get { return checkedColor; } set { checkedColor = value; Invalidate(); } }
        public Color BorderColor { get { return borderColor; } set { borderColor = value; Invalidate(); } }
        public Color AccentColor { get { return accentColor; } set { accentColor = value; Invalidate(); } }
        public Color TextColor { get { return textColor; } set { textColor = value; Invalidate(); } }

        public FluentFilterCheckBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoSize = true;
            Cursor = Cursors.Hand;
            MinimumSize = new Size(48, 30);
            Padding = new Padding(0);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size text = TextRenderer.MeasureText(Text ?? string.Empty, Font);
            return new Size(Math.Max(MinimumSize.Width, text.Width + 42), Math.Max(MinimumSize.Height, text.Height + 12));
        }

        protected override void OnMouseEnter(EventArgs eventargs) { hovered = true; Invalidate(); base.OnMouseEnter(eventargs); }
        protected override void OnMouseLeave(EventArgs eventargs) { hovered = false; Invalidate(); base.OnMouseLeave(eventargs); }
        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            pevent.Graphics.Clear(Parent == null ? BackColor : Parent.BackColor);
            pevent.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            Color fill = Checked ? CheckedColor : hovered ? HoverColor : SurfaceColor;
            Color outline = Checked || Focused ? AccentColor : BorderColor;

            using (GraphicsPath path = FluentGeometry.RoundedRectangle(bounds, Math.Max(6, bounds.Height / 2)))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(outline, Focused ? 1.6f : 1f))
            {
                pevent.Graphics.FillPath(brush, path);
                pevent.Graphics.DrawPath(pen, path);
            }

            if (Checked)
            {
                int lineWidth = Math.Min(24, Math.Max(12, bounds.Width / 3));
                int lineLeft = bounds.Left + (bounds.Width - lineWidth) / 2;
                using (var pen = new Pen(AccentColor, 2f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pevent.Graphics.DrawLine(pen, lineLeft, bounds.Bottom - 4, lineLeft + lineWidth, bounds.Bottom - 4);
                }
            }

            Rectangle textBounds = new Rectangle(bounds.Left + 4, bounds.Top, Math.Max(1, bounds.Width - 8), bounds.Height - 1);
            TextRenderer.DrawText(pevent.Graphics, Text, Font, textBounds, TextColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }
}
