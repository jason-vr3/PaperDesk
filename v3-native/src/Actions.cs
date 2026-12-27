using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PaperDesk
{
    // Only the Windows clipboard change counter is needed for page copies. Source
    // files and cropped-away content are never placed on the system clipboard.
    internal interface IClipboardSource
    {
        uint Sequence { get; }
        string[] Files();
        BitmapSource Image();
    }

    internal sealed class WindowsClipboard : IClipboardSource
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern uint GetClipboardSequenceNumber();

        public uint Sequence { get { return GetClipboardSequenceNumber(); } }
        public string[] Files()
        {
            return Clipboard.ContainsFileDropList() ? Clipboard.GetFileDropList().Cast<string>().ToArray() : null;
        }
        public BitmapSource Image() { return Clipboard.GetImage(); }
    }

    internal sealed partial class Workbench
    {
        readonly IClipboardSource clipboard;
        Sheet[] copiedPages;
        uint copiedAt;

        public void Commit(Project next, IEnumerable<int> indices)
        {
            undo.Add(Doc);
            if (undo.Count > 50)
                undo.RemoveAt(0);
            redo.Clear();
            Doc = next;
            Rebuild(indices);
        }

        public void History(bool forward)
        {
            var source = forward ? redo : undo;
            var dest = forward ? undo : redo;
            if (source.Count == 0)
                return;
            int pos = Current();
            dest.Add(Doc);
            Doc = source[source.Count - 1];
            source.RemoveAt(source.Count - 1);
            Rebuild(new[] { Math.Min(Math.Max(0, pos), Doc.Sheets.Count - 1) });
        }

        void Edit(Action<Sheet> action, bool paper = false)
        {
            var ids = Selection();
            if (ids.Length == 0)
                return;
            var next = Doc.Clone();
            foreach (int i in ids)
                if (!paper || !next.Sheets[i].IsOriginal(next.Keep))
                    action(next.Sheets[i]);
            if (ids.Any(i => next.Sheets[i].CacheId(next.Keep) != Doc.Sheets[i].CacheId(Doc.Keep)))
                Commit(next, ids);
        }

        public void Direction(PaperMode m)
        {
            Edit(p => p.Direction = m, true);
        }

        public void Rotate(int step)
        {
            Edit(p => p.Rotate(step));
        }

        void InsertCopies(IEnumerable<Sheet> pages)
        {
            // Sheet.Copy clones all edit state but shares immutable source bytes.
            // Allocate fresh identities on every paste, including repeated pastes.
            var copies = pages.Select(p => p.Copy(true)).ToList();
            var ids = Selection();
            int start = ids.Length == 0 ? Doc.Sheets.Count : ids.Last() + 1;
            var next = Doc.Clone();
            next.Sheets.InsertRange(start, copies);
            Commit(next, Enumerable.Range(start, copies.Count));
        }

        void CopyPages()
        {
            var ids = Selection();
            if (ids.Length == 0)
            {
                Say("请先选中要复制的页面。");
                return;
            }
            copiedAt = clipboard.Sequence;
            copiedPages = ids.Select(i => Doc.Sheets[i].Copy()).ToArray();
            Say("已复制 " + copiedPages.Length + " 页  ·  在轻页中按 Ctrl+V 粘贴到所选页之后");
        }

        public void Duplicate()
        {
            var ids = Selection();
            if (ids.Length != 0)
                InsertCopies(ids.Select(i => Doc.Sheets[i]));
        }

        public void Delete()
        {
            var ids = Selection();
            if (ids.Length == 0)
                return;
            var next = Doc.Clone();
            foreach (int n in ids.Reverse())
                next.Sheets.RemoveAt(n);
            Commit(next, new[] { Math.Min(ids[0], next.Sheets.Count - 1) });
            if (next.Sheets.Count == 0)
                Say("已移除全部页面，按 Ctrl+Z 可撤销。");
        }

        public void Move(int by)
        {
            var ids = Selection();
            if (ids.Length == 0 || ids[0] + by < 0 || ids.Last() + by >= Doc.Sheets.Count)
                return;
            var next = Doc.Clone();
            foreach (int n in by < 0 ? ids : ids.Reverse())
            {
                var item = next.Sheets[n];
                next.Sheets[n] = next.Sheets[n + by];
                next.Sheets[n + by] = item;
            }

            Commit(next, ids.Select(i => i + by));
        }

        internal void New()
        {
            if (clean != Doc && Doc.Sheets.Count > 0 && !PanelDialog.Confirm(View, "新建文档", "当前有未导出的更改。继续新建将清空页面和撤销历史。", "放弃并新建"))
                return;
            Doc = new Project();
            clean = Doc;
            zoom = 0;
            copiedPages = null;
            cache.Clear();
            cacheOrder.Clear();
            undo.Clear();
            redo.Clear();
            Rebuild(new int[0]);
            Say("已新建空白文档");
        }

        async void Crop()
        {
            int idx = Current();
            if (jobs != null || idx < 0 || Selection().Length != 1)
                return;
            var sheet = Doc.Sheets[idx];
            var ct = Begin("正在准备裁剪…");
            BitmapSource image;
            try
            {
                var source = PresentationSource.FromVisual(View);
                double scale = source == null ? 1 : source.CompositionTarget.TransformToDevice.M11;
                int pixels = (int)Math.Ceiling(1272 * Math.Max(1, scale));
                await renderGate.WaitAsync(ct);
                try
                {
                    image = await Task.Run(() => Render.CropView(sheet, pixels), ct);
                    ct.ThrowIfCancellationRequested();
                }
                finally
                {
                    renderGate.Release();
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                Warn("无法裁剪", ex);
                return;
            }
            finally
            {
                End();
            }
            if (closing || Current() != idx || Selection().Length != 1 || Doc.Sheets[idx] != sheet)
                return;
            System.Drawing.RectangleF rect;
            if (PanelDialog.Crop(View, sheet, image, out rect))
                Edit(p => p.Crop = rect);
        }

        void Margins()
        {
            int i = Current();
            if (i < 0)
                return;
            var d = new PanelDialog(View, "所选页边距", "应用");
            int[] preset =
            {
                0,
                5,
                10
            };
            int start = Array.IndexOf(preset, Doc.Sheets[i].Margin);
            var options = d.Choices("四周等宽，原尺寸 PDF 不调整边距", new[] { "无边距", "窄边距 · 5 mm", "标准边距 · 10 mm", "自定义" }, start < 0 ? 3 : start);
            var val = d.Field("自定义 0–60 mm", Doc.Sheets[i].Margin.ToString());
            val.IsEnabled = options.SelectedIndex == 3;
            options.SelectionChanged += (a, b) => val.IsEnabled = options.SelectedIndex == 3;
            int mm = 0;
            d.Validate = () =>
            {
                if (options.SelectedIndex < 3)
                    mm = preset[options.SelectedIndex];
                else if (!Int32.TryParse(val.Text, out mm) || mm < 0 || mm > 60)
                    throw new ArgumentException("请输入 0 至 60 的整数。");
                return true;
            };
            if (d.Show())
                Edit(p => p.Margin = mm, true);
        }

        void Choose(bool custom)
        {
            var dlg = new OpenFileDialog
            {
                Multiselect = true,
                Title = custom ? "选择需要插入的文件" : "添加 PDF 和图片",
                Filter = "图片和 PDF|*.pdf;*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.gif|PDF|*.pdf|常见图片|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.gif"
            };
            if (dlg.ShowDialog(View) == true)
                Import(dlg.FileNames, custom);
        }

        void Paste()
        {
            try
            {
                if (copiedPages != null)
                {
                    if (copiedAt == clipboard.Sequence)
                    {
                        InsertCopies(copiedPages);
                        return;
                    }
                    // A new external copy supersedes the internal page snapshot.
                    copiedPages = null;
                }
                var files = clipboard.Files();
                if (files != null && files.Length > 0)
                {
                    Import(files, false);
                    return;
                }

                var image = clipboard.Image();
                if (image == null)
                {
                    Say("请先在轻页中复制页面，或复制图片和文件，再按 Ctrl+V。");
                    return;
                }

                using (var ms = new MemoryStream())
                {
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(image));
                    enc.Save(ms);
                    Import(new[] { "粘贴图片.png" }, false, ms.ToArray());
                }
            }
            catch (Exception ex)
            {
                Warn("粘贴失败", ex);
            }
        }

        void Warn(string title, Exception e)
        {
            var root = e.GetBaseException();
            string msg = root is OutOfMemoryException ? "图片过大、格式不支持或可用内存不足。请尝试缩小图片或更换格式。" : root.Message;
            MessageBox.Show(View, msg, title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        CancellationToken Begin(string message)
        {
            jobs = new CancellationTokenSource();
            Text("BusyText").Text = message;
            var b = Get<ProgressBar>("Progress");
            b.Value = 0;
            b.IsIndeterminate = true;
            Get<Border>("Busy").Visibility = Visibility.Visible;
            return jobs.Token;
        }

        void Update(string msg, double amount)
        {
            if (jobs == null || jobs.IsCancellationRequested)
                return;
            Text("BusyText").Text = msg;
            var p = Get<ProgressBar>("Progress");
            p.IsIndeterminate = false;
            p.Value = amount;
        }

        void End()
        {
            Get<Border>("Busy").Visibility = Visibility.Collapsed;
            jobs.Dispose();
            jobs = null;
        }

        public async void Import(string[] paths, bool custom, byte[] clip = null, bool compress = false)
        {
            if (paths.Length == 0 || jobs != null)
                return;
            var ct = Begin("正在打开文件…");
            var added = new List<Sheet>();
            var failures = new List<string>();
            int position = Doc.Sheets.Count;
            try
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    string file = paths[i];
                    Update("打开 " + (i + 1) + " / " + paths.Length + "   " + Path.GetFileName(file), i / (double)paths.Length);
                    try
                    {
                        List<Sheet> incoming = null;
                        byte[] password = null;
                        while (true)
                        {
                            try
                            {
                                incoming = await Task.Run(() => Office.Load(clip == null ? file : null, clip, Path.GetFileName(file), password, ct), ct);
                                break;
                            }
                            catch (iTextSharp.text.exceptions.BadPasswordException)
                            {
                                string pass = PanelDialog.Password(View, Path.GetFileName(file));
                                if (pass == null)
                                    break;
                                password = Encoding.UTF8.GetBytes(pass);
                            }
                        }

                        if (incoming == null)
                            continue;
                        added.AddRange(incoming);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception e)
                    {
                        failures.Add(Path.GetFileName(file) + " — " + e.GetBaseException().Message);
                    }
                }

                ct.ThrowIfCancellationRequested();
                if (added.Count > 0 && custom)
                {
                    var d = new PanelDialog(View, "插入文件", "插入");
                    var range = d.Field("所选文件共 " + added.Count + " 页，留空全部插入，也可填 1,3-5", "");
                    var where = d.Choices("插入位置", new[] { "当前页之前", "当前页之后", "文档末尾", "指定页之前" }, Current() < 0 ? 2 : 1);
                    var page = d.Field("指定页码", (Current() + 1).ToString());
                    page.IsEnabled = false;
                    where.SelectionChanged += (s, e) => page.IsEnabled = where.SelectedIndex == 3;
                    d.Validate = () =>
                    {
                        var selection = Office.Range(range.Text, added.Count);
                        if (where.SelectedIndex == 0)
                            position = Math.Max(Current(), 0);
                        if (where.SelectedIndex == 1)
                            position = Math.Max(Current() + 1, 0);
                        if (where.SelectedIndex == 2)
                            position = Doc.Sheets.Count;
                        if (where.SelectedIndex == 3)
                        {
                            int at;
                            if (!Int32.TryParse(page.Text, out at) || at < 1 || at > Doc.Sheets.Count + 1)
                                throw new ArgumentException("插入页码超出范围。");
                            position = at - 1;
                        }

                        added = selection.Select(n => added[n]).ToList();
                        return true;
                    };
                    if (!d.Show())
                        return;
                }

                if (added.Count > 0)
                {
                    var next = Doc.Clone();
                    if (compress && next.Sheets.Count == 0)
                        next.Keep = true;
                    next.Sheets.InsertRange(position, added);
                    Commit(next, new[] { position });
                    Say("已添加 " + added.Count + " 页  ·  可拖动排序或 Ctrl 多选");
                }

                if (failures.Count != 0)
                    MessageBox.Show(View, String.Join("\n", failures.Take(10)), "以下文件未能添加", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (OperationCanceledException)
            {
                Say("已取消导入。");
            }
            catch (Exception e)
            {
                Warn("导入失败", e);
            }
            finally
            {
                End();
            }

            if (compress && added.Count > 0 && !ct.IsCancellationRequested)
                ExportDialog(true, 0);
        }

        public async void ExportDialog(bool compress, int scope)
        {
            if (jobs != null)
                return;
            if (Doc.Sheets.Count == 0)
            {
                if (compress)
                {
                    var pick = new OpenFileDialog
                    {
                        Title = "选择要压缩的 PDF",
                        Filter = "PDF 文件|*.pdf"
                    };
                    if (pick.ShowDialog(View) == true)
                        Import(pick.FileNames, false, null, true);
                }

                return;
            }

            var d = new PanelDialog(View, compress ? "压缩 PDF" : "导出 PDF", "选择保存位置", 465);
            var ids = Selection();
            int total = Doc.Sheets.Count;
            long bytes = Doc.Sheets.Select(s => s.Source).Distinct().Sum(x => (long)x.Bytes.Length);
            d.Note("共 " + total + " 页    ·    素材约 " + Office.Length(bytes) + "    ·    已选 " + ids.Length + " 页");
            var pages = d.Choices("导出范围", new[] { "全部页面", "仅选中页面", "指定页码" }, scope);
            var range = d.Field("", String.Join(",", ids.Select(i => i + 1)));
            range.Visibility = scope == 2 ? Visibility.Visible : Visibility.Collapsed;
            pages.SelectionChanged += (a, b) => range.Visibility = pages.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
            var quality = d.Choices("体积与清晰度", new[] { "原始清晰度 · 无损结构优化", "办公质量 · 约 150 DPI / 80%", "小文件 · 约 80 DPI / 50%", "自定义图片质量", "按目标大小尝试压缩" }, compress ? 1 : 0);
            var settings = new StackPanel();
            d.Panel.Children.Add(settings);
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            settings.Children.Add(row);
            var dpi = new TextBox
            {
                Width = 70,
                Text = "150"
            };
            var q = new TextBox
            {
                Width = 70,
                Text = "80"
            };
            row.Children.Add(new TextBlock { Text = "DPI  ", VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(dpi);
            row.Children.Add(new TextBlock { Text = "     质量 %  ", VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(q);
            var targetRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 4, 0, 4)
            };
            var target = new TextBox
            {
                Text = "5",
                Width = 72
            };
            targetRow.Children.Add(target);
            targetRow.Children.Add(new TextBlock { Text = "  MB    ", VerticalAlignment = VerticalAlignment.Center });
            foreach (string v in new[]
            {
                "1",
                "2",
                "5",
                "10"
            }

            )
            {
                string n = v;
                var b = new Button
                {
                    Content = v + " MB",
                    Padding = new Thickness(8, 4, 8, 4)
                };
                b.Click += (s, e) => target.Text = n;
                targetRow.Children.Add(b);
            }

            d.Panel.Children.Add(targetRow);
            Action update = () =>
            {
                settings.Visibility = quality.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
                targetRow.Visibility = quality.SelectedIndex == 4 ? Visibility.Visible : Visibility.Collapsed;
            };
            quality.SelectionChanged += (a, b) => update();
            update();
            d.Note("保留文字和矢量。小文件优先体积，请核对小字和印章。纯文字、已压缩的文档可能变化不明显，无法保证达到目标。另存的 PDF 不加密，交互功能、书签及数字签名会移除。");
            List<int> selected = null;
            Profile profile = null;
            d.Validate = () =>
            {
                selected = pages.SelectedIndex == 1 ? ids.ToList() : pages.SelectedIndex == 2 ? Office.Range(range.Text, total) : Enumerable.Range(0, total).ToList();
                if (selected.Count == 0)
                    throw new ArgumentException("请先选中页面。");
                if (quality.SelectedIndex == 0)
                    profile = new Profile();
                if (quality.SelectedIndex == 1)
                    profile = Profile.OfficeQuality;
                if (quality.SelectedIndex == 2)
                    profile = Profile.SmallFile;
                if (quality.SelectedIndex == 3)
                {
                    int dv, qv;
                    if (!Int32.TryParse(dpi.Text, out dv) || dv < 50 || dv > 600 || !Int32.TryParse(q.Text, out qv) || qv < 10 || qv > 100)
                        throw new ArgumentException("DPI 范围 50–600，清晰度范围 10–100。");
                    profile = new Profile(dv, qv);
                }

                if (quality.SelectedIndex == 4)
                {
                    double mb;
                    if (!Double.TryParse(target.Text, out mb) || Double.IsNaN(mb) || mb < .05 || mb > 10000)
                        throw new ArgumentException("目标体积可设为 0.05–10000 MB。");
                    profile = new Profile(0, 85, (long)(mb * 1048576));
                }

                return true;
            };
            if (!d.Show())
                return;
            var list = selected.Select(i => Doc.Sheets[i]).ToList();
            bool all = selected.SequenceEqual(Enumerable.Range(0, total));
            bool preserve = Doc.Keep;
            string baseName = Doc.Sheets.All(s => s.Source == Doc.Sheets[0].Source) ? Path.GetFileNameWithoutExtension(Doc.Sheets[0].Source.Name) : "合并文档";
            string suffix = !all ? "_提取" : quality.SelectedIndex == 0 ? "_整理" : "_压缩";
            var save = new SaveFileDialog
            {
                Filter = "PDF 文档|*.pdf",
                DefaultExt = ".pdf",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = baseName + suffix + ".pdf"
            };
            if (save.ShowDialog(View) != true)
                return;
            string path = save.FileName;
            if (Doc.Sheets.Any(p => p.Source.Path != null && String.Equals(Path.GetFullPath(p.Source.Path), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) && !PanelDialog.Confirm(View, "覆盖原文件", "选择的位置是已导入的原文件。保存后可能丢失原有签名和交互内容。继续覆盖？", "确认覆盖"))
                return;
            var ct = Begin("正在准备导出…");
            var reporter = new Progress<Tuple<string, double>>(x =>
            {
                if (!ct.IsCancellationRequested)
                    Update(x.Item1, x.Item2);
            }) as IProgress<Tuple<string, double>>;
            long result = 0;
            try
            {
                result = await Task.Run(() => Exporter.Save(path, list, preserve, profile, ct, (message, fraction) => reporter.Report(Tuple.Create(message, fraction))), ct);
                if (all)
                    clean = Doc;
                State();
                Say("已保存 " + list.Count + " 页，" + Office.Length(result) + "  ·  " + path);
            }
            catch (OperationCanceledException)
            {
                Say("已取消，目标文件未替换。");
                return;
            }
            catch (Exception e)
            {
                Warn("导出失败", e);
                return;
            }
            finally
            {
                End();
            }

            var done = new PanelDialog(View, "已保存 " + list.Count + " 页", "完成", 455);
            done.No.Visibility = Visibility.Collapsed;
            done.Note(Path.GetFileName(path) + "\n导出文件 " + Office.Length(result) + (profile.Target > 0 ? (result > profile.Target ? "   ·   未达到目标，已保存最小结果" : "   ·   已达到目标") : ""));
            if (all && Doc.Sheets.Count == Doc.Sheets.Select(p => p.Source).Distinct().Sum(s => s.Count))
                done.Note("素材合计 " + Office.Length(bytes) + "    →    " + Office.Length(result) + (result >= bytes ? "（未缩小）" : "    ·    减少 " + (100.0 * (bytes - result) / bytes).ToString("0.#") + "%"));
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            foreach (string caption in new[]
            {
                "打开文件",
                "打开文件夹"
            }

            )
            {
                var btn = new Button
                {
                    Content = caption
                };
                btn.Click += (s, e) =>
                {
                    try
                    {
                        Open(caption == "打开文件" ? path : Path.GetDirectoryName(path));
                    }
                    catch (Exception ex)
                    {
                        Warn("打开失败", ex);
                    }
                };
                buttons.Children.Add(btn);
            }

            done.Panel.Children.Add(buttons);
            done.Show();
        }

        static void Open(string path)
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        void AddItem(ContextMenu m, string title, Action a, bool enabled = true)
        {
            var item = new MenuItem
            {
                Header = title,
                IsEnabled = enabled,
                Padding = new Thickness(10, 5, 10, 5)
            };
            item.Click += (s, e) => a();
            m.Items.Add(item);
        }

        void More()
        {
            var mMenu = new ContextMenu
            {
                PlacementTarget = Button("Menu"),
                Placement = PlacementMode.Bottom
            };
            AddItem(mMenu, "新建文档     Ctrl+N", New);
            AddItem(mMenu, "提取选中页面", () => ExportDialog(false, 1), Current() >= 0);
            AddItem(mMenu, "指定页码导出", () => ExportDialog(false, 2), Current() >= 0);
            AddItem(mMenu, "实际大小     Ctrl+1", () => SetZoom(1), Current() >= 0);
            mMenu.Items.Add(new Separator());
            int k = 0;
            foreach (string txt in new[]
            {
                "跟随系统",
                "浅色外观",
                "深色外观"
            }

            )
            {
                int t = k++;
                AddItem(mMenu, (t == theme ? "✓  " : "     ") + txt, () => Theme(t));
            }

            mMenu.Items.Add(new Separator());
            AddItem(mMenu, "运行环境检查", () => MessageBox.Show(View, Program.Diagnosis(), "环境检查"));
            AddItem(mMenu, "关于轻页", () => MessageBox.Show(View, "轻页 PaperDesk Native v3.0-beta.3\n作者 jason-vr3 · AI 辅助开发（OpenAI Codex）\nhttps://github.com/jason-vr3/PaperDesk\n\n本机离线处理 · AGPL v3 · 不提供担保\nPDFium / iTextSharp 5.5.13.7 / Bouncy Castle\n© 1998–2026 iText Group NV，组件许可见 licenses。\n\n复制所选页 Ctrl+C，粘贴 Ctrl+V，直接创建副本 Ctrl+D。\n全选 Ctrl+A，旋转 Ctrl+L/R。\n按 Home / End 首末页，双击预览收起或恢复侧栏。", "关于轻页"));
            mMenu.IsOpen = true;
        }

        void Context(FrameworkElement source)
        {
            if (jobs != null)
                return;
            var menu = new ContextMenu
            {
                PlacementTarget = source,
                Placement = PlacementMode.MousePoint
            };
            bool any = Current() >= 0;
            AddItem(menu, "插入文件…", () => Choose(true));
            AddItem(menu, "复制页面     Ctrl+C", CopyPages, any);
            AddItem(menu, "粘贴     Ctrl+V", Paste);
            AddItem(menu, "直接创建副本     Ctrl+D", Duplicate, any);
            AddItem(menu, "删除页面     Delete", Delete, any);
            AddItem(menu, "逆时针旋转 90°", () => Rotate(-1), any);
            AddItem(menu, "顺时针旋转 90°", () => Rotate(1), any);
            AddItem(menu, "裁剪页面", Crop, Button("Crop").IsEnabled);
            AddItem(menu, "提取所选页面…", () => ExportDialog(false, 1), any);
            AddItem(menu, "全选页面     Ctrl+A", () => list.SelectAll(), Doc.Sheets.Count > 0);
            menu.IsOpen = true;
        }

        internal bool PageShortcut(Key key, ModifierKeys modifiers, IInputElement focus)
        {
            if (modifiers != ModifierKeys.Control || focus is TextBoxBase || focus is PasswordBox || jobs != null)
                return false;
            switch (key)
            {
                case Key.C: CopyPages(); break;
                case Key.V: Paste(); break;
                case Key.D: Duplicate(); break;
                default: return false;
            }
            return true;
        }

        void Keys(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (jobs != null)
            {
                if (key == Key.Escape)
                    jobs.Cancel();
                e.Handled = true;
                return;
            }

            var focus = Keyboard.FocusedElement;
            if (PageShortcut(key, Keyboard.Modifiers, focus))
            {
                e.Handled = true;
                return;
            }
            if (focus is TextBoxBase || focus is PasswordBox)
                return;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (ctrl)
            {
                switch (key)
                {
                    case Key.O:
                        Choose(false);
                        break;
                    case Key.S:
                        ExportDialog(false, 0);
                        break;
                    case Key.N:
                        New();
                        break;
                    case Key.Z:
                        History(shift);
                        break;
                    case Key.Y:
                        History(true);
                        break;
                    case Key.L:
                        Rotate(-1);
                        break;
                    case Key.R:
                        Rotate(1);
                        break;
                    case Key.A:
                        list.SelectAll();
                        break;
                    case Key.D0:
                        SetZoom(0);
                        break;
                    case Key.D1:
                        SetZoom(1);
                        break;
                    case Key.OemPlus:
                    case Key.Add:
                        Zoom(1.2);
                        break;
                    case Key.OemMinus:
                    case Key.Subtract:
                        Zoom(1 / 1.2);
                        break;
                    default:
                        return;
                }
            }
            else if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0)
            {
                if (key == Key.Up)
                    Move(-1);
                else if (key == Key.Down)
                    Move(1);
                else
                    return;
            }
            else
            {
                switch (key)
                {
                    case Key.Home:
                        Select(0);
                        break;
                    case Key.End:
                        Select(Doc.Sheets.Count - 1);
                        break;
                    case Key.PageUp:
                        Select(Current() - 1);
                        break;
                    case Key.PageDown:
                        Select(Current() + 1);
                        break;
                    case Key.Delete:
                        Delete();
                        break;
                    case Key.Escape:
                        if (full)
                            Fullscreen();
                        break;
                    default:
                        return;
                }
            }

            e.Handled = true;
        }
    }
}
