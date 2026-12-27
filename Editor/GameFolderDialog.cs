using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal sealed class GameFolderDialog : Form
{
    readonly string? current;
    readonly bool autoSelect;
    readonly ListBox list;
    readonly Label heading;
    readonly TextBox path;
    readonly Button accept, browse, scan;
    readonly CancellationTokenSource stop = new();
    string? chosen;

    public static string? Choose(IWin32Window? owner, Icon icon, string? current, bool autoSelect)
    {
        using var picker = new GameFolderDialog(icon, current, autoSelect);
        return picker.ShowDialog(owner) == DialogResult.OK ? picker.chosen : null;
    }

    GameFolderDialog(Icon icon, string? current, bool autoSelect)
    {
        this.current = current;
        this.autoSelect = autoSelect;
        Icon = icon;
        Text = Pick("Pywel · 游戏安装目录", "Pywel · Game installation");
        StartPosition = autoSelect ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(736, 338);
        BackColor = Color.FromArgb(24, 27, 29);
        ForeColor = Color.FromArgb(235, 231, 219);
        Color gold = Color.FromArgb(242, 203, 139);
        Color panel = Color.FromArgb(34, 38, 41);
        heading = new Label { Bounds = new(22, 17, 692, 28), ForeColor = gold, AutoEllipsis = true };
        list = new ListBox
        {
            Bounds = new(22, 48, 692, 117), BorderStyle = BorderStyle.FixedSingle,
            BackColor = panel, ForeColor = ForeColor, IntegralHeight = false, HorizontalScrollbar = true,
            AccessibleName = Pick("检测到的游戏安装", "Detected installations")
        };
        path = new TextBox
        {
            Bounds = new(22, 175, 692, 42), Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None,
            BackColor = BackColor, ForeColor = ForeColor, AccessibleName = Pick("所选目录", "Selected folder")
        };
        var note = new Label
        {
            Bounds = new(22, 222, 692, 56), ForeColor = Color.FromArgb(185, 194, 199),
            Text = autoSelect
                ? Pick(@"请选择包含 bin64\CrimsonDesert.exe 和 0008\0.pamt 的游戏目录。资源只会在本机生成。",
                       @"Choose the game folder containing bin64\CrimsonDesert.exe and 0008\0.pamt. Data is built locally.")
                : Pick("更换目录后会更新本地资源、重新打开当前存档并清空本次操作记录。不会写入存档。",
                       "Changing folders refreshes local data, reopens your save and clears session history. It does not write to your save.")
        };
        Button ActionButton(int left, int width, string text, bool primary = false) => new()
        {
            Bounds = new(left, 282, width, 36), Text = text, FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderColor = primary ? gold : Color.FromArgb(79, 84, 87) },
            BackColor = primary ? gold : panel, ForeColor = primary ? BackColor : ForeColor,
            UseVisualStyleBackColor = false
        };
        scan = ActionButton(22, 118, Pick("重新查找", "Search again"));
        browse = ActionButton(150, 145, Pick("手动选择…", "Browse…"));
        var cancel = ActionButton(472, 100, Pick("取消", "Cancel"));
        cancel.DialogResult = DialogResult.Cancel;
        accept = ActionButton(582, 132, Pick("使用此目录", "Use folder"), true);
        AcceptButton = accept;
        CancelButton = cancel;
        Controls.AddRange([heading, list, path, note, scan, browse, cancel, accept]);
        Shown += async (_, _) => await Search(autoSelect);
        scan.Click += async (_, _) => await Search(false);
        browse.Click += (_, _) => Browse();
        list.SelectedIndexChanged += (_, _) =>
        {
            accept.Enabled = list.SelectedItem is Choice;
            path.Text = (list.SelectedItem as Choice)?.Game.Path ?? "";
        };
        accept.Click += (_, _) => { if (list.SelectedItem is Choice option) ChoosePath(option.Game.Path); };
        list.DoubleClick += (_, _) => accept.PerformClick();
        FormClosed += (_, _) => stop.Cancel();
    }

    sealed record Choice(GameLocator.Location Game)
    {
        public override string ToString()
        {
            string source = Game.Source switch
            {
                GameLocator.Origin.Current => Pick("当前目录", "Current"),
                GameLocator.Origin.Running => Pick("正在运行", "Running"),
                GameLocator.Origin.Steam => "Steam",
                GameLocator.Origin.Epic => "Epic Games",
                GameLocator.Origin.Registry => "Windows",
                _ => Pick("本机", "Local")
            };
            return $"{source}  ·  {(Game.Dlc ? "DLC" : Pick("本体", "Base"))}      {Game.Path}";
        }
    }

    async Task Search(bool automatic)
    {
        scan.Enabled = browse.Enabled = accept.Enabled = false;
        list.Items.Clear();
        path.Text = "";
        heading.Text = Pick("正在查找《红色沙漠》的安装目录…", "Looking for Crimson Desert installations…");
        using var search = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        var token = search.Token;
        var job = Task.Run(() => GameLocator.Find(current, token), token);
        try
        {
            var found = await job.WaitAsync(TimeSpan.FromSeconds(12), token);
            if (IsDisposed || token.IsCancellationRequested) return;
            if (automatic && found is [var single])
            {
                ChoosePath(single.Path);
                return;
            }
            heading.Text = found.Length == 0
                ? Pick("未找到完整的游戏安装。请手动选择目录，或接入游戏磁盘后重新查找。",
                       "No complete installation found. Browse for a folder or connect the game drive and search again.")
                : Pick($"找到 {found.Length} 个游戏目录，请选择要使用的版本。", $"Game folders found · {found.Length}. Select an installation.");
            foreach (var game in found) list.Items.Add(new Choice(game));
            if (found.Length != 0) { list.SelectedIndex = 0; list.Focus(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            search.Cancel();
            if (!IsDisposed) heading.Text = Pick("查找未完成，请手动选择或重试。", "Search did not finish. Browse for a folder or try again.");
        }
        finally
        {
            if (!IsDisposed && !stop.IsCancellationRequested)
            {
                scan.Enabled = browse.Enabled = true;
                if (list.Items.Count == 0) browse.Focus();
            }
        }
    }

    void Browse()
    {
        using var picker = new FolderBrowserDialog
        {
            Description = Pick("选择《红色沙漠》游戏安装目录", "Choose the Crimson Desert installation folder"),
            UseDescriptionForTitle = true, ShowNewFolderButton = false,
            SelectedPath = (list.SelectedItem as Choice)?.Game.Path ?? current ?? ""
        };
        if (picker.ShowDialog(this) == DialogResult.OK) ChoosePath(picker.SelectedPath);
    }

    void ChoosePath(string folder)
    {
        chosen = GameLocator.Validate(folder);
        if (chosen != null) { DialogResult = DialogResult.OK; return; }
        heading.Text = Pick(@"未找到有效的 bin64\CrimsonDesert.exe 和 0008\0.pamt，请检查目录后重试。",
                            @"Check that bin64\CrimsonDesert.exe and 0008\0.pamt are installed, then try again.");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { stop.Cancel(); stop.Dispose(); }
        base.Dispose(disposing);
    }
}
