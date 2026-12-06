using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using SolarWorldERP.Helpers;
using SolarWorldERP.Services;

namespace SolarWorldERP.Forms
{
    /// <summary>
    /// Issuance slip & requester signature dialog (PDF page 4, 5, 10).
    /// Staff verify the released items and capture the requester's signature before deducting stock.
    /// </summary>
    public class frmIssueSlip : Form
    {
        private readonly InventoryService _inventory = new InventoryService();
        private readonly RfDocument _doc;
        private readonly string _isNumber;
        private readonly DataGridView _grid = new DataGridView();
        private readonly CheckBox _verified = new CheckBox();
        private readonly TextBox _signer = new TextBox();
        private readonly TextBox _remarks = new TextBox();
        private readonly SignaturePad _pad = new SignaturePad();

        public IssueResult Result { get; private set; }

        public frmIssueSlip(RfDocument doc, string isNumber)
        {
            _doc = doc;
            _isNumber = isNumber;
            Text = "Issuance slip " + isNumber;
            ClientSize = new Size(720, 620);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Canvas;
            Font = Theme.Body;
            BuildLayout();
        }

        private void BuildLayout()
        {
            Controls.Add(new Label
            {
                Text = "Issuance slip " + _isNumber,
                Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                ForeColor = Theme.Ink,
                AutoSize = true,
                Location = new Point(28, 18)
            });
            Controls.Add(new Label
            {
                Text = _doc.RfNumber + "  \u00b7  " + _doc.ProjectName + "  \u00b7  Requested by " + _doc.RequestedBy,
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = true,
                Location = new Point(28, 52)
            });

            _grid.Location = new Point(28, 82);
            _grid.Size = new Size(664, 200);
            Theme.StyleGrid(_grid);
            _grid.ReadOnly = true;
            _grid.Columns.Add("code", "CODE");
            _grid.Columns.Add("item", "ITEM");
            _grid.Columns.Add("unit", "UNIT");
            _grid.Columns.Add("qty", "QTY TO RELEASE");
            _grid.Columns[0].Width = 100;
            _grid.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _grid.Columns[2].Width = 80;
            _grid.Columns[3].Width = 130;
            _grid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            foreach (var l in _doc.Lines)
                _grid.Rows.Add(l.ItemCode, l.ItemName, l.Unit, l.Reserved);
            Controls.Add(_grid);

            _verified.Text = "Requester verified items and quantities match the issuance slip (stock is deducted after signing).";
            _verified.AutoSize = false;
            _verified.Size = new Size(664, 24);
            _verified.Location = new Point(28, 294);
            _verified.ForeColor = Theme.Ink;
            _verified.Checked = true;
            Controls.Add(_verified);

            Controls.Add(new Label { Text = "Requester printed name", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(28, 330) });
            _signer.BorderStyle = BorderStyle.FixedSingle;
            _signer.Location = new Point(28, 350);
            _signer.Width = 310;
            _signer.Text = _doc.RequestedBy;
            Controls.Add(_signer);

            Controls.Add(new Label { Text = "Remarks (optional)", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(358, 330) });
            _remarks.BorderStyle = BorderStyle.FixedSingle;
            _remarks.Location = new Point(358, 350);
            _remarks.Width = 334;
            Controls.Add(_remarks);

            Controls.Add(new Label { Text = "Requester signature (sign with mouse)", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(28, 390) });
            var clear = new Label { Text = "Clear signature", Font = Theme.Small, ForeColor = Theme.Navy, AutoSize = true, Cursor = Cursors.Hand, Location = new Point(604, 390) };
            clear.Click += (s, e) => _pad.Clear();
            Controls.Add(clear);

            _pad.Location = new Point(28, 412);
            _pad.Size = new Size(664, 134);
            Controls.Add(_pad);

            var cancel = new Button { Text = "Cancel", Size = new Size(100, 34), Location = new Point(28, 566), DialogResult = DialogResult.Cancel };
            var confirm = new Button { Text = "Confirm signed release", Size = new Size(200, 34), Location = new Point(492, 566) };
            Theme.StyleGhostButton(cancel);
            Theme.StylePrimaryButton(confirm);
            confirm.Click += (s, e) => Save();
            CancelButton = cancel;
            Controls.Add(cancel);
            Controls.Add(confirm);
        }

        private void Save()
        {
            if (!_verified.Checked)
            {
                MessageBox.Show(this, "Confirm that the requester verified the items first.", "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (string.IsNullOrWhiteSpace(_signer.Text) && !_pad.HasInk)
            {
                MessageBox.Show(this, "Enter the requester's name or draw their signature.", "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                string who = string.IsNullOrWhiteSpace(_signer.Text) ? _doc.RequestedBy : _signer.Text.Trim();
                Result = _inventory.IssueWithSlip(_doc.RfId, who, _remarks.Text);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    internal class SignaturePad : Control
    {
        private readonly List<List<Point>> _strokes = new List<List<Point>>();
        private List<Point> _active;

        public bool HasInk { get { return _strokes.Count > 0; } }

        public SignaturePad()
        {
            BackColor = Color.White;
            Cursor = Cursors.Cross;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void Clear()
        {
            _strokes.Clear();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _active = new List<Point> { e.Location };
            _strokes.Add(_active);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_active == null) return;
            _active.Add(e.Location);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _active = null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.White);
            using (var border = new Pen(Theme.Hairline))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            using (var guide = new Pen(Theme.Hairline) { DashStyle = DashStyle.Dash })
                g.DrawLine(guide, 24, Height - 28, Width - 24, Height - 28);

            if (_strokes.Count == 0)
            {
                TextRenderer.DrawText(g, "Sign here", Theme.Small, new Rectangle(0, 0, Width, Height - 12), Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            using (var pen = new Pen(Theme.Ink, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                foreach (var s in _strokes)
                {
                    if (s.Count == 1)
                        g.FillEllipse(Brushes.Black, s[0].X - 1, s[0].Y - 1, 2, 2);
                    else if (s.Count > 1)
                        g.DrawLines(pen, s.ToArray());
                }
            }
        }
    }
}
