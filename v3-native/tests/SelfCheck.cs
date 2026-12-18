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

        public static int Run(string dir)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "report.txt"), "Self-check in progress. A missing final result indicates interruption.", Encoding.UTF8);
            // The hidden test window does not run Application.Run. Marshal awaited operations
            // to its dispatcher just as normal routed input events are marshalled in production.
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var watch = Stopwatch.StartNew();
            var app = new Application();
            var desk = new Workbench();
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
            Pump(800);
            Capture(win, Path.Combine(dir, "workspace.png"));
            Check(((Image)win.FindName("Preview")).Source != null, "asynchronous initial preview");
            desk.Import(new[] { "粘贴图片.png" }, false, pattern);
            var wait = Stopwatch.StartNew();
            while (((Border)win.FindName("Busy")).Visibility == Visibility.Visible && wait.ElapsedMilliseconds < 10000)
                Pump(60);
            Check(desk.Doc.Sheets.Count == 5 && desk.Doc.Sheets.Last().Source.Name == "粘贴图片.png", "clipboard byte import appends without touching system clipboard");
            desk.Button("Left").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(desk.Doc.Sheets.Last().Turn == 3, "toolbar rotates counterclockwise");
            desk.Button("Right").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(desk.Doc.Sheets.Last().Turn == 0, "toolbar rotates clockwise");
            desk.Theme(2);
            Pump(380);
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
            long compressed = Exporter.Save(smaller, group, false, new Profile(100, 70), ct, silent);
            Check(compressed < length, "image and embedded PDF compression: " + length + " to " + compressed);
            using (var r = new PdfReader(smaller))
            {
                Check(PdfTextExtractor.GetTextFromPage(r, 2).Contains("Searchable"), "compressed PDF retains text");
            }

            var large = Path.Combine(dir, "large.pdf");
            long opt = Exporter.Save(large, pages, false, new Profile(100, 70), ct, silent);
            Check(opt < pdf.Length * .55, "existing PDF without added images shrinks to " + opt);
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
            Pump(400);
            Capture(win, Path.Combine(dir, "compact.png"));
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
