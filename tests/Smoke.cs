using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace RepoTry
{
    // Only the test executable contains these fixtures. It never takes a cleanup target.
    internal static class Smoke
    {
        static string root;
        static int checks;
        static void Expect(bool result, string label)
        {
            if (!result) throw new InvalidOperationException("FAIL " + label);
            Console.WriteLine("PASS " + label);
            ++checks;
        }
        static string Full(string rel) { return Path.Combine(root,rel.Replace('/', '\\')); }
        static void Put(string path, int kib)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Full(path)));
            using (var f = new FileStream(Full(path), FileMode.CreateNew, FileAccess.Write))
                f.SetLength(kib * 1024L);
        }
        static void Git(string folder, string args)
        {
            using (var p = Process.Start(new ProcessStartInfo("git.exe", args) {
                WorkingDirectory = Full(folder), UseShellExecute = false, CreateNoWindow = true }))
            {
                p.WaitForExit();
                if (p.ExitCode != 0) throw new Exception("Fixture Git command failed");
            }
        }
        static void Repo(string name, string marker, string ignore)
        {
            Put(name + "/" + marker, 0);
            File.WriteAllText(Full(name + "/.gitignore"), ignore.Replace(" ", "/\n") + "/\n");
            Git(name, "init -q");
        }
        static void Prepare()
        {
            Repo("atlas-web","package.json","node_modules coverage dist");
            Put("atlas-web/package-lock.json",0);
            Put("atlas-web/node_modules/table/lib.js",5460);
            Put("atlas-web/node_modules/.package-lock.json",2);
            Put("atlas-web/coverage/index.html",512);
            Put("atlas-web/dist/portable.zip",2150);
            Repo("forge-core","Cargo.toml","target");
            Put("forge-core/target/debug/tool.rlib",4680);
            Repo("note-studio","App.csproj","bin obj TestResults");
            Put("note-studio/obj/Debug/fields.obj",3310);
            Put("note-studio/obj/Release/app.AssemblyInfo.cs",1);
            Put("note-studio/bin/Release/App.exe",1290);
            Put("note-studio/TestResults/output.trx",224);
            Repo("table-lab","pyproject.toml",".pytest_cache __pycache__ .venv");
            Put("table-lab/.pytest_cache/log.json",416);
            Put("table-lab/src/__pycache__/tables.pyc",1190);
            Put("table-lab/.venv/pyvenv.cfg",1900);
            Put("table-lab/parser.spec",1);
            Put("table-lab/build/parser/PYZ-00.pyz",1850);
            Put("table-lab/build/parser/warn-parser.txt",4);
            Put("table-lab/dist/parser.exe",650);
            Put("atlas-web/.next/cache/webpack/client/0.pack",950);
            Put("atlas-web/.next/standalone/server.js",2);
            File.AppendAllText(Full("table-lab/.gitignore"),"build/\ndist/\n");
            File.AppendAllText(Full("atlas-web/.gitignore"),".next/\n");
            Repo("orbit-cli","package.json","coverage node_modules");
            Put("orbit-cli/coverage/test.json",700);
            Git("orbit-cli","add -f -- coverage/test.json");
            Put("orbit-cli/node_modules/src.js",256);
            Repo("handwritten","package.json","dist");
            Put("handwritten/coverage/state.json",180);
            Repo("pinned","pyproject.toml",".pytest_cache");
            Put("pinned/.pytest_cache/history.json",155);
            Put("pinned/.repotrykeep",0);
            Repo("secure-data","pom.xml","target");
            Put("secure-data/target/local.sqlite",160);
            Put("outside/node_modules/ignored.js",0);
            Put("handwritten/src/data.cs",2);
        }

        static void Render(Workspace pane, int width, int height, string file)
        {
            var view = pane.View;
            view.Measure(new Size(width,height));
            view.Arrange(new Rect(0,0,width,height));
            view.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(new Action(delegate { }), DispatcherPriority.ApplicationIdle);
            view.UpdateLayout();
            var image = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            image.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var output = File.Open(Full(file), FileMode.CreateNew)) encoder.Save(output);
        }

        // Render and exercise controls offscreen. No Window or file operation is created.
        static void Language(ScanReport report)
        {
            Expect(DesktopText.UseEnglish(null, "en") && !DesktopText.UseEnglish(null, "zh") &&
                DesktopText.UseEnglish("en", "zh") && !DesktopText.UseEnglish("zh-CN", "en"), "desktop language preference");
            var pane = new Workspace(true);
            pane.Apply("Projects", report);
            var rows = (DataGrid)pane.View.FindName("Rows");
            var sources = rows.Items.Cast<Entry>().ToList();
            Expect(sources.All(e => e.Eligible ? e.Status == "Eligible · Git ignored" :
                e.Status.StartsWith("Protected · ") && !e.Status.Contains(e.Value.Block)), "English eligibility and protection reasons");
            Expect(sources.Any(e => e.Status.Contains(".repotrykeep")) && sources.Any(e => e.Status.Contains("Tracked in Git index")),
                "marker and tracked-file explanations");
            Expect(DesktopText.EnglishReason("复核未通过 · 目录内容已变化，请重新扫描") == "Skipped after recheck · Folder changed. Scan again.",
                "English recheck failure");
            Expect(DesktopText.EnglishReason("跳过链接或离线目录 示例/含 Git 跟踪文件") == "Skipped link or offline folder 示例/含 Git 跟踪文件",
                "warning paths are never translated");
            Expect(pane.FailureMessage("系统未确认回收站操作成功。").Contains("Windows did not confirm") &&
                pane.RecoveryMessage.Contains("Restore if available"), "English failure and conditional recovery");
            Expect(pane.ReviewMessage.Contains("hidden by filters") && pane.ReviewMessage.Contains("Recovery depends"),
                "confirmation mentions hidden selections and recovery limits");
            Render(pane,1250,810,"desktop-en.png");
            Render(pane,930,610,"compact-en.png");
            var review = (Button)pane.View.FindName("Review");
            Expect((string)review.Content == "Review selection" && !review.IsEnabled, "English review starts disabled");
            sources.First(e => e.Eligible).Mark = true;
            ((ComboBox)pane.View.FindName("Kind")).SelectedIndex = 7;
            Expect(((TextBlock)pane.View.FindName("Selected")).Text.Contains("1 hidden by filters"), "English hidden selection count");
            ((Button)pane.View.FindName("Clear")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(!report.Items.Any(e => e.Selected), "English clear preserves protected folders");
            foreach (bool english in new[] { false, true })
            {
                var ui = english ? pane : new Workspace(false);
                bool accepted = false;
                Button cancel;
                var panel = ui.DialogContent(ui.ReviewMessage, new[] { "synthetic/output" }, true, () => accepted = true, out cancel);
                panel.Measure(new Size(440,260));
                panel.Arrange(new Rect(0,0,440,260));
                panel.UpdateLayout();
                var buttons = (StackPanel)panel.Children[1];
                var confirm = (Button)buttons.Children[1];
                Expect((string)cancel.Content == (english ? "Cancel" : "取消") && cancel.IsCancel &&
                    (string)confirm.Content == (english ? "Move to Recycle Bin" : "确认移入回收站") && !confirm.IsDefault,
                    "explicit confirmation only " + english);
                Expect(buttons.ActualWidth <= 440 && panel.Children[2].RenderSize.Height > 30,
                    "compact dialog fits actions and folder list " + english);
                cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Expect(!accepted, "cancel does not confirm " + english);
                confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Expect(accepted, "explicit button triggers mock only " + english);
            }
        }

        static void Interaction(ScanReport report)
        {
            var pane = new Workspace();
            pane.Apply("Projects", report);
            Func<string,Button> button = name => (Button)pane.View.FindName(name);
            var rows = (DataGrid)pane.View.FindName("Rows");
            var search = (TextBox)pane.View.FindName("Search");
            var repos = (ListBox)pane.View.FindName("Repos");
            var kind = (ComboBox)pane.View.FindName("Kind");
            var age = (ComboBox)pane.View.FindName("Age");
            Expect(!button("Review").IsEnabled, "no initial selection");
            Render(pane,1250,810,"desktop.png");
            Render(pane,930,610,"compact.png");
            search.Text = "atlas-web";
            Expect(rows.Items.Count == 4, "project search");
            button("Pick").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(report.Items.Count(x => x.Selected) == 3 && report.Items.All(x => !x.Selected || x.Allowed), "select visible candidates only");
            search.Text = "";
            kind.SelectedIndex = 7;
            Expect(rows.Items.Count > 0 && rows.Items.Cast<Entry>().All(x => !x.Eligible), "protected filter");
            Expect(!button("Pick").IsEnabled, "cannot select protected results");
            kind.SelectedIndex = 0;
            age.SelectedIndex = 3;
            Expect(rows.Items.Count == 0, "age filter");
            age.SelectedIndex = 0;
            repos.SelectedIndex = 1;
            Expect(rows.Items.Cast<Entry>().Select(x => x.Project).Distinct().Count() == 1, "repository filter");
            button("Clear").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(!button("Review").IsEnabled && !report.Items.Any(x => x.Selected), "clear across filters");
            ((TextBox)pane.View.FindName("Root")).Text = "Other";
            Expect(rows.Items.Count == 0, "root change invalidates results");
        }

        static void NestedProjects()
        {
            Repo("outer", "pyproject.toml", "dist");
            Repo("outer/child", "package.json", "COVERAGE");
            Put("outer/child/coverage/data.json", 1);
            Git("outer/child", "config core.ignoreCase true");
            Func<Artifact> scan = () => Engine.Scan(Full("outer"), CancellationToken.None, null).Items.Single();
            string reason;
            var cache = scan();
            Expect(cache.Allowed && Engine.Recheck(cache, out reason), "local ignore rules apply in a nested project");

            Git("outer/child", "config core.ignoreCase false");
            Expect(!Engine.Recheck(cache, out reason) && !scan().Allowed,
                "respect case-sensitive ignore rules on scan and recheck");
            File.WriteAllText(Full("outer/child/.gitignore"), "coverage/\n!COVERAGE/\n");
            cache = scan();
            Expect(cache.Allowed && Engine.Recheck(cache, out reason),
                "ignore a case-mismatched exception only when Git does");

            // git add can silently skip an embedded repository. Populate the
            // parent index explicitly and check that it contains the fixture.
            Git("outer", "update-index --add -- child/coverage/data.json");
            Git("outer", "ls-files --error-unmatch -- child/coverage/data.json");
            var blocked = scan();
            Expect(!blocked.Allowed && !Engine.Recheck(cache, out reason) && reason.Contains("上级仓库") &&
                DesktopText.EnglishReason(blocked.Block) == "Tracked in a parent repository's Git index",
                "protect artifacts tracked by a scanned parent even when the child ignores them");
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "RepoTry-" + Guid.NewGuid().ToString("N"))).FullName;
                Console.WriteLine("Fixture: " + root);
                Prepare();
                var timer = Stopwatch.StartNew();
                var report = Engine.Scan(root, CancellationToken.None, delegate { });
                Console.WriteLine("Scan: " + timer.ElapsedMilliseconds + " ms");
                foreach (var a in report.Items)
                    Console.WriteLine(a.Path.Substring(root.Length + 1) + " " + (a.Block ?? "selectable"));
                Expect(report.RepoCount == 8 && report.Warnings.Count == 0, "discover eight synthetic local repositories");
                Expect(!report.Items.Any(x => x.Path.StartsWith(Full("outside"))), "ignore non-repositories");
                Func<string,Artifact> entry = rel => report.Items.Single(x => x.Path == Full(rel));
                string reason;
                foreach (var path in new[] {"atlas-web/node_modules", "atlas-web/coverage", "table-lab/.pytest_cache", "atlas-web/.next/cache", "table-lab/build",
                    "table-lab/src/__pycache__", "note-studio/obj", "note-studio/TestResults", "forge-core/target"})
                    Expect(Engine.Recheck(entry(path), out reason), "eligible and unchanged " + path);
                foreach (var path in new[] {"atlas-web/dist", "orbit-cli/coverage", "orbit-cli/node_modules", "table-lab/dist",
                    "handwritten/coverage", "note-studio/bin", "pinned/.pytest_cache", "secure-data/target", "table-lab/.venv"})
                    Expect(!entry(path).Allowed && !Engine.Recheck(entry(path), out reason), "protected " + path);
                Interaction(report);
                Language(report);
                NestedProjects();
                var cache = entry("table-lab/.pytest_cache");
                Expect(Workspace.RecycleOne(cache) != null && Directory.Exists(cache.Path), "cannot recycle unselected directory");
                Put("atlas-web/coverage/later.json",1);
                Expect(!Engine.Recheck(entry("atlas-web/coverage"), out reason), "reject a new file after preview");
                Put("table-lab/build/parser/setup.exe",1);
                Expect(!Engine.Recheck(entry("table-lab/build"), out reason), "protect new packaging deliverable");
                Put("forge-core/.repotrykeep",0);
                Expect(!Engine.Recheck(entry("forge-core/target"), out reason), "honor keep marker added after preview");
                Git("note-studio","add -f -- obj/Debug/fields.obj");
                Expect(!Engine.Recheck(entry("note-studio/obj"), out reason), "reject newly tracked artifact");
                var cancellation = new CancellationToken(true);
                bool cancelled = false;
                try { Engine.Scan(root, cancellation, delegate { }); }
                catch (OperationCanceledException) { cancelled = true; }
                Expect(cancelled, "cancel a scan");
                if (args.Length == 1 && args[0] == "--recycle-fixture")
                {
                    cache.Selected = true;
                    string outcome = Workspace.RecycleOne(cache);
                    Expect(outcome == null && !Directory.Exists(cache.Path), "recycle one newly created synthetic cache");
                    Expect(File.Exists(Full("table-lab/pyproject.toml")) && File.Exists(Full("atlas-web/dist/portable.zip")),
                        "retain sibling project and release files");
                }
                Console.WriteLine(checks + " checks passed");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
