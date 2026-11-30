using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using SolarWorldERP.Helpers;

namespace SolarWorldERP.Forms
{
    /// <summary>One button in the action bar: its text, look and what it does.</summary>
    internal class ActionDef
    {
        public string Text { get; set; }
        /// <summary>"primary" (navy), "danger" (red outline) or "ghost" (plain outline).</summary>
        public string Style { get; set; }
        /// <summary>Runs the action. Return true when it was done, false when the user backed out.</summary>
        public Func<bool> Run { get; set; }
    }

    /// <summary>
    /// The strip above the document: a breadcrumb on the left and the action buttons on the right.
    /// It does not know any business rules. The inbox decides which buttons to show and what they do.
    /// </summary>
    internal class ActionBar : Panel
    {
        private readonly Label _crumb = new Label();
        private readonly FlowLayoutPanel _buttons = new FlowLayoutPanel();

        /// <summary>Raised after an action finished successfully, so the inbox can refresh.</summary>
        public event EventHandler ActionCompleted;

        public ActionBar()
        {
            Height = 57;
            BackColor = Theme.Canvas;

            var line = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Theme.Hairline };

            _crumb.AutoSize = true;
            _crumb.Font = Theme.Small;
            _crumb.ForeColor = Theme.Muted;
            _crumb.Location = new Point(24, 20);

            _buttons.AutoSize = true;
            _buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _buttons.Dock = DockStyle.Right;
            _buttons.FlowDirection = FlowDirection.RightToLeft;
            _buttons.WrapContents = false;
            _buttons.Padding = new Padding(0, 12, 20, 0);
            _buttons.BackColor = Theme.Canvas;

            Controls.Add(_buttons);
            Controls.Add(_crumb);
            Controls.Add(line);
        }

        /// <summary>Shows a breadcrumb and a new set of buttons. The first button in the list ends up on the left.</summary>
        public void Set(string crumb, List<ActionDef> actions)
        {
            _crumb.Text = crumb;
            _crumb.ForeColor = Theme.Muted;
            while (_buttons.Controls.Count > 0) _buttons.Controls[0].Dispose();

            // The strip fills right to left, so add the last button first.
            for (int i = actions.Count - 1; i >= 0; i--)
            {
                var action = actions[i];
                var b = new Button { Text = action.Text, Height = 32, Margin = new Padding(8, 0, 0, 0), UseMnemonic = false };   // false so "&" shows as a plain &
                b.Width = TextRenderer.MeasureText(action.Text, Theme.Bold).Width + 28;
                if (action.Style == "primary") Theme.StylePrimaryButton(b);
                else if (action.Style == "danger") Theme.StyleDangerButton(b);
                else Theme.StyleGhostButton(b);
                b.Click += (s, e) => Execute(action);
                _buttons.Controls.Add(b);
            }
        }

        /// <summary>Replaces the breadcrumb with a short green message, such as "RF-2026-0001 approved."</summary>
        public void Notice(string text)
        {
            _crumb.Text = text;
            _crumb.ForeColor = Theme.Green;
        }

        private void Execute(ActionDef action)
        {
            bool done;
            try { done = action.Run(); }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!done) return;
            // Refresh after the click has finished, because refreshing replaces these very buttons.
            BeginInvoke(new MethodInvoker(() => { if (ActionCompleted != null) ActionCompleted(this, EventArgs.Empty); }));
        }
    }

    /// <summary>A small pop-up that asks for a reason (needed to reject or return a requisition or order).</summary>
    internal static class ReasonDialog
    {
        /// <summary>Returns the typed reason, or null if the user cancelled.</summary>
        public static string Ask(IWin32Window owner, string title, string prompt)
        {
            using (var f = new Form())
            {
                f.Text = title;
                f.StartPosition = FormStartPosition.CenterParent;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.MaximizeBox = false;
                f.MinimizeBox = false;
                f.ShowInTaskbar = false;
                f.ClientSize = new Size(420, 210);
                f.BackColor = Theme.Canvas;
                f.Font = Theme.Body;

                var label = new Label { Text = prompt, AutoSize = false, Location = new Point(20, 16), Size = new Size(380, 36), ForeColor = Theme.Ink };
                var box = new TextBox { Multiline = true, Location = new Point(20, 56), Size = new Size(380, 90), BorderStyle = BorderStyle.FixedSingle };
                var ok = new Button { Text = "Submit", Size = new Size(100, 32), Location = new Point(300, 162) };
                var cancel = new Button { Text = "Cancel", Size = new Size(100, 32), Location = new Point(190, 162), DialogResult = DialogResult.Cancel };
                Theme.StylePrimaryButton(ok);
                Theme.StyleGhostButton(cancel);

                ok.Click += (s, e) =>
                {
                    if (string.IsNullOrWhiteSpace(box.Text))
                    {
                        MessageBox.Show(f, "Please type a reason.", "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    f.DialogResult = DialogResult.OK;
                };

                f.CancelButton = cancel;
                f.Controls.Add(label);
                f.Controls.Add(box);
                f.Controls.Add(ok);
                f.Controls.Add(cancel);

                return f.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : null;
            }
        }
    }
}