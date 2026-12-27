using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PaperDesk
{
    internal sealed class Tile : INotifyPropertyChanged
    {
        public Sheet Sheet;
        public int Position;
        public string Index
        {
            get
            {
                return (Position + 1).ToString("00");
            }
        }

        public string Name
        {
            get
            {
                return Sheet.Source.Name;
            }
        }

        public string Detail { get; set; }
        public BitmapSource Thumbnail { get; set; }

        public event PropertyChangedEventHandler PropertyChanged;
        public void Ready(BitmapSource bitmap)
        {
            Thumbnail = bitmap;
            if (PropertyChanged != null)
                PropertyChanged(this, new PropertyChangedEventArgs("Thumbnail"));
        }
    }

    internal sealed partial class Workbench
    {
        public Window View;
        public Project Doc = new Project();
        Project clean;
        readonly List<Project> undo = new List<Project>(), redo = new List<Project>();
        readonly ListBox list;
        readonly Image preview;
        readonly ScrollViewer scroll;
        readonly CheckBox keep;
        readonly DispatcherTimer resize = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(85)
        };
        readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>();
        readonly Queue<string> cacheOrder = new Queue<string>();
        readonly HashSet<Tile> visibleTiles = new HashSet<Tile>();
        string previewKey;
        readonly SemaphoreSlim renderGate = new SemaphoreSlim(1, 1);
        CancellationTokenSource jobs, thumbJobs;
        int revision;
        bool changing, closing, full, themeDark;
        double zoom;
        Point start, panAnchor;
        Vector panOrigin;
        int dragIndex = -1;
        int theme;
        string status = "";
        T Get<T>(string id)
            where T : class
        {
            return (T)View.FindName(id);
        }

        public Button Button(string id)
        {
            return Get<Button>(id);
        }

        TextBlock Text(string id)
        {
            return Get<TextBlock>(id);
        }

        void Wire(string id, Action action, string tip = null)
        {
            var b = Button(id);
            b.Click += (s, e) =>
            {
                if (jobs == null || id == "Cancel")
                    action();
            };
            if (tip != null)
                b.ToolTip = tip;
        }

        void Say(string s)
        {
            status = s;
            Text("Status").Text = s;
            Text("Status").ToolTip = s;
        }

        public Workbench(IClipboardSource clipboardSource = null)
        {
            clipboard = clipboardSource ?? new WindowsClipboard();
            var asm = Assembly.GetExecutingAssembly();
            using (var stream = asm.GetManifestResourceStream("MainWindow.xaml"))
                View = (Window)XamlReader.Load(stream);
            using (var stream = asm.GetManifestResourceStream("PaperDesk.ico"))
            {
                var image = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(frame => frame.PixelWidth).First();
                Get<Image>("Logo").Source = image;
                View.Icon = image;
            }

            list = Get<ListBox>("Pages");
            preview = Get<Image>("Preview");
            scroll = Get<ScrollViewer>("Scroller");
            keep = Get<CheckBox>("Keep");
            clean = Doc;
            View.Width = Math.Min(View.Width, SystemParameters.WorkArea.Width - 20);
            View.Height = Math.Min(View.Height, SystemParameters.WorkArea.Height - 20);
            View.Closing += OnClosing;
            View.Closed += (s, e) =>
            {
                closing = true;
                copiedPages = null;
                revision++;
                resize.Stop();
                if (thumbJobs != null)
                    thumbJobs.Cancel();
            };
            View.PreviewKeyDown += Keys;
            View.DragOver += DragOver;
            View.Drop += Drop;
            View.Loaded += (s, e) =>
            {
                State();
                Schedule();
            };
            Wire("Add", () => Choose(false), "添加图片或 PDF  ·  Ctrl+O");
            Wire("OpenHere", () => Choose(false));
            Wire("Paste", Paste, "粘贴已复制的页面、图片或文件  ·  Ctrl+V");
            Wire("PasteHere", Paste);
            Wire("Export", () => ExportDialog(false, 0), "Ctrl+S");
            Wire("Compress", () => ExportDialog(true, 0), "压缩现有 PDF 或图片");
            Wire("Menu", More);
            Wire("Undo", () => History(false), "Ctrl+Z");
            Wire("Redo", () => History(true), "Ctrl+Shift+Z");
            Wire("Left", () => Rotate(-1), "逆时针 90°  ·  Ctrl+L");
            Wire("Right", () => Rotate(1), "顺时针 90°  ·  Ctrl+R");
            Wire("Crop", Crop, "按当前方向裁剪图片或 PDF 页面");
            Wire("Duplicate", Duplicate, "直接创建副本  ·  Ctrl+D。按 Ctrl+C 可复制页面，稍后粘贴。");
            Wire("Delete", Delete, "Delete");
            Wire("Up", () => Move(-1), "Alt+↑");
            Wire("Down", () => Move(1), "Alt+↓");
            Wire("Pick", () => Choose(true), "指定 PDF 页面和插入位置");
            Wire("Auto", () => Direction(PaperMode.Auto), "跟随内容方向");
            Wire("Portrait", () => Direction(PaperMode.Portrait), "固定纵向 A4");
            Wire("Wide", () => Direction(PaperMode.Landscape), "固定横向 A4");
            Wire("Margin", Margins, "为所选的 A4 页面设置留白");
            Wire("Plus", () => Zoom(1.2));
            Wire("Minus", () => Zoom(1 / 1.2));
            Wire("Fit", () => SetZoom(0));
            Wire("FitWidth", () => SetZoom(-1));
            Wire("Prev", () => Select(Current() - 1));
            Wire("Next", () => Select(Current() + 1));
            Wire("Cancel", () =>
            {
                if (jobs != null)
                {
                    jobs.Cancel();
                    Text("BusyText").Text = "正在结束当前步骤…";
                }
            });
            keep.Click += (s, e) =>
            {
                if (changing)
                    return;
                var ids = Selection();
                var next = Doc.Clone();
                next.Keep = keep.IsChecked == true;
                Commit(next, ids);
            };
            list.SelectionChanged += (s, e) =>
            {
                if (!changing)
                {
                    State();
                    Schedule();
                }
            };
            list.PreviewMouseLeftButtonDown += (s, e) =>
            {
                start = e.GetPosition(list);
                dragIndex = Hit(e.OriginalSource);
            };
            list.PreviewMouseMove += (s, e) =>
            {
                if (dragIndex < 0 || jobs != null || e.LeftButton != MouseButtonState.Pressed)
                    return;
                var dist = e.GetPosition(list) - start;
                if (Math.Abs(dist.Y) < 7 && Math.Abs(dist.X) < 7)
                    return;
                int idx = dragIndex;
                dragIndex = -1;
                var ids = Selection();
                if (!ids.Contains(idx))
                    ids = new[]
                    {
                        idx
                    };
                DragDrop.DoDragDrop(list, new DataObject("PaperDesk.Sheets", String.Join(",", ids)), DragDropEffects.Move);
            };
            list.PreviewMouseRightButtonDown += (s, e) =>
            {
                int n = Hit(e.OriginalSource);
                if (n >= 0 && !Selection().Contains(n))
                    Select(n);
            };
            list.ContextMenuOpening += (s, e) =>
            {
                e.Handled = true;
                Context(list);
            };
            list.ContextMenu = new ContextMenu();
            list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) =>
            {
                if ((e.VerticalChange != 0 || e.ViewportHeightChange != 0) && !changing)
                    Thumbs();
            }));
            Get<TextBox>("Jump").KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    int n;
                    if (Int32.TryParse(Get<TextBox>("Jump").Text, out n) && n >= 1 && n <= Doc.Sheets.Count)
                    {
                        Select(n - 1);
                        list.Focus();
                    }
                    else
                        Say("页码范围为 1 至 " + Doc.Sheets.Count);
                    e.Handled = true;
                }
            };
            scroll.PreviewMouseWheel += (s, e) =>
            {
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                {
                    Zoom(e.Delta > 0 ? 1.2 : 1 / 1.2);
                    e.Handled = true;
                }
            };
            preview.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2)
                {
                    Fullscreen();
                    return;
                }

                panAnchor = e.GetPosition(scroll);
                panOrigin = new Vector(scroll.HorizontalOffset, scroll.VerticalOffset);
                preview.CaptureMouse();
                preview.Cursor = Cursors.SizeAll;
            };
            preview.MouseMove += (s, e) =>
            {
                if (preview.IsMouseCaptured)
                {
                    var delta = e.GetPosition(scroll) - panAnchor;
                    scroll.ScrollToHorizontalOffset(panOrigin.X - delta.X);
                    scroll.ScrollToVerticalOffset(panOrigin.Y - delta.Y);
                }
            };
            preview.MouseLeftButtonUp += (s, e) =>
            {
                preview.ReleaseMouseCapture();
                preview.Cursor = Cursors.Hand;
            };
            resize.Tick += (s, e) =>
            {
                resize.Stop();
                Refresh();
            };
            scroll.SizeChanged += (s, e) => Schedule();
            Theme(0);
            Rebuild(new int[0]);
        }

        void OnClosing(object sender, CancelEventArgs e)
        {
            if (jobs != null)
            {
                jobs.Cancel();
                Say("已请求取消，请在当前操作结束后再次关闭。");
                e.Cancel = true;
                return;
            }

            if (clean != Doc && Doc.Sheets.Count != 0)
            {
                var choice = MessageBox.Show(View, "还有未导出的页面，是否先导出？", "轻页", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (choice == MessageBoxResult.Yes)
                {
                    e.Cancel = true;
                    ExportDialog(false, 0);
                }

                if (choice == MessageBoxResult.Cancel)
                    e.Cancel = true;
            }
        }

        public int Current()
        {
            return list.SelectedIndex;
        }

        public int[] Selection()
        {
            return list.SelectedItems.Cast<Tile>().Select(x => x.Position).OrderBy(x => x).ToArray();
        }

        int Hit(object original)
        {
            var obj = original as DependencyObject;
            if (obj == null)
                return -1;
            var item = ItemsControl.ContainerFromElement(list, obj) as ListBoxItem;
            return item == null ? -1 : list.ItemContainerGenerator.IndexFromContainer(item);
        }

        void DragOver(object sender, DragEventArgs e)
        {
            e.Effects = jobs != null ? DragDropEffects.None : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : e.Data.GetDataPresent("PaperDesk.Sheets") ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        void Drop(object sender, DragEventArgs e)
        {
            if (jobs != null)
                return;
            e.Handled = true;
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                Import((string[])e.Data.GetData(DataFormats.FileDrop), false);
                return;
            }

            if (e.Data.GetDataPresent("PaperDesk.Sheets"))
            {
                int hit = Hit(e.OriginalSource);
                int to = hit < 0 ? Doc.Sheets.Count : hit;
                var where = hit < 0 ? null : list.ItemContainerGenerator.ContainerFromIndex(hit) as ListBoxItem;
                if (where != null && e.GetPosition(where).Y >= where.ActualHeight / 2)
                    to++;
                int[] ids = ((string)e.Data.GetData("PaperDesk.Sheets")).Split(',').Select(Int32.Parse).ToArray();
                Reorder(ids, to);
            }
        }

        public void Reorder(int[] ids, int to)
        {
            var next = Doc.Clone();
            var chosen = ids.Select(i => next.Sheets[i]).ToList();
            foreach (int i in ids.Reverse())
                next.Sheets.RemoveAt(i);
            int startAt = to - ids.Count(i => i < to);
            next.Sheets.InsertRange(startAt, chosen);
            if (!next.Sheets.Select(p => p.Id).SequenceEqual(Doc.Sheets.Select(p => p.Id)))
                Commit(next, Enumerable.Range(startAt, chosen.Count));
        }

        public void Select(int i)
        {
            if (i < 0 || i >= Doc.Sheets.Count)
                return;
            changing = true;
            list.SelectedItems.Clear();
            list.SelectedIndex = i;
            list.ScrollIntoView(list.Items[i]);
            changing = false;
            State();
            Schedule();
        }

        public void Rebuild(IEnumerable<int> selected)
        {
            changing = true;
            try
            {
                if (thumbJobs != null)
                    thumbJobs.Cancel();
                visibleTiles.Clear();
                keep.IsChecked = Doc.Keep;
                var all = new List<Tile>();
                int i = 0;
                foreach (var p in Doc.Sheets)
                {
                    all.Add(new Tile { Position = i++, Sheet = p, Detail = p.Summary(Doc.Keep) });
                }

                list.ItemsSource = all;
                foreach (int n in selected.Distinct())
                    if (n >= 0 && n < all.Count)
                        list.SelectedItems.Add(all[n]);
                if (all.Count > 0 && list.SelectedIndex < 0)
                    list.SelectedIndex = 0;
                if (list.SelectedIndex >= 0)
                    list.ScrollIntoView(list.SelectedItem);
                revision++;
            }
            finally
            {
                changing = false;
            }

            State();
            Schedule();
        }

        void State()
        {
            int[] ids = Selection();
            int i = Current(), n = Doc.Sheets.Count;
            bool any = ids.Length != 0;
            View.Title = (Doc == clean ? "" : "● ") + "轻页 PaperDesk Native";
            Text("Count").Text = n + " 页" + (ids.Length > 1 ? " · 已选 " + ids.Length : "");
            Text("DocTitle").Text = n == 0 ? "" : Doc.Sheets[0].Source.Name + (Doc.Sheets.Any(p => p.Source != Doc.Sheets[0].Source) ? "  等文件" : "");
            Text("Total").Text = "/ " + n;
            Get<TextBox>("Jump").Text = (i + 1).ToString();
            Get<TextBlock>("NoPages").Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
            Get<Border>("Empty").Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
            Get<Border>("Paper").Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            Get<Border>("Footer").Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (full && n == 0)
                Fullscreen();
            Get<Border>("Tools").Visibility = !full && (n > 0 || undo.Count > 0 || redo.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
            if (!any)
            {
                preview.Source = null;
                previewKey = null;
            }
            foreach (string id in new[]
            {
                "Left",
                "Right",
                "Delete",
                "Duplicate",
                "Up",
                "Down",
                "Minus",
                "Plus",
                "Fit",
                "FitWidth"
            }

            )
                Button(id).IsEnabled = any;
            Button("Prev").IsEnabled = i > 0;
            Button("Next").IsEnabled = i >= 0 && i < n - 1;
            Button("Undo").IsEnabled = undo.Count > 0;
            Button("Redo").IsEnabled = redo.Count > 0;
            Button("Crop").IsEnabled = ids.Length == 1;
            Button("Export").IsEnabled = n > 0;
            Button("Compress").IsEnabled = true;
            var eligible = ids.Select(j => Doc.Sheets[j]).Where(p => !p.IsOriginal(Doc.Keep)).ToArray();
            var modes = eligible.Select(p => p.Direction).Distinct().ToArray();
            int k = 0;
            foreach (string id in new[]
            {
                "Auto",
                "Portrait",
                "Wide"
            }

            )
            {
                var b = Button(id);
                b.IsEnabled = eligible.Length > 0;
                bool active = modes.Length == 1 && (int)modes[0] == k++;
                b.SetResourceReference(Control.BackgroundProperty, active ? "Selected" : "ControlFill");
                b.SetResourceReference(Control.ForegroundProperty, active ? "BlueText" : "Ink");
            }

            Button("Margin").IsEnabled = eligible.Length > 0;
            if (any)
                Say(Doc.Sheets[i].Summary(Doc.Keep) + "     ·     选中 " + ids.Length + " 页   ·   拖动缩略图排序，右键查看更多操作");
        }

        void Schedule()
        {
            if (closing)
                return;
            revision++;
            resize.Stop();
            resize.Start();
        }

        public void SetZoom(double value)
        {
            zoom = value;
            Schedule();
        }

        void Zoom(double factor)
        {
            if (Current() < 0)
                return;
            var p = Doc.Sheets[Current()].Paper(Doc.Keep);
            double now = zoom > 0 ? zoom : (preview.ActualWidth > 0 ? preview.ActualWidth / p.Width / 1.333333 : 1);
            SetZoom(Math.Max(.1, Math.Min(5, now * factor)));
        }

        public async void Refresh()
        {
            int v = revision;
            int idx = Current();
            if (closing || idx < 0 || idx >= Doc.Sheets.Count)
                return;
            bool original = Doc.Keep;
            var p = Doc.Sheets[idx];
            var size = p.Paper(original);
            double availableW = Math.Max(100, scroll.ActualWidth - 52), availableH = Math.Max(80, scroll.ActualHeight - 38);
            double scale = zoom > 0 ? zoom * 96 / 72 : zoom < 0 ? availableW / size.Width : Math.Min(availableW / size.Width, availableH / size.Height);
            double w = size.Width * scale, h = size.Height * scale;
            int pixels = (int)Math.Min(3700, Math.Max(80, Math.Max(w, h) * 1.5));
            Text("Scale").Text = Math.Round(scale * 75) + "%";
            var key = p.CacheId(original) + "/" + pixels;
            if (previewKey == key && preview.Source != null)
            {
                preview.Width = w;
                preview.Height = h;
                Thumbs();
                return;
            }
            try
            {
                await renderGate.WaitAsync();
                BitmapSource image;
                try
                {
                    if (v != revision || closing)
                        return;
                    image = await Task.Run(() => Render.SheetView(p, original, pixels));
                }
                finally
                {
                    renderGate.Release();
                }

                if (v != revision || closing)
                    return;
                preview.Width = w;
                preview.Height = h;
                preview.Source = image;
                previewKey = key;
            }
            catch (Exception e)
            {
                if (v == revision)
                {
                    preview.Source = null;
                    Say("预览失败 · " + e.GetBaseException().Message);
                }
            }

            if (!closing)
                Thumbs();
        }

        // Walk only WPF's realized containers, not every page for each scroll event.
        static IEnumerable<Tile> Realized(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                var row = child as ListBoxItem;
                if (row != null)
                {
                    var item = row.Content as Tile;
                    if (item != null)
                        yield return item;
                }
                else
                    foreach (var tile in Realized(child))
                        yield return tile;
            }
        }

        async void Thumbs()
        {
            if (closing || Doc.Sheets.Count == 0)
                return;
            if (thumbJobs != null)
                thumbJobs.Cancel();
            thumbJobs = new CancellationTokenSource();
            var token = thumbJobs.Token;
            bool original = Doc.Keep;
            var items = Realized(list).ToArray();
            // Offscreen tiles used to keep every previously viewed bitmap alive,
            // even after eviction from the thumbnail cache.
            foreach (var old in visibleTiles.Except(items))
                old.Ready(null);
            visibleTiles.Clear();
            visibleTiles.UnionWith(items);
            foreach (var item in items.Where(x => x.Thumbnail == null))
            {
                if (token.IsCancellationRequested || closing)
                    return;
                string key = item.Sheet.CacheId(original);
                BitmapSource bmp;
                try
                {
                    if (!cache.TryGetValue(key, out bmp))
                    {
                        await renderGate.WaitAsync(token);
                        try
                        {
                            if (token.IsCancellationRequested)
                                return;
                            bmp = await Task.Run(() => Render.SheetView(item.Sheet, original, 130));
                        }
                        finally
                        {
                            renderGate.Release();
                        }

                        if (token.IsCancellationRequested || closing)
                            return;
                        cache[key] = bmp;
                        cacheOrder.Enqueue(key);
                        while (cacheOrder.Count > 48)
                            cache.Remove(cacheOrder.Dequeue());
                    }

                    item.Ready(bmp);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    Say("部分缩略图不可用 · " + ex.GetBaseException().Message);
                }
            }
        }

        internal int CachedThumbnails { get { return cache.Count; } }

        void Fullscreen()
        {
            full = !full;
            Get<Border>("Tools").Visibility = full ? Visibility.Collapsed : Visibility.Visible;
            var side = Get<ColumnDefinition>("Sidebar");
            side.MinWidth = full ? 0 : 170;
            side.Width = new GridLength(full ? 0 : 225);
            Schedule();
        }

        internal void Theme(int mode)
        {
            theme = mode;
            object setting = 1;
            try
            {
                setting = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
            }
            catch (System.Security.SecurityException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (IOException)
            {
            }

            themeDark = mode == 2 || mode == 0 && Object.Equals(setting, 0);
            string[] names =
            {
                "Ink",
                "Hint",
                "Frost",
                "Stroke",
                "ControlFill",
                "Hover",
                "Selected",
                "Blue",
                "BlueText"
            };
            string[] dark =
            {
                "#F2F6FC",
                "#B8C7DA",
                "#EC223345",
                "#704B617B",
                "#E2384E65",
                "#405C79",
                "#334F73",
                "#1C66D8",
                "#9ECFFF"
            };
            string[] light =
            {
                "#1C3047",
                "#50667D",
                "#CEFFFFFF",
                "#F0FFFFFF",
                "#C0FFFFFF",
                "#E0EEFC",
                "#D1E6FD",
                "#1B65D9",
                "#1157AC"
            };
            for (int i = 0; i < names.Length; i++)
                View.Resources[names[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString((themeDark ? dark : light)[i]));
            var wash = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            wash.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(themeDark ? "#182A41" : "#E6F1FD"), 0));
            wash.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(themeDark ? "#182E34" : "#E5F6F2"), .48));
            wash.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(themeDark ? "#1A2033" : "#E5EBFB"), 1));
            View.Resources["BackgroundWash"] = wash;
        }
    }
}
