using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace PaperDesk
{
    internal static class Render
    {
        private const string Dll = "pdfium.dll";
        private static readonly object Gate = new object ();
        private static bool loaded;
        [DllImport(Dll)]
        static extern void FPDF_InitLibrary();
        [DllImport(Dll)]
        static extern IntPtr FPDF_LoadMemDocument(IntPtr data, int size, IntPtr pw);
        [DllImport(Dll)]
        static extern IntPtr FPDF_LoadPage(IntPtr d, int page);
        [DllImport(Dll)]
        static extern void FPDF_CloseDocument(IntPtr d);
        [DllImport(Dll)]
        static extern void FPDF_ClosePage(IntPtr p);
        [DllImport(Dll)]
        static extern IntPtr FPDFBitmap_CreateEx(int width, int height, int format, IntPtr data, int stride);
        [DllImport(Dll)]
        static extern void FPDFBitmap_Destroy(IntPtr bitmap);
        [DllImport(Dll)]
        static extern void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr pg, int x, int y, int w, int h, int rotate, int flags);
        [DllImport(Dll)]
        static extern void FPDF_DestroyLibrary();
        public static void Init()
        {
            lock (Gate)
            {
                if (!loaded)
                {
                    FPDF_InitLibrary();
                    loaded = true;
                }
            }
        }

        public static void End()
        {
            lock (Gate)
            {
                if (loaded)
                {
                    loaded = false;
                    FPDF_DestroyLibrary();
                }
            }
        }

        public static BitmapSource CropView(Sheet sheet, int pixels)
        {
            var page = sheet.FullPage();
            double factor = Math.Min(Math.Max(8, Math.Min(3700, pixels)) / Math.Max(page.DisplayWidth, page.DisplayHeight),
                page.Source.Pdf ? Double.MaxValue : 1);
            int width = Math.Max(1, (int)Math.Round(page.DisplayWidth * factor));
            int height = Math.Max(1, (int)Math.Round(page.DisplayHeight * factor));
            return Paint(page, width, height, new Rectangle(0, 0, width, height));
        }

        public static BitmapSource SheetView(Sheet sheet, bool keep, int pixels)
        {
            var size = sheet.Paper(keep);
            var box = sheet.Placement(keep);
            double ratio = Math.Max(8, Math.Min(3700, pixels)) / Math.Max(size.Width, size.Height);
            int width = Math.Max(1, (int)Math.Round(size.Width * ratio)), height = Math.Max(1, (int)Math.Round(size.Height * ratio));
            var rect = new Rectangle((int)Math.Round(box.X * ratio), (int)Math.Round(box.Y * ratio), Math.Max(1, (int)Math.Round(box.Width * ratio)), Math.Max(1, (int)Math.Round(box.Height * ratio)));
            return Paint(sheet, width, height, rect);
        }

        static BitmapSource Paint(Sheet sheet, int width, int height, Rectangle rect)
        {
            // Paint straight into WPF's owned pixel buffer while it is locked.
            // Avoid the PNG stream round-trip and its extra codec work.
            // Previews have an opaque white background. Store three color channels
            // while preserving PDFium's original BGRA antialiasing at render time.
            var image = new WriteableBitmap(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgr24, null);
            image.Lock();
            try
            {
                using (var canvas = new Bitmap(width, height, image.BackBufferStride, PixelFormat.Format24bppRgb, image.BackBuffer))
                {
                    using (var g = Graphics.FromImage(canvas))
                    {
                        g.Clear(Color.White);
                        if (!sheet.Source.Pdf)
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            Office.DrawImage(sheet, g, rect);
                        }
                    }

                    if (sheet.Source.Pdf)
                        DrawPdf(canvas, rect, sheet);
                }
                image.AddDirtyRect(new System.Windows.Int32Rect(0, 0, width, height));
            }
            finally
            {
                image.Unlock();
            }
            image.Freeze();
            return image;
        }

        static void DrawPdf(Bitmap canvas, Rectangle rect, Sheet sheet)
        {
            lock (Gate)
            {
                Init();
                var handle = GCHandle.Alloc(sheet.Source.Bytes, GCHandleType.Pinned);
                IntPtr doc = IntPtr.Zero, page = IntPtr.Zero, bitmap = IntPtr.Zero;
                BitmapData data = null;
                try
                {
                    doc = FPDF_LoadMemDocument(handle.AddrOfPinnedObject(), sheet.Source.Bytes.Length, IntPtr.Zero);
                    if (doc == IntPtr.Zero)
                        throw new InvalidDataException("无法预览此 PDF。");
                    page = FPDF_LoadPage(doc, sheet.Number - 1);
                    if (page == IntPtr.Zero)
                        throw new InvalidDataException("无法读取 PDF 页面。");
                    // Clip the PDFium buffer itself. A cropped-away edge must never bleed
                    // into the A4 margins, or allocate a scaled-up full page for a tiny crop.
                    var clip = Rectangle.Intersect(rect, new Rectangle(0, 0, canvas.Width, canvas.Height));
                    if (clip.Width <= 0 || clip.Height <= 0)
                        return;
                    var c = sheet.ViewCrop;
                    int w = Math.Max(rect.Width, checked((int)Math.Round(rect.Width / (double)c.Width)));
                    int h = Math.Max(rect.Height, checked((int)Math.Round(rect.Height / (double)c.Height)));
                    int x = Math.Min(w - rect.Width, (int)Math.Round(c.X * w));
                    int y = Math.Min(h - rect.Height, (int)Math.Round(c.Y * h));
                    data = canvas.LockBits(clip, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                    bitmap = FPDFBitmap_CreateEx(clip.Width, clip.Height, 4, data.Scan0, data.Stride);
                    if (bitmap == IntPtr.Zero)
                        throw new InvalidDataException("分配预览图像失败。");
                    FPDF_RenderPageBitmap(bitmap, page, rect.X - clip.X - x, rect.Y - clip.Y - y, w, h, sheet.Turn, 1 | 2);
                }
                finally
                {
                    if (bitmap != IntPtr.Zero)
                        FPDFBitmap_Destroy(bitmap);
                    if (data != null)
                        canvas.UnlockBits(data);
                    if (page != IntPtr.Zero)
                        FPDF_ClosePage(page);
                    if (doc != IntPtr.Zero)
                        FPDF_CloseDocument(doc);
                    handle.Free();
                }
            }
        }
    }
}
