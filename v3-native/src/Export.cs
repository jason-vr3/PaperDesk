using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using iTextSharp.text.pdf;
using PdfImageObject = iTextSharp.text.pdf.parser.PdfImageObject;
using TextDoc = iTextSharp.text.Document;
using PageBox = iTextSharp.text.Rectangle;
using PdfImage = iTextSharp.text.Image;
using PdfReader = iTextSharp.text.pdf.PdfReader;

namespace PaperDesk
{
    internal sealed class Profile
    {
        public int Dpi, Quality;
        public long Target;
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
            foreach (int pair in new[]
            {
                20090,
                15085,
                12880,
                10070,
                8560,
                7250,
                6040
            }

            )
                yield return new Profile(pair / 100, pair % 100);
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
        static void Compress(PdfReader reader, Profile profile, CancellationToken cancellation)
        {
            if (profile.Dpi <= 0)
                return;
            int max = (int)Math.Ceiling(profile.Dpi * 297 / 25.4);
            for (int i = 1; i < reader.XrefSize; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var stream = reader.GetPdfObject(i) as PRStream;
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
            float sx = box.Width / ((angle & 1) == 0 ? w : h), sy = box.Height / ((angle & 1) == 0 ? h : w);
            canvas.SaveState();
            canvas.Rectangle(box.X, box.Y, box.Width, box.Height);
            canvas.Clip();
            canvas.NewPath();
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

        static void Write(string file, List<Sheet> pages, bool keep, Profile profile, CancellationToken cancel, Action<int, int> progress)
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
                    doc.AddCreator("PaperDesk Native v3.0-beta / jason-vr3");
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
                                Compress(reader, profile, cancel);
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
                for (int i = 0; i < tries.Length; i++)
                {
                    cancel.ThrowIfCancellationRequested();
                    var attempt = tries[i];
                    string temp = Path.Combine(folder, ".paperdesk-" + Guid.NewGuid().ToString("N") + ".tmp");
                    temps.Add(temp);
                    try
                    {
                        Write(temp, pages, keep, attempt, cancel, delegate (int n, int count)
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
