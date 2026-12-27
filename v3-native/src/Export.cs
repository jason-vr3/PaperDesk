using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using iTextSharp.text.pdf;
using Parser = iTextSharp.text.pdf.parser;
using PdfImageObject = iTextSharp.text.pdf.parser.PdfImageObject;
using TextDoc = iTextSharp.text.Document;
using PageBox = iTextSharp.text.Rectangle;
using PdfImage = iTextSharp.text.Image;
using PdfReader = iTextSharp.text.pdf.PdfReader;

namespace PaperDesk
{
    internal sealed class Profile
    {
        public static readonly Profile OfficeQuality = new Profile(150, 80);
        public static readonly Profile SmallFile = new Profile(80, 50);
        public readonly int Dpi, Quality;
        public readonly long Target;
        public Profile(int dpi = 0, int quality = 85, long target = 0)
        {
            Dpi = dpi;
            Quality = quality;
            Target = target;
        }

        public IEnumerable<Profile> Attempts()
        {
            if (Target == 0)
            {
                yield return this;
                yield break;
            }

            yield return new Profile();
            yield return new Profile(200, 90);
            yield return OfficeQuality;
            yield return new Profile(128, 72);
            yield return new Profile(100, 62);
            yield return SmallFile;
            yield return new Profile(60, 40);
            yield return new Profile(50, 32);
        }
    }

    internal static class Exporter
    {
        static byte[] Encode(Image input, Profile profile, int maxPixels)
        {
            using (var output = new MemoryStream())
            {
                if (profile.Dpi == 0)
                {
                    input.Save(output, ImageFormat.Png);
                    return output.ToArray();
                }

                double scale = Math.Min(1, maxPixels / (double)Math.Max(input.Width, input.Height));
                int w = Math.Max(1, (int)Math.Round(input.Width * scale)), h = Math.Max(1, (int)Math.Round(input.Height * scale));
                using (var image = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(image))
                    {
                        g.Clear(Color.White);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        using (var a = new ImageAttributes())
                        {
                            a.SetWrapMode(WrapMode.TileFlipXY);
                            g.DrawImage(input, new Rectangle(0, 0, w, h), 0, 0, input.Width, input.Height, GraphicsUnit.Pixel, a);
                        }
                    }

                    var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                    using (var pars = new EncoderParameters(1))
                    {
                        pars.Param[0] = new EncoderParameter(Encoder.Quality, (long)profile.Quality);
                        image.Save(output, codec, pars);
                    }

                    return output.ToArray();
                }
            }
        }

