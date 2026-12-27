using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;
using System.IO;
using D = System.Drawing;

namespace PaperDesk
{
    internal class PanelDialog
    {
        public readonly Window Win;
        public readonly StackPanel Panel = new StackPanel();
        public readonly Button Yes, No;
        public readonly TextBlock Error;
        public Func<bool> Validate;
        public PanelDialog(Window owner, string title, string ok, int width = 420)
        {
            Win = new Window
            {
                Owner = owner,
                Title = title,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                SizeToContent = SizeToContent.Height,
                Width = width,
                FontFamily = owner.FontFamily,
                FontSize = 13
            };
            Win.Resources = owner.Resources;
            Win.Background = (Brush)owner.FindResource("BackgroundWash");
            Win.Foreground = (Brush)owner.FindResource("Ink");
            var shell = new StackPanel
            {
                Margin = new Thickness(21, 16, 21, 19)
            };
            shell.Children.Add(new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            shell.Children.Add(Panel);
            Error = new TextBlock
            {
                Foreground = Brushes.IndianRed,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 3)
            };
            shell.Children.Add(Error);
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 8, 0, 0)
            };
            No = new Button
            {
                Content = "取消",
                IsCancel = true
            };
            Yes = new Button
            {
                Content = ok,
                IsDefault = true,
                Style = (Style)owner.FindResource("MainButton")
            };
            buttons.Children.Add(No);
            buttons.Children.Add(Yes);
            shell.Children.Add(buttons);
            Win.Content = new ScrollViewer
            {
                Content = shell,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            Win.MaxHeight = SystemParameters.WorkArea.Height - 30;
            Yes.Click += (s, e) =>
            {
                try
                {
                    if (Validate == null || Validate())
                        Win.DialogResult = true;
                }
                catch (Exception ex)
                {
                    Error.Text = ex.GetBaseException().Message;
                }
            };
        }

        public TextBlock Note(string s)
        {
            var b = new TextBlock
            {
                Text = s,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(1, 7, 1, 5),
                LineHeight = 21
            };
            Panel.Children.Add(b);
            return b;
        }

        public TextBox Field(string title, string text)
        {
            if (title.Length > 0)
                Note(title);
            var x = new TextBox
            {
                Text = text,
                MinHeight = 30
            };
            Panel.Children.Add(x);
            return x;
        }

        public ComboBox Choices(string label, string[] items, int selected)
        {
            if (label.Length > 0)
                Note(label);
            var x = new ComboBox
            {
                ItemsSource = items,
                SelectedIndex = selected,
                Padding = new Thickness(8, 6, 8, 6),
                MinHeight = 31,
                Foreground = Brushes.Black
            };
            Panel.Children.Add(x);
            return x;
        }

        public bool Show()
        {
            return Win.ShowDialog() == true;
        }

        public static string Password(Window owner, string file)
        {
            var d = new PanelDialog(owner, "打开受保护的 PDF", "打开");
            d.Note(file + "\n请输入允许修改的密码。密码只用于本次导入。");
            var box = new PasswordBox
            {
                Padding = new Thickness(8)
            };
            d.Panel.Children.Add(box);
            d.Win.Loaded += (s, e) => box.Focus();
            return d.Show() ? box.Password : null;
        }

        public static bool Confirm(Window owner, string title, string text, string ok)
        {
            var d = new PanelDialog(owner, title, ok);
            d.Note(text);
            return d.Show();
        }

