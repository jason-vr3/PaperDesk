using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Markup;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;

[assembly: AssemblyTitle("PaperDesk Native")]
[assembly: AssemblyDescription("Windows 本机 PDF 整理工具 · AI 辅助开发")]
[assembly: AssemblyProduct("轻页 PaperDesk Native")]
[assembly: AssemblyCompany("jason-vr3")]
[assembly: AssemblyCopyright("© 2026 jason-vr3")]
[assembly: AssemblyVersion("3.0.0.3")]
[assembly: AssemblyFileVersion("3.0.0.3")]
[assembly: AssemblyInformationalVersion("3.0-beta.3")]
namespace PaperDesk
{
    internal static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint flags);
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                if (args.Length > 0 && args[0] == "--self-check")
                    return SelfCheck.Run(args.Length > 1 ? args[1] : "test-output");
                if (args.Length > 0 && args[0] == "--diagnose")
                {
                    var diag = Diagnosis();
                    if (args.Length > 1)
                        File.WriteAllText(args[1], diag, Encoding.UTF8);
                    else
                        MessageBoxW(IntPtr.Zero, diag, "轻页 · 环境检查", 0x40);
                    return 0;
                }

                return Start(args);
            }
            catch (Exception e)
            {
                if (args.Length > 0 && args[0] == "--self-check")
                {
                    var dir = args.Length > 1 ? args[1] : "test-output";
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir, "report.txt"), e.ToString(), Encoding.UTF8);
                }
                else
                    MessageBoxW(IntPtr.Zero, "无法启动轻页。请完整解压软件，并检查系统的 .NET Framework 4.6.2 或更新版本及 WPF 桌面组件。\n\n" + Diagnosis() + "\n" + e.GetBaseException().Message, "轻页 · 启动检查", 0x10);
                return 1;
            }
        }

        static int Start(string[] args)
        {
            var app = new Application();
            app.DispatcherUnhandledException += (s, e) =>
            {
                if (e.Exception is OutOfMemoryException)
                    return;
                MessageBox.Show(e.Exception.GetBaseException().Message, "轻页 · 无法完成操作", MessageBoxButton.OK, MessageBoxImage.Warning);
                e.Handled = true;
            };
            var win = new Workbench();
            bool received = false;
            win.View.ContentRendered += (s, e) =>
            {
                if (!received && args.Length > 0)
                {
                    received = true;
                    win.Import(args.Where(File.Exists).ToArray(), false);
                }
            };
            return app.Run(win.View);
        }

        public static string Diagnosis()
        {
            var b = new StringBuilder("PaperDesk Native v3.0-beta.3 · x64\n");
            b.AppendLine(Environment.OSVersion.VersionString);
            b.AppendLine(".NET CLR " + Environment.Version + " · " + (Environment.Is64BitProcess ? "x64" : "x86"));
            foreach (string f in new[]
            {
                "pdfium.dll",
                "itextsharp.dll",
                "BouncyCastle.Cryptography.dll"
            }

            )
            {
                var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, f);
                b.AppendLine(f + "    " + (File.Exists(path) ? (new FileInfo(path).Length / 1024) + " KB" : "缺少文件"));
            }

            try
            {
                Render.Init();
                b.AppendLine("PDFium 加载成功");
            }
            catch (Exception e)
            {
                b.AppendLine("PDFium 加载失败 · " + e.GetType().Name);
            }

            return b.ToString();
        }
    }
}
