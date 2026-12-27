using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Input;
using System.Collections.Generic;
using iTextSharp.text.pdf;
using iTextSharp.text.pdf.parser;
using Path = System.IO.Path;
using D = System.Drawing;
using IT = iTextSharp.text;

namespace PaperDesk
{
    internal static class SelfCheck
    {
        static readonly StringBuilder log = new StringBuilder();
        static int count;
        static void Check(bool ok, string label)
        {
            if (!ok)
                throw new InvalidDataException("FAILED: " + label + "\n" + log.ToString());
            log.AppendLine("PASS  " + label);
            count++;
        }

        static byte[] Document(int pages, byte[] bitmap, bool encrypt = false)
        {
            using (var ms = new MemoryStream())
            {
                using (var d = new IT.Document(new IT.Rectangle(0, 0, 500, 700)))
                {
                    var w = PdfWriter.GetInstance(d, ms);
                    w.CloseStream = false;
                    if (encrypt)
                        w.SetEncryption(Encoding.ASCII.GetBytes("read"), Encoding.ASCII.GetBytes("modify"), PdfWriter.ALLOW_PRINTING, PdfWriter.ENCRYPTION_AES_128);
                    d.Open();
                    var font = BaseFont.CreateFont(BaseFont.HELVETICA, BaseFont.WINANSI, false);
                    for (int n = 1; n <= pages; n++)
                    {
                        d.NewPage();
                        var c = w.DirectContent;
                        c.SetColorFill(new IT.BaseColor(25, 117, 218));
                        c.Rectangle(40, 614, 420, 48);
                        c.Fill();
                        c.BeginText();
                        c.SetFontAndSize(font, 19);
                        c.SetColorFill(IT.BaseColor.WHITE);
                        c.SetTextMatrix(53, 629);
                        c.ShowText("PAPERDESK   |   Office report   /   " + n);
                        c.EndText();
                        c.BeginText();
                        c.SetFontAndSize(font, 12);
                        c.SetColorFill(new IT.BaseColor(28, 51, 77));
                        c.SetTextMatrix(40, 574);
                        c.ShowText("Searchable page " + n + "  -  Quarterly summary");
                        c.EndText();
                        c.SetColorFill(new IT.BaseColor(224, 233, 245));
                        for (int i = 0; i < 8; i++)
                        {
                            c.Rectangle(40, 547 - i * 30, 420, 1);
                            c.Fill();
                        }

                        c.SetColorFill(new IT.BaseColor(204, 227, 249));
                        c.Rectangle(40, 80, 420, 170);
                        c.Fill();
                        c.SetColorFill(new IT.BaseColor(235, 47, 35));
                        c.Rectangle(24, 663, 16, 18);
                        c.Fill();
                        c.SetColorFill(new IT.BaseColor(0, 74, 227));
                        c.Rectangle(432, 20, 33, 16);
                        c.Fill();
                        if (n == 2 && bitmap != null)
                            c.AddImage(IT.Image.GetInstance(bitmap), 410, 0, 0, 280, 45, 140);
                    }

                    d.Close();
                }

                if (encrypt)
                    return ms.ToArray();
                using (var input = new PdfReader(ms.ToArray()))
                using (var output = new MemoryStream())
                {
                    using (var stamp = new PdfStamper(input, output))
                    {
                        if (pages >= 2)
                            input.GetPageN(2).Put(PdfName.ROTATE, new PdfNumber(90));
                        if (pages >= 3)
                            input.GetPageN(3).Put(PdfName.CROPBOX, new PdfArray(new float[] { 10, 15, 480, 690 }));
                    }

                    return output.ToArray();
                }
            }
        }

