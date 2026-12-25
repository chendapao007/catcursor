// Cat cursor Lite - entry point.
// A ~1 MB Windows tray app that hosts the original Cat cursor animation engine (cat_lib.js)
// in the WebView2 runtime that already ships with Windows 11.
using System;
using System.Threading;
using System.Windows.Forms;

namespace CatCursorLite
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            string mutexName = "Cat cursor Lite single instance";
            // Test hook: lets an automated test run a second instance alongside the user's one.
            string inst = Environment.GetEnvironmentVariable("CC_TEST_INSTANCE");
            if (!string.IsNullOrEmpty(inst)) mutexName += " " + inst;
            using (Mutex mutex = new Mutex(true, mutexName, out created))
            {
                if (!created) return;

                // Transparent default background from the very first frame (prevents a white flash).
                Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", "0x00000000");

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    try { CursorHider.Show(); } catch { }
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    try { CursorHider.Show(); } catch { }
                };
                AppDomain.CurrentDomain.ProcessExit += delegate(object s, EventArgs e)
                {
                    try { CursorHider.Show(); } catch { }
                };

                TrayContext ctx = new TrayContext();
                try
                {
                    Application.Run(ctx);
                }
                finally
                {
                    try { CursorHider.Show(); } catch { }
                    GC.KeepAlive(mutex);
                }
            }
        }
    }
}