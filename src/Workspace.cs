using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using FolderBrowserDialog = System.Windows.Forms.FolderBrowserDialog;

namespace RepoTry
{
    internal sealed class Entry : INotifyPropertyChanged
    {
        internal readonly Artifact Value;
        readonly Action changed;
        public Entry(Artifact value, Action callback) { Value = value; changed = callback; }
        public string Full { get { return Value.Path; } }
        public string Project { get { return Path.GetFileName(Value.Repo); } }
        public string Relative { get { return Value.Path.Substring(Value.Repo.Length + 1); } }
        public string Group { get { return Workspace.Groups[(int)Value.Kind]; } }
        public string Amount { get { return Workspace.Bytes(Value.Bytes); } }
        public long Size { get { return Value.Bytes; } }
        public DateTime Stamp { get { return Value.LastUtc; } }
        public string Date { get { return Stamp == DateTime.MinValue ? "未知" : Stamp.ToLocalTime().ToString("yyyy-MM-dd"); } }
        public bool Eligible { get { return Value.Allowed; } }
        public string Color { get { return Eligible ? "#076D61" : "#8B521A"; } }
        public string Status { get { return Eligible ? "可选 · Git 已忽略" : "保护 · " + Value.Block; } }
        public event PropertyChangedEventHandler PropertyChanged;
        public bool Mark
        {
            get { return Value.Selected; }
            set
            {
                if (!Eligible || Value.Selected == value) return;
                Value.Selected = value;
                if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("Mark"));
                changed();
            }
        }
    }

    internal sealed class Project
    {
        public string Label { get; set; }
        public string Hint { get; set; }
        public string Amount { get; set; }
    }

    internal sealed class Workspace
    {
        internal static readonly string[] Groups = { "构建", "测试", "缓存", "依赖", "发布" };
        static readonly string[] Colors = { "#76DECC", "#FAC56A", "#B69EFA", "#68B5FA", "#FA9983" };
        static readonly int[] Days = { 0, 7, 30, 90 };
        internal readonly UserControl View;
        T UI<T>(string name) where T : class { return (T)View.FindName(name); }
        Button Btn(string name) { return UI<Button>(name); }
        TextBlock Label(string name) { return UI<TextBlock>(name); }
        readonly TextBox root, search;
        readonly DataGrid rows;
        readonly ComboBox kind, age;
        readonly ListBox repos;
        ScanReport report;
        List<Entry> entries = new List<Entry>(), visible = new List<Entry>();
        CancellationTokenSource cancel;
        bool recycling, changing;
        string previousRoot;
        long previousSize;
        string completion = "仅扫描本地 Git 仓库。移入回收站不会立即腾出磁盘空间。";

        internal static string Bytes(long value)
        {
            string[] units = { "B", "KiB", "MiB", "GiB", "TiB" };
            int unit = 0;
            double n = value;
            while (n >= 1024 && unit < units.Length-1) { n /= 1024; unit++; }
            return n.ToString(unit == 0 ? "0" : "0.##") + " " + units[unit];
        }

        internal Workspace()
        {
            using (var markup = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                View = (UserControl)XamlReader.Load(markup);
            root = UI<TextBox>("Root");
            search = UI<TextBox>("Search");
            rows = UI<DataGrid>("Rows");
            kind = UI<ComboBox>("Kind");
            age = UI<ComboBox>("Age");
            repos = UI<ListBox>("Repos");
            rows.PreviewKeyDown += (s,e) => {
                var entry = rows.SelectedItem as Entry;
                if (entry == null) return;
                if (e.Key == Key.Space) { e.Handled = true; entry.Mark = !entry.Mark; }
                if (e.Key == Key.Enter) { e.Handled = true; Details(entry); }
            };
            rows.MouseDoubleClick += (s,e) => {
                var row = ItemsControl.ContainerFromElement(rows, e.OriginalSource as DependencyObject) as DataGridRow;
                if (row != null && rows.CurrentColumn != null && rows.CurrentColumn.DisplayIndex != 0)
                    Details((Entry)row.Item);
            };
            kind.ItemsSource = new[] { "全部类型" }.Concat(Groups).Concat(new[] { "仅可勾选", "仅已保护" }).ToList();
            age.ItemsSource = new[] { "全部时间", "闲置 7 天", "闲置 30 天", "闲置 90 天" };
            kind.SelectedIndex = age.SelectedIndex = 0;
            kind.SelectionChanged += (s,e) => Filter();
            age.SelectionChanged += (s,e) => Filter();
            repos.SelectionChanged += (s,e) => Filter();
            search.TextChanged += (s,e) => Filter();
            root.TextChanged += (s,e) => {
                if (report == null || changing) return;
                report = null;
                entries.Clear();
                repos.ItemsSource = null;
                Label("RepoTitle").Text = "项目";
                Label("EmptyTitle").Text = "扫描新的工作区";
                Label("EmptyInfo").Text = "按 Enter 开始扫描，原有选择已清空。";
                completion = "准备扫描";
                Filter();
            };
            root.KeyDown += (s,e) => { if (e.Key == Key.Enter && cancel == null) Start(); };
            Btn("Scan").Click += (s,e) => Start();
            Btn("Browse").Click += (s,e) => Browse();
            Btn("Pick").Click += (s,e) => SetMany(visible, true);
            Btn("Clear").Click += (s,e) => SetMany(entries, false);
            Btn("Review").Click += (s,e) => Review();
            Btn("Warnings").Click += (s,e) => Dialog("未完整检查的目录", "以下内容不会被自动选中。", report.Warnings, false);
            Btn("Help").Click += (s,e) => Dialog("保护说明", "只处理你明确选择并再次确认的开发产物。", new[] {
                "扫描本地固定磁盘。只选择自己信任的 Git 仓库，关闭构建、测试和包管理进程后再操作。",
                "可勾选表示目录通过了项目标记、文件和 Git 检查。被忽略的文件也可能有用，请在复核时逐项确认。",
                "发布目录、已跟踪内容、链接、无法读取的项目和缺少必要依据的目录会受到保护。设置 .repotrykeep 可额外保留项目。",
                "双击目录或按 Enter 查看详情，空格勾选。筛选不会清除已勾选项。闲置天数按最近写入计算，不代表上次使用时间。",
                "缺少系统安装的 Git for Windows 2.43+ 时只能浏览。不会联网安装依赖，也不会执行项目脚本。",
                "回收后可在 Windows 回收站检查并还原。逻辑大小不等于可用空间增量，释放空间需自行处理回收站。"
            }, false);
            Filter();
        }

        void Browse()
        {
            using (var picker = new FolderBrowserDialog())
            {
                picker.Description = "选择本地 Git 仓库或包含多个仓库的目录";
                picker.ShowNewFolderButton = false;
                if (picker.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                root.Text = picker.SelectedPath;
            }
            Start();
        }

        internal bool CanClose()
        {
            if (recycling) return false;
            if (cancel != null) cancel.Cancel();
            return true;
        }

        void Controls()
        {
            bool ready = cancel == null && !recycling;
            foreach (string name in new[] { "Browse", "Root", "Kind", "Age", "Search", "Rows", "Repos", "Help" })
                UI<Control>(name).IsEnabled = ready;
            Btn("Scan").IsEnabled = !recycling;
            Btn("Scan").Content = cancel != null ? "取消扫描" : (report == null ? "开始扫描" : "重新扫描");
            Btn("Warnings").Visibility = ready && report != null && report.Warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (report != null) Btn("Warnings").Content = "扫描提示 " + report.Warnings.Count;
            Btn("Pick").IsEnabled = ready && visible.Any(x => x.Eligible && !x.Mark);
            Btn("Review").IsEnabled = Btn("Clear").IsEnabled = ready && entries.Any(x => x.Mark);
        }

        async void Start()
        {
            if (recycling) return;
            if (cancel != null) { cancel.Cancel(); Btn("Scan").Content = "正在取消"; return; }
            if (String.IsNullOrWhiteSpace(root.Text)) { Browse(); return; }
            string input = root.Text.Trim().Trim('"');
            cancel = new CancellationTokenSource();
            var cancellation = cancel.Token;
            SetMany(entries, false);
            Label("Status").Text = "正在查找开发产物…";
            var timer = Stopwatch.StartNew();
            try
            {
                var results = await Task.Run(() => Engine.Scan(input, cancellation, path => {
                    if (timer.ElapsedMilliseconds < 140) return;
                    timer.Restart();
                    View.Dispatcher.BeginInvoke(new Action(() => {
                        if (cancel != null && cancel.Token == cancellation) Label("Status").Text = "正在检查  " + path;
                    }));
                }), cancellation);
                cancellation.ThrowIfCancellationRequested();
                Apply(input, results);
            }
            catch (OperationCanceledException) { completion = "扫描已取消。未使用部分结果，原有勾选已清空。"; }
            catch (Exception ex) { completion = "扫描未完成 · " + ex.Message; }
            finally
            {
                cancel.Dispose();
                cancel = null;
                Update();
            }
        }

        internal void Apply(string input, ScanReport results)
        {
            changing = true;
            root.Text = input;
            report = results;
            entries = results.Items.OrderByDescending(x => x.Bytes).Select(x => new Entry(x, Update)).ToList();
            var total = entries.Sum(x => x.Size);
            var projects = entries.GroupBy(x => x.Value.Repo).OrderByDescending(g => g.Sum(x => x.Size))
                .Select(g => new Project { Hint = g.Key, Label = Path.GetFileName(g.Key), Amount = Bytes(g.Sum(x => x.Size)) }).ToList();
            projects.Insert(0, new Project { Label = "全部项目", Amount = Bytes(total) });
            Label("RepoTitle").Text = "项目   " + (projects.Count - 1);
            repos.ItemsSource = projects;
            repos.SelectedIndex = 0;
            search.Text = "";
            kind.SelectedIndex = age.SelectedIndex = 0;
            completion = "已检查 " + results.RepoCount + " 个仓库 · 识别 " + entries.Count + " 个目录";
            if (results.Warnings.Count > 0) completion += " · 存在未读范围";
            if (String.Equals(previousRoot, input, StringComparison.OrdinalIgnoreCase) && results.Warnings.Count == 0)
            {
                long delta = total - previousSize;
                completion += " · 较上次扫描 " + (delta > 0 ? "+" : delta < 0 ? "−" : "") + Bytes(Math.Abs(delta));
            }
            if (previousRoot == null) completion += " · 双击目录查看详情";
            previousRoot = results.Warnings.Count == 0 ? input : null;
            previousSize = total;
            changing = false;
            Filter();
        }

        void Filter()
        {
            if (changing) return;
            Label("Placeholder").Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            var project = repos.SelectedItem as Project;
            int k = kind.SelectedIndex;
            string needle = search.Text.Trim();
            int days = Days[Math.Max(0, age.SelectedIndex)];
            visible = entries.Where(x =>
                (project == null || project.Hint == null || project.Hint == x.Value.Repo) &&
                (k <= 0 || k == (int)x.Value.Kind + 1 || (k == 6 && x.Eligible) || (k == 7 && !x.Eligible)) &&
                (days == 0 || (x.Stamp != DateTime.MinValue && x.Stamp <= DateTime.UtcNow.AddDays(-days))) &&
                (x.Project + "/" + x.Relative).IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            rows.ItemsSource = visible;
            UI<StackPanel>("Empty").Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (report != null && visible.Count == 0)
            {
                Label("EmptyTitle").Text = entries.Count > 0 ? "没有匹配项" : "没有发现可识别的产物";
                Label("EmptyInfo").Text = entries.Count > 0 ? "试试其它项目、类型或时间范围。" :
                    report.Warnings.Count > 0 ? "点击下方扫描提示查看未检查的范围。" : "请确认目录内有本地 Git 仓库及对应的项目文件。";
            }
            long bytes = visible.Sum(x => x.Size);
            long selectable = visible.Where(x => x.Eligible).Sum(x => x.Size);
            Label("Total").Text = Bytes(bytes);
            Label("Eligible").Text = "可勾选   " + Bytes(selectable);
            Label("Protected").Text = "已保护   " + Bytes(bytes - selectable);
            var chart = UI<Grid>("Chart");
            var legend = UI<WrapPanel>("Legend");
            chart.Children.Clear();
            chart.ColumnDefinitions.Clear();
            legend.Children.Clear();
            for (int i = 0; i < Groups.Length; i++)
            {
                long amount = visible.Where(x => (int)x.Value.Kind == i).Sum(x => x.Size);
                var brush = (Brush)new BrushConverter().ConvertFromString(Colors[i]);
                if (amount > 0)
                {
                    chart.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((double)amount / bytes * 100, GridUnitType.Star) });
                    var bar = new Border { Background = brush, Margin = new Thickness(0,0,2,0), CornerRadius = new CornerRadius(2) };
                    Grid.SetColumn(bar, chart.ColumnDefinitions.Count-1);
                    chart.Children.Add(bar);
                }
                var group = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,0,19,0) };
                group.Children.Add(new Border { Background = brush, Width = 9, Height = 9, CornerRadius = new CornerRadius(3), Margin = new Thickness(0,0,7,0) });
                group.Children.Add(new TextBlock { Text = Groups[i] + "  " + Bytes(amount), FontSize = 13, Foreground = Brushes.White });
                legend.Children.Add(group);
            }
            Update();
        }

        void SetMany(IEnumerable<Entry> items, bool flag)
        {
            changing = true;
            foreach (var entry in items) entry.Mark = flag;
            changing = false;
            Update();
        }

        void Update()
        {
            if (changing) return;
            var selected = entries.Where(e => e.Mark).ToList();
            int hidden = selected.Count - visible.Count(x => x.Mark);
            Label("Selected").Text = "已选 " + selected.Count + " 个目录   " + Bytes(selected.Sum(e => e.Size)) +
                (hidden > 0 ? "  （含筛选外 " + hidden + " 项）" : "");
            if (!recycling && cancel == null)
            {
                Label("Status").Text = completion;
                Label("Status").ToolTip = completion;
            }
            Controls();
        }

        void Details(Entry item)
        {
            var tips = new[] {
                "使用原来的编译或打包流程重建。请确认产物没有被手动修改或用于交付。",
                "测试报告可能包含仅有的故障线索，请先保存需要对比的历史结果。",
                "重新运行工具通常会生成缓存，下一次运行可能更慢。",
                "重新安装可能需要网络、私有源或指定版本。锁文件存在并不保证能重新安装。",
                "这里可能保存安装包、签名产物或发布副本，请单独核实备份。"
            };
            Dialog(item.Project + " · " + item.Group, item.Status, new[] {
                item.Full, item.Amount + " · 已统计 " + item.Value.Files + " 个文件 · 最近写入 " + item.Date,
                tips[(int)item.Value.Kind], "可复制上方路径到文件资源管理器核对。目录大小按文件逻辑长度合计。"
            }, false);
        }

        bool Dialog(string title, string message, IEnumerable<string> lines, bool confirm)
        {
            var panel = new DockPanel { Margin = new Thickness(20) };
            var popup = new Window {
                Owner = Window.GetWindow(View), Title = title, Content = panel, Width = 720, Height = 490,
                MinHeight = 340, MinWidth = 500, FontFamily = View.FontFamily, FontSize = 14,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var note = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 16,
                FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,14) };
            DockPanel.SetDock(note, Dock.Top);
            panel.Children.Add(note);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,14,0,0) };
            DockPanel.SetDock(buttons, Dock.Bottom);
            panel.Children.Add(buttons);
            var close = new Button { Content = confirm ? "取消" : "关闭", IsCancel = true, MinWidth = 100, Height = 40, Style = (Style)View.FindResource(typeof(Button)) };
            buttons.Children.Add(close);
            if (confirm)
            {
                var ok = new Button { Content = "确认移入回收站", Margin = new Thickness(12,0,0,0),
                    Background = new SolidColorBrush(Color.FromRgb(155,54,32)), Style = (Style)View.FindResource("Go") };
                ok.Click += (s,e) => popup.DialogResult = true;
                buttons.Children.Add(ok);
            }
            panel.Children.Add(new TextBox { Text = String.Join("\r\n\r\n", lines), IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(12) });
            popup.Loaded += (s,e) => close.Focus();
            return popup.ShowDialog() == true;
        }

        internal static string RecycleOne(Artifact item)
        {
            if (!item.Selected || !item.Allowed || String.IsNullOrWhiteSpace(item.Signature)) return "未选择或受保护";
            string why;
            if (!Engine.Recheck(item, out why)) return "复核未通过 · " + why;
            Recycle.Send(item.Path);
            return null;
        }

        async void Review()
        {
            if (cancel != null || recycling) return;
            var picked = entries.Where(x => x.Mark && x.Eligible).ToList();
            if (picked.Count == 0) return;
            string title = "复核 " + picked.Count + " 个目录 · " + Bytes(picked.Sum(x => x.Size));
            if (!Dialog(title, "请先停止构建和测试，逐项确认下列目录可以重建。包含筛选外的所有已选项。"
                + "移入系统回收站不会立即释放空间，恢复能力取决于系统设置。",
                picked.Select(x => x.Project + " · " + x.Group + " · " + x.Amount + " · " + x.Value.Files + " 个文件\r\n" + x.Full), true))
                return;
            recycling = true;
            Controls();
            var task = new TaskCompletionSource<List<string>>();
            var worker = new Thread(() => {
                var results = new List<string>();
                int count = 0;
                foreach (var x in picked)
                {
                    string state = "正在复核 " + (++count) + " / " + picked.Count + "  " + x.Relative;
                    View.Dispatcher.BeginInvoke(new Action(() => Label("Status").Text = state));
                    try
                    {
                        string reason = RecycleOne(x.Value);
                        results.Add((reason ?? "已移入回收站") + "\r\n" + x.Full);
                    }
                    catch (Exception ex)
                    {
                        results.Add("已停止后续处理，请检查原目录和回收站 · " + ex.Message + "\r\n" + x.Full);
                        break;
                    }
                }
                task.SetResult(results);
            });
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            var summary = await task.Task;
            recycling = false;
            SetMany(entries, false);
            Dialog("处理结果", "如需恢复请打开系统回收站。关闭后将重新扫描，统计目录变化。", summary, false);
            Start();
        }
    }
}