        static byte[] Pattern()
        {
            using (var ms = new MemoryStream())
            using (var img = new D.Bitmap(1920, 1280, D.Imaging.PixelFormat.Format24bppRgb))
            {
                var random = new Random(21);
                byte[] pixels = new byte[1920 * 1280 * 3];
                random.NextBytes(pixels);
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = (byte)(pixels[i] % 24 + 215);
                var bits = img.LockBits(new D.Rectangle(0, 0, img.Width, img.Height), D.Imaging.ImageLockMode.WriteOnly, D.Imaging.PixelFormat.Format24bppRgb);
                System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length);
                img.UnlockBits(bits);
                using (var g = D.Graphics.FromImage(img))
                {
                    g.FillRectangle(D.Brushes.SteelBlue, 190, 100, 1540, 100);
                    g.FillRectangle(D.Brushes.Coral, 200, 300, 500, 780);
                    g.FillRectangle(D.Brushes.SeaGreen, 880, 340, 800, 630);
                }

                img.Save(ms, D.Imaging.ImageFormat.Png);
                return ms.ToArray();
            }
        }

        static void Pump(int ms)
        {
            var frame = new DispatcherFrame();
            var t = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(ms)
            };
            t.Tick += (s, e) =>
            {
                t.Stop();
                frame.Continue = false;
            };
            t.Start();
            Dispatcher.PushFrame(frame);
        }

        static void WaitForWorkspace(Window win)
        {
            var list = (ListBox)win.FindName("Pages");
            var preview = (Image)win.FindName("Preview");
            var timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < 15000)
            {
                Pump(120);
                var shown = list.Items.Cast<Tile>().Where(t => list.ItemContainerGenerator.ContainerFromIndex(t.Position) != null).ToList();
                if (preview.Source != null && shown.Count > 0 && shown.All(t => t.Thumbnail != null))
                {
                    Pump(100);
                    return;
                }
            }
            throw new TimeoutException("Failed to render all visible thumbnails");
        }

        static void Capture(Window win, string path)
        {
            win.UpdateLayout();
            var content = (FrameworkElement)win.Content;
            var image = new RenderTargetBitmap((int)content.ActualWidth + 32, (int)content.ActualHeight + 18, 96, 96, PixelFormats.Pbgra32);
            image.Render(win);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(image));
            using (var f = File.Create(path))
                enc.Save(f);
        }

        static D.Color Pixel(BitmapSource image, int x, int y)
        {
            var src = image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            var data = new byte[4];
            src.CopyPixels(new Int32Rect(x, y, 1, 1), data, 4, 0);
            return D.Color.FromArgb(data[3], data[2], data[1], data[0]);
        }

        static bool IsRed(D.Color color)
        {
            return color.R > 185 && color.G < 110 && color.B < 110;
        }

        static bool Near(D.RectangleF x, D.RectangleF y)
        {
            return Math.Abs(x.X - y.X) < .00001 && Math.Abs(x.Y - y.Y) < .00001 &&
                   Math.Abs(x.Width - y.Width) < .00001 && Math.Abs(x.Height - y.Height) < .00001;
        }

        static void CheckCrops(string dir, List<Sheet> pages)
        {
            var ct = CancellationToken.None;
            Sheet photo;
            using (var ms = new MemoryStream())
            using (var bitmap = new D.Bitmap(470, 675))
            {
                using (var g = D.Graphics.FromImage(bitmap))
                {
                    g.Clear(D.Color.SteelBlue);
                    g.FillRectangle(D.Brushes.Red, 14, 9, 16, 18);
                }
                bitmap.SetResolution(72, 72);
                bitmap.Save(ms, D.Imaging.ImageFormat.Png);
                photo = Office.Load(null, ms.ToArray(), "test.png", null, ct).Single();
            }
            using (var bitmap = Office.CropBitmap(photo, true))
                Check(IsRed(bitmap.GetPixel(22, 18)) && !IsRed(bitmap.GetPixel(44, 36)), "source pixels independent of screen and image DPI");
            var variants = new List<Sheet>();
            // Third PDF page has a nonzero CropBox origin. Second has /Rotate 90.
            foreach (var source in new[] { photo, pages[2], pages[1] })
            {
                for (int turn = 0; turn < 4; turn++)
                {
                    var p = source.Copy(true);
                    p.Rotate(turn);
                    int total = (turn + (source == pages[1] ? 1 : 0)) % 4;
                    bool left = total == 0 || total == 3, top = total == 0 || total == 1;
                    var view = new D.RectangleF(left ? .01f : .69f, top ? .005f : .595f, .30f, .40f);
                    p.Crop = Sheet.TurnBox(view, -p.Turn);
                    var previous = p.Crop;
                    var full = Render.CropView(p, 700);
                    int mx = source == pages[1] ? 32 : 22, my = source == pages[1] ? 28 : 18;
                    if ((total & 1) != 0) { int tmp = mx; mx = my; my = tmp; }
                    if (source != pages[1] && p.Source.Pdf)
                    {
                        mx = (int)Math.Round(mx * 700.0 / 675.0);
                        my = (int)Math.Round(my * 700.0 / 675.0);
                    }
                    if (!left) mx = full.PixelWidth - mx;
                    if (!top) my = full.PixelHeight - my;
                    Check(Near(p.ViewCrop, view) && IsRed(Pixel(full, mx, my)),
                          "reopen crop in rotated orientation " + source.Source.Name + "/" + p.Number + " at " + turn * 90);
                    p.Rotate(-1);
                    p.Rotate(1);
                    Check(p.Crop == previous && Near(p.ViewCrop, view), "rotation preserves original crop coordinates");
                    p.Margin = 10;
                    p.Direction = PaperMode.Portrait;
                    variants.Add(p);
                }
            }

            foreach (bool keep in new[] { true, false })
            {
                string path = Path.Combine(dir, keep ? "cropped-original.pdf" : "cropped-a4.pdf");
                Exporter.Save(path, variants, keep, new Profile(), ct, (a, b) => { });
                var result = Office.Load(path, null, null, null, ct);
                for (int i = 0; i < variants.Count; i++)
                {
                    var sheet = variants[i];
                    var box = sheet.Placement(keep);
                    var size = sheet.Paper(keep);
                    var a = Render.SheetView(sheet, keep, 720);
                    var b = Render.SheetView(result[i], true, 720);
                    var c = sheet.ViewCrop;
                    bool original = i >= 8;
                    int turn = (sheet.Turn + (original ? 1 : 0)) % 4;
                    double x = original ? 32.0 / 500 : 22.0 / 470;
                    double y = original ? 28.0 / 700 : 18.0 / 675;
                    if ((turn & 1) != 0) { double tmp = x; x = y; y = tmp; }
                    if (turn == 1 || turn == 2) x = 1 - x;
                    if (turn >= 2) y = 1 - y;
                    int px = (int)((box.X + (x - c.X) / c.Width * box.Width) / size.Width * a.PixelWidth);
                    int py = (int)((box.Y + (y - c.Y) / c.Height * box.Height) / size.Height * a.PixelHeight);
                    bool margins = sheet.IsOriginal(keep) || (Pixel(a, 4, 4).ToArgb() == D.Color.White.ToArgb() && Pixel(b, 4, 4).ToArgb() == D.Color.White.ToArgb());
                    Check(margins && IsRed(Pixel(a, px, py)) && IsRed(Pixel(b, px, py)), "cropped preview and exported marker " + i + " keep=" + keep);
                }
            }
        }

        sealed class FakeClipboard : IClipboardSource
        {
            public uint Sequence { get; set; }
            public BitmapSource Picture;
            public string[] Paths;
            public int Reads;
            public string[] Files() { Reads++; return Paths; }
            public BitmapSource Image() { Reads++; return Picture; }
        }

        static void WaitForImport(Window win)
        {
            var wait = Stopwatch.StartNew();
            while (((Border)win.FindName("Busy")).Visibility == Visibility.Visible && wait.ElapsedMilliseconds < 15000)
                Pump(60);
        }

        static void CheckPageCopies(Workbench desk, FakeClipboard clip, Project original, string dir)
        {
            var project = original.Clone();
            var pdf = project.Sheets[1];
            var picture = project.Sheets[3];
            pdf.Rotate(1);
            // Keep the search line inside the visible crop even after the source's
            // built-in /Rotate and the subsequent user rotation.
            pdf.Crop = new D.RectangleF(.44f, .03f, .52f, .88f);
            pdf.Direction = PaperMode.Landscape;
            pdf.Margin = 17;
            picture.Rotate(-1);
            picture.Crop = new D.RectangleF(.14f, .19f, .67f, .36f);
            picture.Direction = PaperMode.Portrait;
            picture.Margin = 11;
            desk.Commit(project, new[] { 3, 1 });
            var viewport = (ListBox)desk.View.FindName("Pages");
            var jump = (TextBox)desk.View.FindName("Jump");
            Func<Key, bool> ctrl = k => desk.PageShortcut(k, ModifierKeys.Control, viewport);
            Check(ctrl(Key.C) && desk.Doc == project && clip.Reads == 0, "Ctrl+C snapshots pages in document order without reading clipboard contents");
            Check(!desk.PageShortcut(Key.C, ModifierKeys.Control, jump) &&
                  !desk.PageShortcut(Key.V, ModifierKeys.Control, jump) &&
                  !desk.PageShortcut(Key.V, ModifierKeys.Control, new PasswordBox()) &&
                  !desk.PageShortcut(Key.C, ModifierKeys.Control | ModifierKeys.Alt, viewport),
                  "editor shortcuts and unrelated modifier chords pass through");
            desk.Rotate(1);
            desk.Direction(PaperMode.Auto);
            desk.Select(0);
            var before = desk.Doc;
            Check(ctrl(Key.V) && desk.Doc.Sheets.Count == 6 && desk.Selection().SequenceEqual(new[] { 1, 2 }),
                  "Ctrl+V inserts after destination and selects the pasted range");
            var pasted = desk.Doc;
            Check(pasted.Sheets[1].CacheId(false) == pdf.CacheId(false) &&
                  pasted.Sheets[2].CacheId(false) == picture.CacheId(false) &&
                  pasted.Sheets[1].Id != pdf.Id && pasted.Sheets[2].Id != picture.Id &&
                  pasted.Sheets[1].Source == pdf.Source && pasted.Sheets[2].Source == picture.Source,
                  "PDF and image retain crop, turns, margin, paper, source and unique identities");
            desk.History(false);
            Check(desk.Doc == before, "one undo removes a multi-page paste");
            desk.History(true);
            Check(desk.Doc == pasted, "redo restores the entire paste");
            desk.Rebuild(new[] { 1, 2 });
            desk.Rotate(1);
            Check(desk.Doc.Sheets[1].Turn != pdf.Turn && pdf.Turn == 1 && pasted.Sheets[1].Turn == 1 &&
                  desk.Doc.Sheets[2].Turn != picture.Turn && picture.Turn == 3 && pasted.Sheets[2].Turn == 3,
                  "editing a pasted page leaves snapshot and history unchanged");
            desk.Button("Duplicate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(desk.Doc.Sheets.Count == 8 && desk.Doc.Sheets[3].CacheId(false) == desk.Doc.Sheets[1].CacheId(false) &&
                  desk.Doc.Sheets[4].CacheId(false) == desk.Doc.Sheets[2].CacheId(false), "toolbar creates edited copies immediately");
            Check(ctrl(Key.D) && desk.Doc.Sheets.Count == 10 && desk.Doc.Sheets[5].CacheId(false) == desk.Doc.Sheets[1].CacheId(false),
                  "Ctrl+D duplicates directly");
            desk.Button("Paste").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(desk.Doc.Sheets.Count == 12 && desk.Doc.Sheets[7].CacheId(false) == pdf.CacheId(false) &&
                  desk.Doc.Sheets[8].CacheId(false) == picture.CacheId(false) &&
                  desk.Doc.Sheets.Select(p => p.Id).Distinct().Count() == 12 && clip.Reads == 0,
                  "toolbar paste repeats the saved snapshot independently of Ctrl+D and later edits");
            desk.Rebuild(Enumerable.Range(0, 12));
            desk.Delete();
            Check(ctrl(Key.V) && desk.Doc.Sheets.Count == 2 && desk.Doc.Sheets[0].CacheId(false) == pdf.CacheId(false),
                  "clipboard pages remain available after deleting the source");
            var path = Path.Combine(dir, "page-copies.pdf");
            Exporter.Save(path, desk.Doc.Sheets, false, new Profile(), CancellationToken.None, (a, b) => { });
            using (var reader = new PdfReader(path))
                Check(reader.NumberOfPages == 2 && reader.GetPageSize(1).Width > 800 && reader.GetPageSize(2).Width < 600 &&
                      PdfTextExtractor.GetTextFromPage(reader, 1).Contains("Searchable page 2"),
                      "pasted pages export in order with fixed paper and searchable PDF text");
            clip.Sequence++;
            clip.Picture = Render.CropView(picture, 180);
            ctrl(Key.V);
            WaitForImport(desk.View);
            Check(desk.Doc.Sheets.Count == 3 && desk.Doc.Sheets.Last().Source.Name == "粘贴图片.png" &&
                  desk.Doc.Sheets.Last().Width == clip.Picture.PixelWidth && clip.Reads == 2,
                  "external image supersedes internal snapshot and appends");
            ctrl(Key.C);
            clip.Sequence++;
            clip.Paths = new[] { Path.Combine(dir, "input.pdf") };
            ctrl(Key.V);
            WaitForImport(desk.View);
            Check(desk.Doc.Sheets.Count == 6 && desk.Doc.Sheets.Last().Source.Name == "input.pdf" && clip.Reads == 3,
                  "external file list supersedes internal pages and image");
            ctrl(Key.C);
            clip.Sequence++;
            clip.Paths = null;
            clip.Picture = null;
            ctrl(Key.V);
            Check(desk.Doc.Sheets.Count == 6 && clip.Reads == 5, "unrelated clipboard change cannot paste stale pages");
            ctrl(Key.C);
            desk.Rebuild(Enumerable.Range(0, 6));
            desk.Delete();
            desk.New();
            ctrl(Key.V);
            Check(desk.Doc.Sheets.Count == 0 && clip.Reads == 7, "new document releases the page snapshot");
        }

        public static int Run(string dir)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "report.txt"), "Self-check in progress. A missing final result indicates interruption.", Encoding.UTF8);
            // The hidden test window does not run Application.Run. Marshal awaited operations
            // to its dispatcher just as normal routed input events are marshalled in production.
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var watch = Stopwatch.StartNew();
            var app = new Application();
            var clipboard = new FakeClipboard();
            var desk = new Workbench(clipboard);
            var win = desk.View;
            win.ShowActivated = false;
            win.ShowInTaskbar = false;
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            win.Left = -20000;
            win.Top = -20000;
            win.Width = 1160;
            win.Height = 790;
            win.Show();
            win.UpdateLayout();
            log.AppendLine("First layout in self-check process: " + watch.ElapsedMilliseconds + " ms, not cold-start time.");
            desk.Theme(1);
            Pump(180);
            Capture(win, Path.Combine(dir, "empty.png"));
            Check(win.IsLoaded && desk.Current() < 0, "WPF shell and empty workspace");
            var version = (TextBlock)win.FindName("Version");
            Check(version.IsVisible && version.Text.Contains("v3.0-beta.3"), "home corner version visible");
            Check(Program.Diagnosis().Contains("加载成功"), "native renderer loads");
            var pattern = Pattern();
            var pdf = Document(3, pattern);
            var ct = CancellationToken.None;
            File.WriteAllBytes(Path.Combine(dir, "input.pdf"), pdf);
            var pages = Office.Load(null, pdf, "季度报告.pdf", null, ct);
            var image = Office.Load(null, pattern, "附件图片.png", null, ct).Single();
            Check(pages.Count == 3 && pages[0].Width == 500 && pages[1].Width == 700 && pages[2].Width == 470, "PDF page rotation and crop box");
            Check(image.DisplayWidth == 1920 && image.Paper(false).Width > image.Paper(false).Height, "landscape image normalization");
            Check(Office.Range("3,1-2,1", 3).SequenceEqual(new[] { 2, 0, 1 }), "page selection and deduplication");
            bool invalid = false;
            try
            {
                Office.Range("1-9999999", 3);
            }
            catch (ArgumentException)
            {
                invalid = true;
            }

            Check(invalid, "reject invalid page range");
            bool denied = false;
            var protectedPdf = Document(1, null, true);
            try
            {
                Office.Load(null, protectedPdf, "protected.pdf", null, ct);
            }
            catch (iTextSharp.text.exceptions.BadPasswordException)
            {
                denied = true;
            }

            Check(denied && Office.Load(null, protectedPdf, "protected.pdf", Encoding.ASCII.GetBytes("modify"), ct).Count == 1, "protected document requires authorized password");
            var original = new Project
            {
                Sheets = pages.Concat(new[] { image }).ToList()
            };
            desk.Commit(original, new[] { 0 });
            WaitForWorkspace(win);
            Capture(win, Path.Combine(dir, "workspace.png"));
            var initialPreview = ((Image)win.FindName("Preview")).Source;
            Check(initialPreview != null, "asynchronous initial preview");
            desk.Refresh();
            Pump(220);
            Check(((Image)win.FindName("Preview")).Source == initialPreview, "same preview reuses current bitmap");
            Check(desk.Button("Crop").IsEnabled, "single PDF selection enables crop");
            CheckCrops(dir, pages);
            CheckPageCopies(desk, clipboard, original, dir);
            desk.Commit(original, new[] { 0 });
            desk.Import(new[] { "粘贴图片.png" }, false, pattern);
            WaitForImport(win);
            Check(desk.Doc.Sheets.Count == 5 && desk.Doc.Sheets.Last().Source.Name == "粘贴图片.png", "clipboard byte import appends without touching system clipboard");
            desk.Button("Left").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(desk.Doc.Sheets.Last().Turn == 3, "toolbar rotates counterclockwise");
            desk.Button("Right").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(desk.Doc.Sheets.Last().Turn == 0, "toolbar rotates clockwise");
            desk.Theme(2);
            WaitForWorkspace(win);
            Capture(win, Path.Combine(dir, "dark.png"));
            desk.Theme(1);
            desk.Commit(original, new[] { 0 });
            desk.Rebuild(new[] { 0, 1 });
            desk.Direction(PaperMode.Landscape);
            desk.Rotate(1);
            Check(desk.Selection().Length == 2 && desk.Doc.Sheets[0].Paper(false).Width > 800 && desk.Doc.Sheets[1].Paper(false).Width > 800, "multi-select and fixed orientation");
            desk.Duplicate();
            Check(desk.Doc.Sheets.Count == 6 && desk.Doc.Sheets.Select(p => p.Id).Distinct().Count() == 6, "page duplication keeps independent IDs");
            desk.Delete();
            Check(desk.Doc.Sheets.Count == 4, "delete selected");
            desk.History(false);
            Check(desk.Doc.Sheets.Count == 6, "undo");
            desk.History(true);
            Check(desk.Doc.Sheets.Count == 4, "redo");
            desk.Reorder(new[] { 0, 1 }, 4);
            Check(desk.Doc.Sheets.Last().Number == 2, "group reorder");
            var cropped = image.Copy();
            cropped.Crop = new D.RectangleF(.1f, .1f, .4f, .8f);
            cropped.Margin = 10;
            Check(cropped.Paper(false).Width < 600 && Math.Abs(cropped.Placement(false).X - 28.346) < .1, "crop changes automatic paper and honors 10mm margin");
            var group = pages.Concat(new[] { image, cropped }).ToList();
            Action<string, double> silent = (a, b) =>
            {
            };
            string path = Path.Combine(dir, "mixed.pdf");
            long length = Exporter.Save(path, group, false, new Profile(), ct, silent);
            using (var r = new PdfReader(path))
            {
                Check(r.NumberOfPages == 5 && r.GetPageSize(2).Width > 800 && r.GetPageSize(5).Width < 600, "mixed A4 export and page count");
                Check(PdfTextExtractor.GetTextFromPage(r, 1).Contains("Searchable page 1"), "export retains searchable text");
            }

            var smaller = Path.Combine(dir, "compressed.pdf");
            long office = Exporter.Save(Path.Combine(dir, "office.pdf"), group, false, Profile.OfficeQuality, ct, silent);
            long compressed = Exporter.Save(smaller, group, false, Profile.SmallFile, ct, silent);
            Check(compressed < office * .80 && office < length, "mixed PDF original/office/small: " + length + "/" + office + "/" + compressed);
            using (var r = new PdfReader(smaller))
            {
                Check(PdfTextExtractor.GetTextFromPage(r, 2).Contains("Searchable"), "compressed PDF retains text");
            }

            var large = Path.Combine(dir, "large.pdf");
            long pdfOffice = Exporter.Save(Path.Combine(dir, "pdf-office.pdf"), pages, false, Profile.OfficeQuality, ct, silent);
            long opt = Exporter.Save(large, pages, false, Profile.SmallFile, ct, silent);
            Check(opt < pdfOffice * .80 && pdfOffice < pdf.Length * .55, "existing PDF input/office/small: " + pdf.Length + "/" + pdfOffice + "/" + opt);
            // The same embedded image must retain enough pixels for the larger copy.
            var enlarged = pages[1].Copy(true);
            enlarged.Crop = new D.RectangleF(.1f, .1f, .5f, .5f);
            string sharedPath = Path.Combine(dir, "shared.pdf");
            Exporter.Save(sharedPath, new List<Sheet> { pages[1], enlarged }, false, Profile.SmallFile, ct, silent);
            using (var r = new PdfReader(sharedPath))
            {
                var widths = Enumerable.Range(1, r.XrefSize - 1).Select(index => r.GetPdfObject(index) as PRStream)
                    .Where(stream => stream != null && PdfName.IMAGE.Equals(stream.GetAsName(PdfName.SUBTYPE)))
                    .Select(stream => stream.GetAsNumber(PdfName.WIDTH).IntValue).ToArray();
                Check(widths.Length == 1 && widths[0] >= 1100 && widths[0] < 1120, "shared image retains largest visible scale");
            }
            var nested = Office.Load(path, null, null, null, ct);
            long nestedSmall = Exporter.Save(Path.Combine(dir, "nested.pdf"), nested, true, Profile.SmallFile, ct, silent);
            Check(nestedSmall < length * .15, "compressed images inside imported PDF forms");
            int passes = 0;
            var plain = new List<Sheet> { pages[0] };
            Exporter.Save(Path.Combine(dir, "plain.pdf"), plain, true, new Profile(0, 85, 1), ct, (a, b) => passes++);
            Check(passes == 2, "text-only target compression skips redundant passes");
            long target = Exporter.Save(Path.Combine(dir, "target.pdf"), pages, false, new Profile(0, 85, 400000), ct, silent);
            Check(target <= 400000, "target size when attainable");
            string orig = Path.Combine(dir, "original-size.pdf");
            Exporter.Save(orig, pages, true, new Profile(), ct, silent);
            using (var r = new PdfReader(orig))
                Check(r.GetPageSize(3).Width == 470 && r.GetPageSize(3).Height == 675, "preserve visible PDF page dimensions");
            var rotations = Enumerable.Range(0, 4).Select(n =>
            {
                var p = pages[2].Copy(true);
                p.Rotate(n);
                return p;
            }).ToList();
            string rotated = Path.Combine(dir, "rotated.pdf");
            Exporter.Save(rotated, rotations, true, new Profile(), ct, silent);
            var reopened = Office.Load(rotated, null, "rotated.pdf", null, ct);
            for (int n = 0; n < 4; n++)
            {
                var bmp = Render.SheetView(reopened[n], true, 675);
                var src = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
                int x = n == 0 || n == 3 ? 22 : src.PixelWidth - 22;
                int y = n == 0 || n == 1 ? 18 : src.PixelHeight - 18;
                if (n % 2 != 0)
                {
                    x = n == 1 ? src.PixelWidth - 18 : 18;
                    y = n == 1 ? 22 : src.PixelHeight - 22;
                }

                var c = new byte[4];
                src.CopyPixels(new Int32Rect(x, y, 1, 1), c, 4, 0);
                Check(c[2] > 200 && c[1] < 100 && c[0] < 100, "PDFium checks crop box marker at " + n * 90 + " degrees");
            }

            var cancelled = new CancellationTokenSource();
            bool stopped = false;
            try
            {
                Exporter.Save(path, group, false, new Profile(), cancelled.Token, (label, val) => cancelled.Cancel());
            }
            catch (OperationCanceledException)
            {
                stopped = true;
            }

            Check(stopped && new FileInfo(path).Length == length && !Directory.GetFiles(dir, ".paperdesk-*.tmp").Any(), "cancelled export preserves original destination and cleans temporary files");
            var stress = Office.Load(null, Document(110, null), "百页办公文档.pdf", null, ct);
            Exporter.Save(Path.Combine(dir, "110-pages.pdf"), stress, false, new Profile(), ct, silent);
            using (var r = new PdfReader(Path.Combine(dir, "110-pages.pdf")))
                Check(r.NumberOfPages == 110 && PdfTextExtractor.GetTextFromPage(r, 110).Contains("110"), "110-page document round trip");
            desk.Commit(new Project { Sheets = stress }, new[] { 0 });
            win.Width = 820;
            win.Height = 580;
            WaitForWorkspace(win);
            Capture(win, Path.Combine(dir, "compact.png"));
            var tiles = ((ListBox)win.FindName("Pages")).Items.Cast<Tile>().ToArray();
            for (int i = 0; i < 110; i += 4)
            {
                desk.Select(i);
                Pump(85);
            }
            WaitForWorkspace(win);
            int retained = tiles.Count(x => x.Thumbnail != null);
            Check(desk.CachedThumbnails > 0 && desk.CachedThumbnails <= 48 && retained > 0 && retained < 24 && tiles[108].Thumbnail != null,
                  "bounded thumbnails after scrolling: cache " + desk.CachedThumbnails + ", realized " + retained);
            var audit = new PanelDialog(win, "测试对话框", "完成");
            audit.Note("检查主题资源和选择框");
            audit.Choices("", new[] { "原始清晰度", "办公质量" }, 1);
            audit.Win.WindowStartupLocation = WindowStartupLocation.Manual;
            audit.Win.Left = -20000;
            audit.Win.Top = -20000;
            audit.Win.ShowActivated = false;
            audit.Win.ShowInTaskbar = false;
            audit.Win.Show();
            Pump(80);
            Check(audit.Win.IsLoaded, "dialog style resources and controls");
            audit.Win.Close();
            log.AppendLine("PASSED " + count + " checks");
            File.WriteAllText(Path.Combine(dir, "report.txt"), log.ToString(), Encoding.UTF8);
            app.Shutdown();
            return 0;
        }
    }
}
