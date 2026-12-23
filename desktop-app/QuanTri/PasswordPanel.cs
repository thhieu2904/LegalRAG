namespace HccLongPhu;

/// <summary>A titled card with password boxes, a message line and two actions, centred in the window.</summary>
internal sealed class PasswordPanel : Panel
{
    private readonly TableLayoutPanel card;
    private readonly Label message;
    private readonly SoftButton submit;
    private readonly TextBox[] boxes;

    /// <summary>Returns the problem to show, or null when the entry was accepted.</summary>
    public Func<string[], string?>? Submit;
    public event Action? Secondary;

    public PasswordPanel(string title, string hint, string[] fields, string action, string? secondary)
    {
        Dock = DockStyle.Fill;
        BackColor = Color.FromArgb(244, 246, 250);
        card = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.White,
            Padding = new Padding(32, 26, 32, 26), CellBorderStyle = TableLayoutPanelCellBorderStyle.None };
        card.Controls.Add(Line(title, 18f, FontStyle.Bold, SoftButton.Accent));
        card.Controls.Add(Line(hint, 10.5f, FontStyle.Regular, Color.FromArgb(93, 88, 85)));
        boxes = [.. fields.Select(field =>
        {
            card.Controls.Add(Line(field, 11f, FontStyle.Bold, Color.FromArgb(49, 54, 66)));
            var box = new TextBox { UseSystemPasswordChar = true, Width = 420, Font = new Font("Segoe UI", 13f), MaxLength = 128, AccessibleName = field, Margin = new Padding(3, 0, 3, 10) };
            box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Send(); } };
            card.Controls.Add(box);
            return box;
        })];
        message = Line("", 10.5f, FontStyle.Regular, SoftButton.Accent);
        card.Controls.Add(message);
        submit = Button(action, selected: true);
        submit.Click += (_, _) => Send();
        var actions = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
        actions.Controls.Add(submit);
        if (secondary is not null)
        {
            var other = Button(secondary, selected: false);
            other.Click += (_, _) => Secondary?.Invoke();
            actions.Controls.Add(other);
        }
        card.Controls.Add(actions);
        Controls.Add(card);
        Resize += (_, _) => Centre();
        card.SizeChanged += (_, _) => Centre();
    }

    private static Label Line(string text, float size, FontStyle style, Color color) => new()
    { Text = text, AutoSize = true, MaximumSize = new Size(420, 0), Font = new Font("Segoe UI", size, style), ForeColor = color, Margin = new Padding(3, 2, 3, 6) };

    public static SoftButton Button(string text, bool selected) => new()
    { Text = text, Selected = selected, AccessibleName = text, Width = Math.Max(130, 40 + text.Length * 9), Height = 42, Font = new Font("Segoe UI", 11f, FontStyle.Bold), Margin = new Padding(3, 3, 9, 3) };

    private void Centre() => card.Location = new Point(Math.Max(0, (Width - card.Width) / 2), Math.Max(0, (Height - card.Height) / 2));

    public void Open(string text = "")
    {
        foreach (var box in boxes) box.Clear();
        message.Text = text;
        Visible = true;
        BringToFront();
        boxes[0].Focus();
    }

    private void Send()
    {
        submit.Enabled = false;
        try
        {
            if (Submit?.Invoke([.. boxes.Select(box => box.Text)]) is not { } problem) return;
            foreach (var box in boxes) box.Clear();
            message.Text = problem;
            boxes[0].Focus();
        }
        finally { submit.Enabled = true; }
    }
}