        // Rewrite only simple 8-bit RGB or grayscale image streams. Disallow masks, custom decoding
        // and complex color spaces. Text, vectors and form XObjects are left in native PDF form.
        static void Compress(PdfReader reader, Profile profile, Dictionary<int, double> usage, CancellationToken cancellation)
        {
            foreach (var item in usage)
            {
                cancellation.ThrowIfCancellationRequested();
                var stream = reader.GetPdfObject(item.Key) as PRStream;
                if (stream == null || !PdfName.IMAGE.Equals(stream.GetAsName(PdfName.SUBTYPE)))
                    continue;
                if (stream.Get(PdfName.MASK) != null || stream.Get(PdfName.SMASK) != null || stream.Get(PdfName.DECODE) != null || stream.Get(PdfName.IMAGEMASK) != null)
                    continue;
                var cs = stream.GetAsName(PdfName.COLORSPACE);
                var array = stream.GetAsArray(PdfName.COLORSPACE);
                bool calibrated = array != null && array.Size > 0 && PdfName.CALRGB.Equals(array.GetAsName(0));
                if (!calibrated && !PdfName.DEVICERGB.Equals(cs) && !PdfName.DEVICEGRAY.Equals(cs))
                    continue;
                var bits = stream.GetAsNumber(PdfName.BITSPERCOMPONENT);
                if (bits == null || bits.IntValue != 8 || stream.GetAsNumber(PdfName.WIDTH) == null || stream.GetAsNumber(PdfName.HEIGHT) == null)
                    continue;
                int w = stream.GetAsNumber(PdfName.WIDTH).IntValue, h = stream.GetAsNumber(PdfName.HEIGHT).IntValue;
                if (w < 1 || h < 1 || (long)w * h > 80000000 || Math.Max(w, h) < 256)
                    continue;
                int max = (int)Math.Ceiling(Math.Min(Math.Max(w, h), item.Value * profile.Dpi / 72.0));
                if (max <= 0)
                    continue;
                try
                {
                    byte[] bytes;
                    try
                    {
                        if (calibrated)
                            stream.Put(PdfName.COLORSPACE, PdfName.DEVICERGB);
                        using (var image = new PdfImageObject(stream).GetDrawingImage())
                        {
                            if (image == null)
                                continue;
                            bytes = Encode(image, profile, max);
                        }
                    }
                    finally
                    {
                        if (calibrated)
                            stream.Put(PdfName.COLORSPACE, array);
                    }

                    if (bytes.Length >= stream.Length)
                        continue;
                    int ow, oh;
                    using (var ms = new MemoryStream(bytes, false))
                    using (var result = Image.FromStream(ms))
                    {
                        ow = result.Width;
                        oh = result.Height;
                    }

                    stream.SetData(bytes, false);
                    stream.Put(PdfName.FILTER, PdfName.DCTDECODE);
                    stream.Put(PdfName.BITSPERCOMPONENT, new PdfNumber(8));
                    stream.Put(PdfName.WIDTH, new PdfNumber(ow));
                    stream.Put(PdfName.HEIGHT, new PdfNumber(oh));
                    if (!calibrated)
                        stream.Put(PdfName.COLORSPACE, PdfName.DEVICERGB);
                    stream.Remove(PdfName.DECODEPARMS);
                }
                catch (iTextSharp.text.exceptions.UnsupportedPdfException)
                {
                }
                catch (ArgumentException)
                {
                }
                catch (NotSupportedException)
                {
                }
                catch (InvalidDataException)
                {
                }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                }
            }
        }

        static void PutPdf(PdfContentByte canvas, PdfWriter writer, PdfReader reader, Sheet p, RectangleF box)
        {
            var media = reader.GetPageSize(p.Number);
            var crop = reader.GetCropBox(p.Number);
            var imported = writer.GetImportedPage(reader, p.Number);
            float x = crop.Left - media.Left, y = crop.Bottom - media.Bottom, w = crop.Width, h = crop.Height;
            int angle = (reader.GetPageRotation(p.Number) / 90 + p.Turn) % 4;
            canvas.SaveState();
            canvas.Rectangle(box.X, box.Y, box.Width, box.Height);
            canvas.Clip();
            canvas.NewPath();
            // The view uses a top-left origin. Expand the full, rotated PDF below the
            // visible box in bottom-left PDF coordinates, retaining text and vectors.
            var c = p.ViewCrop;
            box.Width /= c.Width;
            box.Height /= c.Height;
            box.X -= c.X * box.Width;
            box.Y -= (1 - c.Bottom) * box.Height;
            float sx = box.Width / ((angle & 1) == 0 ? w : h), sy = box.Height / ((angle & 1) == 0 ? h : w);
            switch (angle)
            {
                case 0:
                    canvas.AddTemplate(imported, sx, 0, 0, sy, box.X - sx * x, box.Y - sy * y);
                    break;
                case 1:
                    canvas.AddTemplate(imported, 0, -sy, sx, 0, box.X - sx * y, box.Y + sy * (w + x));
                    break;
                case 2:
                    canvas.AddTemplate(imported, -sx, 0, 0, -sy, box.X + sx * (w + x), box.Y + sy * (h + y));
                    break;
                case 3:
                    canvas.AddTemplate(imported, 0, sy, -sx, 0, box.X + sx * (h + y), box.Y - sy * x);
                    break;
            }

            canvas.RestoreState();
        }

        // Measure each image in the final output instead of assuming all images cover
        // a full A4 page. This catches small high-resolution attachments, while a shared
        // image is sized for its largest placement, including magnified crop regions.
        sealed class ImageUsage : Parser.IRenderListener, Parser.IXObjectDoHandler
        {
            readonly Dictionary<int, double> sizes = new Dictionary<int, double>();
            readonly CancellationToken token;
            readonly Parser.PdfContentStreamProcessor processor;
            readonly Parser.IXObjectDoHandler form;
            readonly PdfReader reader;
            int depth;
            double sx, sy;

            internal ImageUsage(PdfReader input, CancellationToken cancel)
            {
                reader = input;
                token = cancel;
                processor = new Parser.PdfContentStreamProcessor(this);
                form = processor.RegisterXObjectDoHandler(PdfName.FORM, this);
            }

            public void BeginTextBlock() { }
            public void EndTextBlock() { }
            public void RenderText(Parser.TextRenderInfo info) { }

            // Limit nested forms during this optional analysis, including cyclic PDFs.
            public void HandleXObject(Parser.PdfContentStreamProcessor p, PdfStream stream, PdfIndirectReference id)
            {
                HandleXObject(p, stream, id, null);
            }
            public void HandleXObject(Parser.PdfContentStreamProcessor p, PdfStream stream, PdfIndirectReference id, System.Collections.ICollection tags)
            {
                token.ThrowIfCancellationRequested();
                if (depth >= 32)
                    throw new InvalidDataException("PDF 嵌套层级过深。");
                depth++;
                try { form.HandleXObject(p, stream, id, tags); }
                finally { depth--; }
            }

            public void RenderImage(Parser.ImageRenderInfo info)
            {
                token.ThrowIfCancellationRequested();
                var reference = info.GetRef();
                if (reference == null)
                    return; // Inline images cannot be safely rewritten as streams.
                var stream = reader.GetPdfObject(reference.Number) as PRStream;
                if (stream == null)
                    return;
                var width = stream.GetAsNumber(PdfName.WIDTH);
                var height = stream.GetAsNumber(PdfName.HEIGHT);
                if (width == null || height == null || width.IntValue <= 0 || height.IntValue <= 0)
                    return;
                var m = info.GetImageCTM();
                double a = m[Parser.Matrix.I11] * sx, b = m[Parser.Matrix.I12] * sy;
                double c = m[Parser.Matrix.I21] * sx, d = m[Parser.Matrix.I22] * sy;
                double perPixel = Math.Max(Math.Sqrt(a * a + b * b) / width.IntValue,
                                           Math.Sqrt(c * c + d * d) / height.IntValue);
                double points = perPixel * Math.Max(width.IntValue, height.IntValue);
                double previous;
                if (points > 0 && !Double.IsInfinity(points) && (!sizes.TryGetValue(reference.Number, out previous) || points > previous))
                    sizes[reference.Number] = points;
            }

            internal Dictionary<int, double> Measure(IEnumerable<Sheet> pages, bool keep)
            {
                try
                {
                    foreach (var page in pages)
                    {
                        token.ThrowIfCancellationRequested();
                        var place = page.Placement(keep);
                        var crop = page.ViewCrop;
                        var source = reader.GetCropBox(page.Number);
                        bool rotated = ((reader.GetPageRotation(page.Number) / 90 + page.Turn) & 1) != 0;
                        sx = (rotated ? place.Height / crop.Height : place.Width / crop.Width) / source.Width;
                        sy = (rotated ? place.Width / crop.Width : place.Height / crop.Height) / source.Height;
                        processor.Reset();
                        processor.ProcessContent(reader.GetPageContent(page.Number), reader.GetPageResources(page.Number));
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (OutOfMemoryException) { throw; }
                catch (Exception)
                {
                    // Incomplete usage information could blur a larger placement. Keep
                    // this source intact if its graphics operators were not understood.
                    sizes.Clear();
                }
                return sizes;
            }
        }

        static void Write(string file, List<Sheet> pages, bool keep, Profile profile, Dictionary<Source, Dictionary<int, double>> measured, CancellationToken cancel, Action<int, int> progress)
        {
            var readers = new Dictionary<Source, PdfReader>();
            var imageCache = new Dictionary<string, PdfImage>();
            try
            {
                using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var doc = new TextDoc())
                {
                    var writer = PdfWriter.GetInstance(doc, output);
                    writer.SetFullCompression();
                    writer.CompressionLevel = 9;
                    writer.CloseStream = false;
                    doc.AddCreator("PaperDesk Native v3.0-beta.2 / jason-vr3");
                    doc.Open();
                    int done = 0;
                    foreach (var p in pages)
                    {
                        cancel.ThrowIfCancellationRequested();
                        var paper = p.Paper(keep);
                        var place = p.Placement(keep);
                        doc.SetPageSize(new PageBox(paper.Width, paper.Height));
                        doc.NewPage();
                        var canvas = writer.DirectContent;
                        if (p.Source.Pdf)
                        {
                            PdfReader reader;
                            if (!readers.TryGetValue(p.Source, out reader))
                            {
                                reader = new PdfReader(p.Source.Bytes);
                                readers.Add(p.Source, reader);
                                if (profile.Dpi > 0)
                                {
                                    Dictionary<int, double> usage;
                                    if (!measured.TryGetValue(p.Source, out usage))
                                    {
                                        usage = new ImageUsage(reader, cancel).Measure(pages.Where(x => x.Source == p.Source), keep);
                                        measured.Add(p.Source, usage);
                                    }
                                    Compress(reader, profile, usage, cancel);
                                }
                            }

                            PutPdf(canvas, writer, reader, p, place);
                        }
                        else
                        {
                            string key = p.CacheId(keep);
                            PdfImage pi;
                            if (!imageCache.TryGetValue(key, out pi))
                            {
                                int max = (int)Math.Ceiling(profile.Dpi * Math.Max(place.Width, place.Height) / 72);
                                using (var bitmap = Office.CropBitmap(p, true))
                                    pi = PdfImage.GetInstance(Encode(bitmap, profile, max));
                                imageCache.Add(key, pi);
                            }

                            canvas.AddImage(pi, place.Width, 0, 0, place.Height, place.X, place.Y);
                        }

                        progress(++done, pages.Count);
                    }

                    doc.Close();
                    output.Flush(true);
                }
            }
            finally
            {
                foreach (var r in readers.Values)
                    r.Close();
            }
        }

        public static long Save(string path, List<Sheet> pages, bool keep, Profile profile, CancellationToken cancel, Action<string, double> progress)
        {
            if (pages.Count == 0)
                throw new ArgumentException("没有可导出的页面。");
            var folder = Path.GetDirectoryName(Path.GetFullPath(path));
            var temps = new List<string>();
            string best = null;
            long size = Int64.MaxValue;
            try
            {
                var tries = profile.Attempts().ToArray();
                var measured = new Dictionary<Source, Dictionary<int, double>>();
                for (int i = 0; i < tries.Length; i++)
                {
                    cancel.ThrowIfCancellationRequested();
                    var attempt = tries[i];
                    string temp = Path.Combine(folder, ".paperdesk-" + Guid.NewGuid().ToString("N") + ".tmp");
                    temps.Add(temp);
                    try
                    {
                        Write(temp, pages, keep, attempt, measured, cancel, delegate (int n, int count)
                        {
                            progress((tries.Length > 1 ? "第 " + (i + 1) + " 轮 · " : "") + "导出 " + n + " / " + count + " 页", (i + n / (double)count) / tries.Length);
                        });
                    }
                    catch
                    {
                        cancel.ThrowIfCancellationRequested();
                        throw;
                    }

                    cancel.ThrowIfCancellationRequested();
                    long len = new FileInfo(temp).Length;
                    if (len < size)
                    {
                        if (best != null)
                            File.Delete(best);
                        best = temp;
                        size = len;
                    }
                    else
                        File.Delete(temp);
                    if (profile.Target == 0 || size <= profile.Target)
                        break;
                    // Text/vector documents produce the same result at every DPI.
                    if (attempt.Dpi > 0 && pages.All(p => p.Source.Pdf) && measured.Values.All(x => x.Count == 0))
                        break;
                }

                using (var verify = new PdfReader(best))
                {
                    if (verify.NumberOfPages != pages.Count)
                        throw new InvalidDataException("导出验证失败，目标文件未替换。");
                    foreach (int i in Enumerable.Range(1, pages.Count))
                    {
                        var expected = pages[i - 1].Paper(keep);
                        var real = verify.GetPageSizeWithRotation(i);
                        if (Math.Abs(expected.Width - real.Width) > 0.1 || Math.Abs(expected.Height - real.Height) > 0.1)
                            throw new InvalidDataException("导出页尺寸校验失败。");
                    }
                }

                cancel.ThrowIfCancellationRequested();
                if (File.Exists(path))
                    File.Replace(best, path, null);
                else
                    File.Move(best, path);
                return size;
            }
            finally
            {
                foreach (var file in temps)
                    if (File.Exists(file))
                        try
                        {
                            File.Delete(file);
                        }
                        catch (IOException)
                        {
                        }
            }
        }
    }
}
