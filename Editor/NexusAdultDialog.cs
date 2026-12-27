using static CDSE.Core.Saves.Lang;

namespace Pywel;

internal static class NexusAdultDialog
{
    // Only an explicit click (or keyboard activation with Space) can confirm. WinForms
    // normally gives Enter to the focused button even when AcceptButton is set to Cancel.
    sealed class WarningForm : Form
    {
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData & Keys.KeyCode) is Keys.Enter or Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    internal static (bool Accepted, bool Remember) Ask(Form owner, int modId)
    {
        if (modId <= 0) return (false, false);
        Color dark = Color.FromArgb(25, 28, 30), panel = Color.FromArgb(33, 36, 38);
        Color ink = Color.FromArgb(240, 237, 227), muted = Color.FromArgb(185, 190, 191);
        Color gold = Color.FromArgb(231, 192, 126), line = Color.FromArgb(70, 72, 73);
        using var body = new Font("Microsoft YaHei UI", 10f);
        using var heading = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold);
        using var note = new Font("Microsoft YaHei UI", 9f);
        using var dialog = new WarningForm
        {
            Text = Pick("Pywel · 成人内容提示", "Pywel · Adult content warning"),
            Icon = owner.Icon, Font = body, StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false,
            ShowInTaskbar = false, BackColor = dark, ForeColor = ink,
            AutoScaleDimensions = new SizeF(96, 96), AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = new Size(536, 320)
        };
        dialog.SuspendLayout();
        Label TextAt(string text, Rectangle bounds, Font font, Color color) => new()
        {
            Bounds = bounds, Text = text, Font = font, ForeColor = color, UseMnemonic = false,
            BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft
        };
        var mark = TextAt("18+", new(24, 22, 55, 51), heading, gold);
        mark.TextAlign = ContentAlignment.MiddleCenter;
        mark.BackColor = Color.FromArgb(64, 51, 33);
        var remember = new CheckBox
        {
            Bounds = new(24, 155, 488, 29), Checked = false, TabIndex = 1, ForeColor = ink,
            Text = Pick("我已年满18岁，不再提示", "I am 18 or older. Don’t show this warning again."),
            UseMnemonic = false, AutoSize = false, UseVisualStyleBackColor = false,
            CheckAlign = ContentAlignment.MiddleLeft, TextAlign = ContentAlignment.MiddleLeft
        };
        Button ActionButton(int left, bool accept) => new()
        {
            Bounds = new(left, 261, 108, 37), TabIndex = accept ? 2 : 0,
            DialogResult = accept ? DialogResult.OK : DialogResult.Cancel,
            Text = accept ? Pick("确认", "Confirm") : Pick("取消", "Cancel"),
            BackColor = accept ? gold : panel, ForeColor = accept ? dark : ink,
            FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
            FlatAppearance = { BorderColor = accept ? gold : line }
        };
        var cancel = ActionButton(284, false);
        var accept = ActionButton(404, true);
        dialog.Controls.AddRange([
            mark,
            TextAt(Pick("成人内容警告", "Adult content warning"), new(93, 18, 419, 33), heading, ink),
            TextAt($"Nexus Mods   ·   #{modId}", new(94, 49, 418, 25), note, gold),
            TextAt(Pick(
                "此 MOD 可能包含成人内容。仅限年满 18 岁的用户预览或安装。若未满 18 岁，请选择「取消」。",
                "This mod may contain adult content. You must be 18 or older to preview or install it. If you are under 18, select Cancel."),
                new(24, 83, 488, 65), body, ink),
            remember,
            TextAt(Pick(
                "此选项仅关闭本机的内容警告。Nexus 的账号权限和年龄验证要求仍然适用。",
                "This only turns off warnings on this device. Nexus account permissions and age verification still apply."),
                new(42, 186, 470, 45), note, muted),
            new Panel { Bounds = new(24, 244, 488, 1), BackColor = line },
            cancel, accept
        ]);
        dialog.AcceptButton = cancel;
        dialog.CancelButton = cancel;
        dialog.ActiveControl = cancel;
        dialog.ResumeLayout(true);
        return dialog.ShowDialog(owner) == DialogResult.OK ? (true, remember.Checked) : (false, false);
    }
}