        public static bool Crop(Window owner, Sheet sheet, BitmapSource image, out D.RectangleF result)
        {
            var d = new PanelDialog(owner, sheet.Source.Pdf ? "裁剪 PDF 页面" : "裁剪图片", "应用裁剪", (int)Math.Min(700, Math.Max(500, owner.ActualWidth - 40)));
            var choice = d.Choices("", new[] { "自由比例", "A4 纵向", "A4 横向", "1 : 1", "4 : 3", "16 : 9" }, 0);
            d.Note("按当前方向框选，拖动框内移动，拖动四角调整大小。" +
                (sheet.Source.Pdf ? " PDF 裁剪仅改变显示范围，不能用于脱敏。" : ""));
            double maxW = d.Win.Width - 64, maxH = Math.Min(420, Math.Max(190, SystemParameters.WorkArea.Height - 315));
            var full = sheet.FullPage();
            double s = Math.Min(maxW / full.DisplayWidth, maxH / full.DisplayHeight);
            double w = full.DisplayWidth * s, h = full.DisplayHeight * s;
            var canvas = new Canvas
            {
                Width = w,
                Height = h,
                Background = Brushes.White,
                ClipToBounds = true,
                Cursor = Cursors.Cross,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var picture = new Image { Source = image, Width = w, Height = h, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            canvas.Children.Add(picture);
            var overlay = new System.Windows.Shapes.Path
            {
                Fill = new SolidColorBrush(Color.FromArgb(112, 10, 25, 46)),
                IsHitTestVisible = false
            };
            canvas.Children.Add(overlay);
            var outline = new System.Windows.Shapes.Rectangle
            {
                Stroke = Brushes.DodgerBlue,
                StrokeThickness = 2,
                IsHitTestVisible = false
            };
            canvas.Children.Add(outline);
            var handles = new List<Border>();
            for (int i = 0; i < 4; i++)
            {
                var b = new Border
                {
                    Width = 12,
                    Height = 12,
                    Background = Brushes.White,
                    BorderBrush = Brushes.DodgerBlue,
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius(6),
                    IsHitTestVisible = false
                };
                handles.Add(b);
                canvas.Children.Add(b);
            }

            d.Panel.Children.Add(canvas);
            var crop = sheet.ViewCrop;
            Rect rect = new Rect(crop.X * w, crop.Y * h, crop.Width * w, crop.Height * h);
            Action update = () =>
            {
                overlay.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, w, h)), new RectangleGeometry(rect));
                Canvas.SetLeft(outline, rect.X);
                Canvas.SetTop(outline, rect.Y);
                outline.Width = rect.Width;
                outline.Height = rect.Height;
                for (int i = 0; i < 4; i++)
                {
                    Canvas.SetLeft(handles[i], ((i & 1) == 0 ? rect.Left : rect.Right) - 6);
                    Canvas.SetTop(handles[i], (i < 2 ? rect.Top : rect.Bottom) - 6);
                }
            };
            double[] ratios =
            {
                0,
                210.0 / 297,
                297.0 / 210,
                1,
                4.0 / 3,
                16.0 / 9
            };
            choice.SelectionChanged += (a, b) =>
            {
                double ratio = ratios[choice.SelectedIndex];
                if (ratio == 0)
                    return;
                double rw = Math.Min(w, h * ratio), rh = rw / ratio;
                rect = new Rect((w - rw) / 2, (h - rh) / 2, rw, rh);
                update();
            };
            Point start = new Point(), anchor = new Point();
            Rect original = rect, originalSelection = rect;
            bool moving = false;
            canvas.MouseLeftButtonDown += (a, b) =>
            {
                start = b.GetPosition(canvas);
                original = rect;
                int corner = -1;
                for (int i = 0; i < 4; i++)
                    if (Math.Abs(start.X - ((i & 1) == 0 ? rect.Left : rect.Right)) < 11 && Math.Abs(start.Y - (i < 2 ? rect.Top : rect.Bottom)) < 11)
                        corner = i;
                moving = corner < 0 && rect.Contains(start);
                anchor = corner < 0 ? start : new Point((corner & 1) == 0 ? rect.Right : rect.Left, corner < 2 ? rect.Bottom : rect.Top);
                if (moving && Math.Abs(rect.Width - w) < 1 && Math.Abs(rect.Height - h) < 1)
                    moving = false;
                canvas.CaptureMouse();
            };
            canvas.MouseMove += (a, b) =>
            {
                if (!canvas.IsMouseCaptured)
                    return;
                var pt = b.GetPosition(canvas);
                if (moving)
                {
                    rect.X = Math.Max(0, Math.Min(w - rect.Width, original.X + pt.X - start.X));
                    rect.Y = Math.Max(0, Math.Min(h - rect.Height, original.Y + pt.Y - start.Y));
                }
                else
                {
                    double dx = Math.Max(0, Math.Min(w, pt.X)) - anchor.X, dy = Math.Max(0, Math.Min(h, pt.Y)) - anchor.Y;
                    double ratio = ratios[choice.SelectedIndex];
                    if (ratio > 0)
                    {
                        double ww = Math.Min(Math.Abs(dx), Math.Abs(dy) * ratio);
                        dx = Math.Sign(dx) * ww;
                        dy = Math.Sign(dy) * ww / ratio;
                    }

                    if (Math.Abs(dx) > 2 && Math.Abs(dy) > 2)
                        rect = new Rect(anchor, new Point(anchor.X + dx, anchor.Y + dy));
                }

                update();
            };
            canvas.MouseLeftButtonUp += (a, b) => canvas.ReleaseMouseCapture();
            var reset = new Button
            {
                Content = sheet.Source.Pdf ? "恢复完整页面" : "恢复完整原图",
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 10, 0, 0)
            };
            reset.Click += (a, b) =>
            {
                choice.SelectedIndex = 0;
                rect = new Rect(0, 0, w, h);
                update();
            };
            d.Panel.Children.Add(reset);
            update();
            bool ok = d.Show();
            result = rect == originalSelection ? sheet.Crop : Sheet.TurnBox(
                new D.RectangleF((float)(rect.X / w), (float)(rect.Y / h), (float)(rect.Width / w), (float)(rect.Height / h)), -sheet.Turn);
            return ok;
        }
    }
}
