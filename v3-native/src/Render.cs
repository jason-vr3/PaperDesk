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

        public static BitmapSource Freeze(Bitmap bmp)
        {
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                ms.Position = 0;
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = ms;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }

        public static BitmapSource SheetView(Sheet sheet, bool keep, int pixels)
        {
            var size = sheet.Paper(keep);
            var box = sheet.Placement(keep);
            double ratio = Math.Max(8, Math.Min(3700, pixels)) / Math.Max(size.Width, size.Height);
            int width = Math.Max(1, (int)Math.Round(size.Width * ratio)), height = Math.Max(1, (int)Math.Round(size.Height * ratio));
            var rect = new Rectangle((int)Math.Round(box.X * ratio), (int)Math.Round(box.Y * ratio), Math.Max(1, (int)Math.Round(box.Width * ratio)), Math.Max(1, (int)Math.Round(box.Height * ratio)));
            using (var canvas = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(canvas))
                {
                    g.Clear(Color.White);
                    if (!sheet.Source.Pdf)
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        using (var bmp = Office.CropBitmap(sheet, true))
                            g.DrawImage(bmp, rect);
                    }
                }

                if (sheet.Source.Pdf)
                    DrawPdf(canvas, rect, sheet);
                return Freeze(canvas);
            }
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
                    data = canvas.LockBits(new Rectangle(0, 0, canvas.Width, canvas.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                    bitmap = FPDFBitmap_CreateEx(canvas.Width, canvas.Height, 4, data.Scan0, data.Stride);
                    if (bitmap == IntPtr.Zero)
                        throw new InvalidDataException("分配预览图像失败。");
                    FPDF_RenderPageBitmap(bitmap, page, rect.X, rect.Y, rect.Width, rect.Height, sheet.Turn, 1 | 2);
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
