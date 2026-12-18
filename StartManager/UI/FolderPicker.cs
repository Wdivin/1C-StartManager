using StartManager.Core;

namespace StartManager.UI;

/// <summary>
/// Folder choice that also understands a bare server ("\\10.0.0.235"): the Windows folder dialog
/// can't select a server, so we list its shared folders first, then browse inside the chosen one.
/// </summary>
public static class FolderPicker
{
    public static string? Pick(IWin32Window owner, string? current, string? description = null)
    {
        var cur = (current ?? "").Trim().Trim('"');
        string? start = null;

        if (NetShares.IsServerOnly(cur, out var host))
        {
            List<NetShares.Share> shares;
            Cursor.Current = Cursors.WaitCursor;
            try { shares = NetShares.List(host); }
            catch (Exception ex)
            {
                MessageBox.Show(owner, ex.Message, "Выбор папки", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
            finally { Cursor.Current = Cursors.Default; }
            if (shares.Count == 0)
            {
                MessageBox.Show(owner, $"На сервере {host} нет общих папок, доступных для выбора.", "Выбор папки", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return null;
            }
            using var f = new ShareListForm(host, shares);
            var r = f.ShowDialog(owner);
            if (r == DialogResult.OK) return f.SelectedPath;   // the share itself
            if (r != DialogResult.Retry || f.SelectedPath == null) return null;
            start = f.SelectedPath;                           // browse inside it
        }
        else if (cur.Length > 0 && !cur.Contains("://"))
        {
            try { if (Directory.Exists(cur)) start = cur; } catch { }
        }

        using var d = new FolderBrowserDialog { ShowNewFolderButton = true, UseDescriptionForTitle = description != null };
        if (description != null) d.Description = description;
        if (start != null) d.SelectedPath = start;
        return d.ShowDialog(owner) == DialogResult.OK ? d.SelectedPath : null;
    }

    internal sealed class ShareListForm : Form
    {
        readonly ListView _list = new()
        {
            Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false,
            HeaderStyle = ColumnHeaderStyle.Nonclickable, MultiSelect = false, BorderStyle = BorderStyle.FixedSingle,
        };
        readonly string _host;

        public string? SelectedPath => _list.SelectedItems.Count > 0 ? $@"\\{_host}\{_list.SelectedItems[0].Text}" : null;

        public ShareListForm(string host, List<NetShares.Share> shares)
        {
            _host = host;
            Text = $"Общие папки на \\\\{host}";
            Font = new Font("Segoe UI", 9.75f);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(480, 360);
            Padding = new Padding(12);

            _list.Columns.Add("Папка", 180);
            _list.Columns.Add("Описание", 260);
            foreach (var s in shares) _list.Items.Add(new ListViewItem(new[] { s.Name, s.Remark }));
            if (_list.Items.Count > 0) _list.Items[0].Selected = true;

            var choose = new Button { Text = "Выбрать", AutoSize = true, DialogResult = DialogResult.OK };
            var browse = new Button { Text = "Открыть внутри…", AutoSize = true, DialogResult = DialogResult.Retry };
            var cancel = new Button { Text = "Отмена", AutoSize = true, DialogResult = DialogResult.Cancel };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(0, 10, 0, 0) };
            buttons.Controls.AddRange(new Control[] { cancel, browse, choose });
            var hint = new Label
            {
                Dock = DockStyle.Top, AutoSize = false, Height = 40, ForeColor = Theme.Dim,
                Text = "«Выбрать» — указать саму общую папку, «Открыть внутри…» — выбрать папку в ней.",
            };
            Controls.Add(_list);
            Controls.Add(hint);
            Controls.Add(buttons);
            AcceptButton = choose;
            CancelButton = cancel;
            _list.DoubleClick += (_, _) => { DialogResult = DialogResult.Retry; };
            _list.SelectedIndexChanged += (_, _) => choose.Enabled = browse.Enabled = _list.SelectedItems.Count > 0;
            _list.Resize += (_, _) => _list.Columns[1].Width = Math.Max(80, _list.ClientSize.Width - _list.Columns[0].Width - 4);
        }
    }
}
