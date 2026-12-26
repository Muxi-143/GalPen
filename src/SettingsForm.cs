using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

sealed class SettingsForm : Form
{
    static readonly Color Ink = Color.FromArgb(24, 46, 65);
    static readonly Color Muted = Color.FromArgb(76, 99, 116);
    static readonly Color Teal = Color.FromArgb(0, 113, 110);
    static readonly Color Mist = Color.FromArgb(239, 245, 247);
    readonly Preferences draft;
    readonly ComboBox[] mappings = new ComboBox[3];
    readonly CheckedListBox list = new CheckedListBox();
    readonly Label device;
    readonly Button remove;
    readonly Func<Preferences, bool> save;

    Label Caption(Control parent, string text, int x, int y, int width, int height,
                  float size, Color color, bool bold)
    {
        var label = new Label {
            Text = text, AutoSize = false, Bounds = new Rectangle(x, y, width, height),
            Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel),
            ForeColor = color, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft
        };
        parent.Controls.Add(label);
        return label;
    }

    Button ActionButton(Control parent, string text, int x, int y, int w, int h, bool primary, Action action)
    {
        var b = new Button {
            Text = text, Bounds = new Rectangle(x, y, w, h), FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Teal : Mist, ForeColor = primary ? Color.White : Ink,
            Cursor = Cursors.Hand, UseVisualStyleBackColor = false
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (s, e) => action();
        parent.Controls.Add(b);
        return b;
    }

    public SettingsForm(Preferences current, Func<Preferences, bool> onSave, bool connected, bool paused)
    {
        draft = current.Copy();
        save = onSave;
        SuspendLayout();
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Microsoft YaHei UI", 14, GraphicsUnit.Pixel);
        Text = "GalPen   ·   翻页笔助手";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Color.White;
        ForeColor = Ink;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(600, 638);
        var header = new Panel { Bounds = new Rectangle(0, 0, 600, 85), BackColor = Ink };
        Controls.Add(header);
        Caption(header, "GalPen", 24, 8, 122, 42, 28, Color.White, true);
        Caption(header, "翻页笔助手    /    v1.2.0", 147, 15, 230, 34, 15, Color.FromArgb(184, 210, 221), false);
        Caption(header, "在游戏里用翻页键移动，按播放键确认或继续。", 26, 48, 500, 26, 14, Color.White, false);
        device = Caption(header, "", 365, 16, 206, 30, 14, Color.White, true);
        device.TextAlign = ContentAlignment.MiddleRight;
        DeviceStatus(connected, paused);

        Caption(this, "按键设置", 24, 99, 170, 34, 19, Ink, true);
        ActionButton(this, "恢复默认键位", 450, 100, 122, 32, false, delegate {
            var defaults = new Preferences();
            for (int i = 0; i < mappings.Length; i++) mappings[i].SelectedIndex = defaults.Bindings[i];
        });
        string[] titles = { "下一页", "上一页", "播放键" };
        string[] physical = { "Page Down", "Page Up", "Tab" };
        int[] order = { 1, 0, 2 };
        for (int row = 0; row < 3; row++)
        {
            int i = order[row], y = 145 + row * 45;
            Caption(this, titles[i], 26, y, 92, 30, 15, Ink, true);
            Caption(this, physical[i], 126, y, 118, 30, 14, Muted, false);
            Caption(this, "→", 243, y, 44, 30, 18, Teal, true);
            var box = new ComboBox {
                Bounds = new Rectangle(294, y + 1, 278, 30),
                DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = titles[i],
                Font = new Font("Microsoft YaHei UI", 16, GraphicsUnit.Pixel)
            };
            box.Items.AddRange(GalPen.names);
            box.SelectedIndex = draft.Bindings[i];
            mappings[i] = box;
            Controls.Add(box);
        }
        Caption(this, "游戏在前台时，普通键盘的这三个键也会一起改变。", 26, 276, 550, 25, 14, Muted, false);
        Controls.Add(new Panel { Bounds = new Rectangle(28, 313, 544, 1), BackColor = Color.FromArgb(214, 226, 231) });
        Caption(this, "启用的游戏", 24, 328, 185, 34, 19, Ink, true);
        remove = ActionButton(this, "移除", 358, 328, 78, 33, false, RemoveGame);
        ActionButton(this, "＋ 添加游戏", 446, 328, 126, 33, false, AddGame);
        Caption(this, "勾选需要改键的游戏。添加时请选择实际运行的游戏程序。", 26, 365, 548, 28, 14, Muted, false);
        list.Bounds = new Rectangle(28, 401, 544, 135);
        list.Font = new Font("Microsoft YaHei UI", 16, GraphicsUnit.Pixel);
        list.ForeColor = Ink;
        list.BackColor = Mist;
        list.BorderStyle = BorderStyle.None;
        list.IntegralHeight = false;
        list.CheckOnClick = true;
        list.HorizontalScrollbar = true;
        list.AccessibleName = "游戏列表";
        list.SelectedIndexChanged += (s, e) => UpdateRemoval();
        list.ItemCheck += (s, e) => {
            if (e.Index >= 0 && e.Index < draft.Games.Count)
                draft.Games[e.Index].Enabled = e.NewValue == CheckState.Checked;
        };
        Controls.Add(list);
        RefreshGames(-1);
        Caption(this, "内置游戏可取消勾选，自选游戏可移除。", 26, 540, 548, 24, 13, Muted, false);
        var footer = new Panel { Bounds = new Rectangle(0, 575, 600, 63), BackColor = Mist };
        Controls.Add(footer);
        Caption(footer, "双击托盘图标可重新打开设置", 25, 12, 296, 38, 14, Muted, false);
        CancelButton = ActionButton(footer, "取消", 328, 12, 85, 38, false, Close);
        AcceptButton = ActionButton(footer, "保存并收起", 420, 12, 152, 38, true, ApplyChanges);
        ResumeLayout(false);
    }

    public void DeviceStatus(bool connected, bool paused)
    {
        device.ForeColor = paused || !connected ? Color.FromArgb(255, 205, 137) : Color.FromArgb(107, 231, 201);
        device.Text = paused ? "●  已暂停 · 右键托盘恢复" : connected ? "●  接收器已连接" : "●  未检测到接收器";
    }

    void UpdateRemoval()
    {
        remove.Enabled = list.SelectedIndex >= 0 && list.SelectedIndex < draft.Games.Count &&
                         !draft.Games[list.SelectedIndex].BuiltIn;
    }

    void RefreshGames(int selected)
    {
        list.BeginUpdate();
        list.Items.Clear();
        foreach (GameEntry game in draft.Games) list.Items.Add(game, game.Enabled);
        list.SelectedIndex = selected;
        if (selected >= 0) list.TopIndex = selected;
        list.EndUpdate();
        UpdateRemoval();
    }

    void AddGame()
    {
        using (var file = new OpenFileDialog { Title = "选择游戏主程序", Filter = "游戏程序 (*.exe)|*.exe",
            RestoreDirectory = true, CheckFileExists = true })
        {
            if (file.ShowDialog(this) != DialogResult.OK) return;
            if (String.Equals(file.FileName, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "请选择游戏程序。", Text);
                return;
            }
            int index = draft.Games.Include(file.FileName);
            if (index < 0) MessageBox.Show(this, "请选择本地磁盘上的游戏 .exe 文件。", Text);
            else RefreshGames(index);
        }
    }

    void RemoveGame()
    {
        int index = list.SelectedIndex;
        if (index < 0 || draft.Games[index].BuiltIn) return;
        draft.Games.RemoveAt(index);
        RefreshGames(-1);
    }

    void ApplyChanges()
    {
        for (int i = 0; i < mappings.Length; i++) draft.Bindings[i] = mappings[i].SelectedIndex;
        if (save(draft)) Close();
    }
}
