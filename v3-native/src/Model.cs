using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Globalization;
using iTextSharp.text.pdf;
using PdfRect = iTextSharp.text.Rectangle;

namespace PaperDesk
{
    internal enum PaperMode
    {
        Auto,
        Portrait,
        Landscape
    }

    internal sealed class Source
    {
        public string Name, Path;
        public byte[] Bytes;
        public bool Pdf;
        public bool HasForm;
        public int Count;
        public readonly Guid Id = Guid.NewGuid();
    }

    internal sealed class Sheet
    {
        public Source Source;
        public int Number, Turn;
        public int Margin;
        public PaperMode Direction;
        public double Width, Height;
        public RectangleF Crop = new RectangleF(0, 0, 1, 1);
        public Guid Id = Guid.NewGuid();
        public Sheet Copy(bool duplicate = false)
        {
            var x = (Sheet)MemberwiseClone();
            if (duplicate)
                x.Id = Guid.NewGuid();
            return x;
        }

        public void Rotate(int step)
        {
            Turn = (Turn + step + 4) % 4;
        }

        public double NaturalWidth
        {
            get
            {
                return Width * Crop.Width;
            }
        }

        public double NaturalHeight
        {
            get
            {
                return Height * Crop.Height;
            }
        }

        public double DisplayWidth
        {
            get
            {
                return (Turn & 1) == 1 ? NaturalHeight : NaturalWidth;
            }
        }

        public double DisplayHeight
        {
            get
            {
                return (Turn & 1) == 1 ? NaturalWidth : NaturalHeight;
            }
        }

        public bool IsOriginal(bool keep)
        {
            return keep && Source.Pdf;
        }

        public SizeF Paper(bool keep)
        {
            if (IsOriginal(keep))
                return new SizeF((float)DisplayWidth, (float)DisplayHeight);
            bool wide = Direction == PaperMode.Landscape || (Direction == PaperMode.Auto && DisplayWidth > DisplayHeight);
            return wide ? new SizeF(841.8898f, 595.2756f) : new SizeF(595.2756f, 841.8898f);
        }

        public string Summary(bool keep)
        {
            var size = Paper(keep);
            string paper = IsOriginal(keep) ? "原尺寸" : (size.Width > size.Height ? "A4 横向" : "A4 纵向");
            return paper + (IsOriginal(keep) ? "" : (Direction == PaperMode.Auto ? " · 自动" : " · 固定")) + (Margin > 0 && !IsOriginal(keep) ? " · " + Margin + " mm" : "");
        }

        public RectangleF Placement(bool keep)
        {
            var p = Paper(keep);
            double m = IsOriginal(keep) ? 0 : Margin * 72 / 25.4;
            double ratio = Math.Min((p.Width - 2 * m) / DisplayWidth, (p.Height - 2 * m) / DisplayHeight);
            if (ratio <= 0)
                throw new InvalidDataException("页边距过大。");
            float w = (float)(ratio * DisplayWidth), h = (float)(ratio * DisplayHeight);
            return new RectangleF((p.Width - w) / 2, (p.Height - h) / 2, w, h);
        }

        public string CacheId(bool keep)
        {
            return String.Join("/", Source.Id, Number, Turn, Margin, Direction, Crop.X, Crop.Y, Crop.Width, Crop.Height, keep);
        }
    }

    internal sealed class Project
    {
        public List<Sheet> Sheets = new List<Sheet>();
        public bool Keep;
        public Project Clone()
        {
            return new Project
            {
                Sheets = Sheets.Select(p => p.Copy()).ToList(),
                Keep = Keep
            };
        }
    }

    internal static class Office
    {
        public static List<int> Range(string input, int count)
        {
            var result = new List<int>();
            var set = new HashSet<int>();
            if (String.IsNullOrWhiteSpace(input))
                return Enumerable.Range(0, count).ToList();
            foreach (var part in input.Replace('，', ',').Replace('–', '-').Split(','))
            {
                string[] p = part.Trim().Split('-');
                int a, b;
                if (p.Length > 2 || !Int32.TryParse(p[0], out a) || !Int32.TryParse(p[p.Length - 1], out b) || a < 1 || b < a || b > count)
                    throw new ArgumentException("请输入 1 至 " + count + " 之间的页码，例如 1,3-5。");
                for (int i = a; i <= b; i++)
                    if (set.Add(i - 1))
                        result.Add(i - 1);
            }

            return result;
        }

        public static string Length(long n)
        {
            return n < 1048576 ? String.Format("{0:0.#} KB", n / 1024.0) : String.Format("{0:0.##} MB", n / 1048576.0);
        }

