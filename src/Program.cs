using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;

[assembly: AssemblyTitle("RepoTry")]
[assembly: AssemblyDescription("Git workspace disk usage and build artifact review")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyFileVersion("0.1.0.0")]

namespace RepoTry
{
    internal static class Program
    {
        [STAThread]
        internal static int Main(string[] args)
        {
            if (args.Length != 0)
            {
                if (args.Length != 4 || args[0] != "--scan" || args[2] != "--report")
                {
                    Console.Error.WriteLine("Usage: RepoTry --scan <root> --report <new.json>");
                    return 2;
                }
                try
                {
                    string root = Path.GetFullPath(args[1]);
                    var report = Engine.Scan(root, CancellationToken.None, delegate { });
                    WriteReport(report, root, Path.GetFullPath(args[3]));
                    return report.Warnings.Count == 0 ? 0 : 3;
                }
                catch
                {
                    Console.Error.WriteLine("Scan failed. Check the root and choose a new .json file in a writable folder outside the scan.");
                    return 1;
                }
            }
            var app = new Application();
            bool english = DesktopText.UseEnglish(Environment.GetEnvironmentVariable("REPOTRY_LANGUAGE"),
                System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
            var pane = new Workspace(english);
            var window = new Window {
                Content = pane.View, Title = english ? "RepoTry   ·   Build outputs" : "RepoTry   ·   开发目录清理",
                MinWidth = 930, MinHeight = 610, Width = Math.Min(SystemParameters.WorkArea.Width, 1250),
                Height = Math.Min(SystemParameters.WorkArea.Height, 835),
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            window.Closing += (s,e) => e.Cancel = !pane.CanClose();
            return app.Run(window);
        }

        // The command line is deliberately limited to scans. Never change an existing report.
        static void WriteReport(ScanReport scan, string root, string dest)
        {
            string prefix = root.TrimEnd('\\') + "\\";
            if (!dest.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                dest.IndexOf(':', 2) >= 0 || dest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new IOException();
            var json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
            string body = json.Serialize(new {
                version = "0.1.0", repositories = scan.RepoCount, warnings = scan.Warnings.Count,
                logicalBytes = scan.Items.Sum(x => x.Bytes),
                selectableBytes = scan.Items.Where(x => x.Allowed).Sum(x => x.Bytes),
                items = scan.Items.OrderByDescending(x => x.Bytes).Select(x => new {
                    repository = x.Repo.Length < prefix.Length ? "." : x.Repo.Substring(prefix.Length),
                    directory = x.Path.Substring(x.Repo.Length + 1),
                    category = x.Kind.ToString(), bytes = x.Bytes, files = x.Files,
                    lastWriteUtc = x.LastUtc.ToString("o"), selectable = x.Allowed, protection = x.Block
                }).ToArray()
            });
            using (var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(output, new UTF8Encoding(false))) writer.WriteLine(body);
        }
    }
}
