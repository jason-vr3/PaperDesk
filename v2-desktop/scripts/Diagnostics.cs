using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

class DesktopDiagnostics {
    [STAThread] static void Main(string[] args) {
        var root = AppDomain.CurrentDomain.BaseDirectory;
        var details = new StringBuilder("轻页 PaperDesk Desktop v2.0-beta.2   ·   本地组件检查\r\n");
        using(var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) {
            if(key != null) details.AppendLine(key.GetValue("ProductName") + "  " +
                key.GetValue("CurrentBuildNumber") + "." + key.GetValue("UBR"));
        }
        details.AppendLine(Environment.Is64BitOperatingSystem?"Windows x64":"需要 64 位 Windows");
        var path = Path.Combine(root,"_internal");
        string[] files={"Qt5Core.dll","Qt5Gui.dll","Qt5Widgets.dll","QtCore.pyd","qwindows.dll",
                        "python312.dll","VCRUNTIME140.dll","MSVCP140.dll","mupdfcpp64.dll"};
        foreach(var n in files) {
            try {
                string[] hits = Directory.GetFiles(path,n,SearchOption.AllDirectories);
                if(hits.Length==0) details.AppendLine("未找到   " + n);
                foreach(var f in hits) {
                    details.AppendLine(f.Substring(root.Length) + "   " + FileVersionInfo.GetVersionInfo(f).FileVersion);
                }
            } catch(Exception) { details.AppendLine("无法读取   " + n); }
        }
        details.AppendLine("\r\n如缺失组件，请将完整的 ZIP 重新解压到空文件夹。");
        details.AppendLine("若仍失败，请提供此报告和错误提示。报告不会自动上传。");
        if(args.Length==1) { File.WriteAllText(args[0],details.ToString(), Encoding.UTF8); return; }
        var form = new Form { Width=730,Height=480,Text="轻页 • 启动诊断",StartPosition=FormStartPosition.CenterScreen };
        var box = new TextBox { ReadOnly=true,Multiline=true,Dock=DockStyle.Fill,Text=details.ToString(),ScrollBars=ScrollBars.Both };
        var save = new Button { Text="保存诊断报告",Dock=DockStyle.Bottom,Height=40 };
        save.Click += delegate {
            using(var d = new SaveFileDialog { FileName="PaperDesk-Diagnostics.txt",Filter="文本文件|*.txt"}) {
                if(d.ShowDialog()==DialogResult.OK) {
                    try { File.WriteAllText(d.FileName,box.Text,Encoding.UTF8); }
                    catch(Exception e) { MessageBox.Show(e.Message); }
                }
            }
        };
        form.Controls.Add(box);form.Controls.Add(save);
        Application.EnableVisualStyles();
        Application.Run(form);
    }
}