        public static string[] Files =
        {
            ".pdf",
            ".png",
            ".jpg",
            ".jpeg",
            ".bmp",
            ".tif",
            ".tiff",
            ".gif"
        };
        public static Bitmap ReadImage(byte[] bytes)
        {
            using (var ms = new MemoryStream(bytes, false))
            using (var im = Image.FromStream(ms, true, true))
            {
                if ((long)im.Width * im.Height > 100000000L)
                    throw new InvalidDataException("图片过大，请先缩小至一亿像素以内。");
                if (im.PropertyIdList.Contains(0x112))
                {
                    int o = im.GetPropertyItem(0x112).Value[0];
                    var turns = new[]
                    {
                        0,
                        0,
                        4,
                        2,
                        6,
                        5,
                        1,
                        7,
                        3
                    };
                    if (o > 1 && o < 9)
                        im.RotateFlip((RotateFlipType)turns[o]);
                }

                var bmp = new Bitmap(im.Width, im.Height, PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    g.DrawImageUnscaled(im, 0, 0);
                }

                return bmp;
            }
        }

        public static List<Sheet> Load(string path, byte[] bytes, string name, byte[] password, CancellationToken cancel)
        {
            if (bytes == null)
                bytes = File.ReadAllBytes(path);
            var result = new List<Sheet>();
            var s = new Source
            {
                Bytes = bytes,
                Name = name ?? Path.GetFileName(path),
                Path = path
            };
            s.Pdf = String.Equals(Path.GetExtension(s.Name), ".pdf", StringComparison.OrdinalIgnoreCase);
            if (!s.Pdf)
            {
                using (var bmp = ReadImage(bytes))
                    result.Add(new Sheet { Source = s, Number = 1, Width = bmp.Width, Height = bmp.Height });
            }
            else
            {
                using (var reader = new PdfReader(bytes, password))
                {
                    if (reader.IsEncrypted() && !reader.IsOpenedWithFullPermissions)
                        throw new InvalidDataException("此文档需要具有修改权限的所有者密码。");
                    bool annotations = false;
                    for (int i = 1; i <= reader.NumberOfPages; i++)
                    {
                        cancel.ThrowIfCancellationRequested();
                        PdfRect r = reader.GetCropBox(i);
                        int rot = reader.GetPageRotation(i);
                        if (r.Width <= 0 || r.Height <= 0)
                            throw new InvalidDataException("第 " + i + " 页的尺寸无效。");
                        var props = reader.GetPageN(i);
                        if (props.GetAsArray(PdfName.ANNOTS) != null)
                            annotations = true;
                        float unit = props.GetAsNumber(PdfName.USERUNIT) == null ? 1 : props.GetAsNumber(PdfName.USERUNIT).FloatValue;
                        if (unit <= 0 || unit > 75000)
                            throw new InvalidDataException("PDF 页面单位超出允许范围。");
                        result.Add(new Sheet { Source = s, Number = i, Width = (rot % 180 == 0 ? r.Width : r.Height) * unit, Height = (rot % 180 == 0 ? r.Height : r.Width) * unit });
                    }

                    if (result.Count == 0)
                        throw new InvalidDataException("空白 PDF 没有可导入的页面。");
                    if (annotations || reader.IsEncrypted())
                    {
                        s.HasForm = annotations;
                        using (var buf = new MemoryStream())
                        {
                            using (var stamper = new PdfStamper(reader, buf))
                            {
                                stamper.FormFlattening = true;
                                stamper.AnnotationFlattening = true;
                                stamper.FreeTextFlattening = true;
                            }

                            s.Bytes = buf.ToArray();
                        }
                    }
                }
            }

            s.Count = result.Count;
            return result;
        }

        public static Bitmap CropBitmap(Sheet p, bool rotated)
        {
            using (var full = ReadImage(p.Source.Bytes))
            {
                var c = p.Crop;
                int x = Math.Min(full.Width - 1, Math.Max(0, (int)Math.Round(c.X * full.Width)));
                int y = Math.Min(full.Height - 1, Math.Max(0, (int)Math.Round(c.Y * full.Height)));
                int w = Math.Min(full.Width - x, Math.Max(1, (int)Math.Round(c.Width * full.Width)));
                int h = Math.Min(full.Height - y, Math.Max(1, (int)Math.Round(c.Height * full.Height)));
                var bmp = full.Clone(new Rectangle(x, y, w, h), PixelFormat.Format24bppRgb);
                if (rotated && p.Turn != 0)
                    bmp.RotateFlip((RotateFlipType)p.Turn);
                return bmp;
            }
        }
    }
}
